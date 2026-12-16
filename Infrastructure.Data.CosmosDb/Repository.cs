using Infrastructure.Data.Abstractions;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Cosmos.Linq;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Infrastructure.Data.CosmosDb
{
    /// <summary>
    /// Abstract base repository for Azure Cosmos DB, implementing <see cref="IRepository{TEntity, TKey}"/> with <c>string</c> keys
    /// and, for compatibility, the obsolete <see cref="IRepository{TEntity}"/>.
    /// Requires an injected <see cref="CosmosClient"/> singleton. Creates the database and the container
    /// on first use (see <see cref="EnsureInitializedAsync"/>), and delegates all data access to overridable protected methods
    /// for easy customization and unit testing.
    /// </summary>
    /// <typeparam name="TEntity">
    /// The entity type. Must be a class and expose a string property that resolves to the Cosmos DB
    /// document id, in one of these forms (checked in order):
    /// <list type="number">
    ///   <item>A property named <c>Id</c></item>
    ///   <item>A property named <c>id</c></item>
    ///   <item>Any property decorated with <c>[JsonPropertyName("id")]</c></item>
    /// </list>
    /// The <see cref="CosmosClient"/> must be configured with a serializer that maps the chosen
    /// property to the JSON field <c>id</c> (e.g. camelCase naming policy for <c>Id</c>).
    /// </typeparam>
#pragma warning disable CS0618 // IRepository<TEntity> is obsolete in Abstractions 10.x. It stays for 10.x clients; removed in 11.0.0.
    public abstract class Repository<TEntity> : IRepository<TEntity>, IRepository<TEntity, string> where TEntity : class
#pragma warning restore CS0618
    {
        private readonly string DatabaseId;
        private readonly string CollectionId;
        private readonly string partitionKey;
        private readonly PropertyInfo[] partitionKeyProperties;

        // True for the restored 8.0.0 constructors: the client uses the default Newtonsoft serializer, so
        // [JsonProperty] names count when the id and the partition key path are resolved.
        private readonly bool newtonsoftNames;

        private readonly CosmosClient client;
        private readonly Container container;

        private PartitionKey ResolvePartitionKey()
        {
            if (partitionKeyProperties == null)
                return PartitionKey.None;
            throw new InvalidOperationException(
                $"Partition key path '{partitionKey}' requires the key value to be provided explicitly. " +
                $"Use GetByID(id, partitionKeyValue), FindByID(id, partitionKeyValue), or DeleteBy(id, partitionKeyValue).");
        }

        // Used by Add, Update, DeleteBy(entity) — resolves the PK value from the entity via cached reflection.
        private PartitionKey ResolvePartitionKey(TEntity entity)
        {
            if (partitionKeyProperties == null)
                return PartitionKey.None;

            object current = entity;
            foreach (var prop in partitionKeyProperties)
            {
                current = prop.GetValue(current);
                if (current == null)
                    throw new InvalidOperationException(
                        $"Partition key path '{partitionKey}' resolved to null on property '{prop.Name}'. " +
                        $"Ensure the entity is fully populated before calling this operation.");
            }
            return current switch
            {
                string s  => new PartitionKey(s),
                bool b    => new PartitionKey(b),
                double d  => new PartitionKey(d),
                float f   => new PartitionKey((double)f),
                int i     => new PartitionKey((double)i),
                long l    => new PartitionKey((double)l),
                decimal m => new PartitionKey((double)m),
                _         => new PartitionKey(Convert.ToString(current, CultureInfo.InvariantCulture))
            };
        }

        /// <summary>
        /// Resolves and caches the <see cref="PropertyInfo"/> chain for a partition key path.
        /// Supports both slash notation (<c>/Header/VersionCode</c>) and dot notation (<c>/Header.VersionCode</c>).
        /// Each segment is matched against <c>[JsonPropertyName]</c> first (the path is a JSON path), then
        /// against the C# property name case-insensitively. Returns <c>null</c> when <paramref name="path"/>
        /// is empty <em>or</em> when a segment cannot be resolved — in the latter case operations fall back
        /// to <see cref="PartitionKey.None"/> (cross-partition) rather than failing.
        /// </summary>
        private static PropertyInfo[] BuildPartitionKeyProperties(Type entityType, string path, bool newtonsoftNames = false)
        {
            if (string.IsNullOrEmpty(path))
                return null;

            var segments = path.TrimStart('/').Split(new[] { '.', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var props = new PropertyInfo[segments.Length];
            var currentType = entityType;
            for (int i = 0; i < segments.Length; i++)
            {
                // The path uses JSON names, so [JsonPropertyName] takes precedence over the C# name.
                var segment = segments[i];
                var prop = currentType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                        .FirstOrDefault(p => string.Equals(
                            newtonsoftNames
                                ? p.GetCustomAttribute<Newtonsoft.Json.JsonPropertyAttribute>()?.PropertyName
                                : p.GetCustomAttribute<System.Text.Json.Serialization.JsonPropertyNameAttribute>()?.Name,
                            segment,
                            StringComparison.OrdinalIgnoreCase))
                    ?? currentType.GetProperty(segments[i],
                        BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance);
                if (prop == null)
                    return null;
                props[i] = prop;
                currentType = prop.PropertyType;
            }
            return props;
        }

        private static readonly PropertyInfo NewtonsoftIdProperty =
            Array.Find(
                typeof(TEntity).GetProperties(),
                p => p.GetCustomAttribute<Newtonsoft.Json.JsonPropertyAttribute>()?.PropertyName == "id");

        private PropertyInfo ResolvedIdProperty => IdProperty ?? (newtonsoftNames ? NewtonsoftIdProperty : null);

        private static readonly PropertyInfo IdProperty =
            typeof(TEntity).GetProperty("Id") ??
            typeof(TEntity).GetProperty("id") ??
            Array.Find(
                typeof(TEntity).GetProperties(),
                p => p.GetCustomAttribute<System.Text.Json.Serialization.JsonPropertyNameAttribute>()
                       ?.Name == "id");

        /// <summary>
        /// Protected constructor for testing. Skips Cosmos DB initialization.
        /// Override the protected internal methods to provide a test-friendly data store.
        /// </summary>
        protected Repository() { }

        /// <summary>
        /// Protected constructor for unit testing with a partition key path. Resolves the path
        /// against <typeparamref name="TEntity"/> at construction time but does not establish
        /// a Cosmos DB connection. A path whose segments cannot be resolved falls back to
        /// <see cref="PartitionKey.None"/> (cross-partition). Override the protected internal
        /// methods to provide a test-friendly data store.
        /// </summary>
        protected Repository(string partitionKeyPath)
        {
            partitionKey = partitionKeyPath;
            partitionKeyProperties = BuildPartitionKeyProperties(typeof(TEntity), partitionKeyPath);
        }

        /// <summary>
        /// Initializes the repository using a shared <see cref="CosmosClient"/> instance
        /// and settings from <see cref="Settings"/>.
        /// </summary>
        public Repository(CosmosClient cosmosClient, IOptions<Settings> options) : this(
            cosmosClient,
            options,
            options.Value.CollectionId,
            options.Value.PartitionKey)
        { }

        /// <summary>
        /// Initializes the repository using a shared <see cref="CosmosClient"/> instance,
        /// overriding both the collection id and partition key defined in configuration.
        /// A partition key path whose segments cannot be resolved against <typeparamref name="TEntity"/>
        /// falls back to <see cref="PartitionKey.None"/> (cross-partition).
        /// </summary>
        public Repository(CosmosClient cosmosClient, IOptions<Settings> options, string collectionId, string partitionKey)
            : this(cosmosClient, options, collectionId, partitionKey, false)
        { }

        private Repository(CosmosClient cosmosClient, IOptions<Settings> options, string collectionId, string partitionKey, bool newtonsoftNames)
        {
            this.newtonsoftNames = newtonsoftNames;
            DatabaseId = options.Value.DatabaseId;
            CollectionId = collectionId;
            this.partitionKey = partitionKey;
            partitionKeyProperties = BuildPartitionKeyProperties(typeof(TEntity), partitionKey, newtonsoftNames);
            client = cosmosClient;
            container = client.GetContainer(DatabaseId, CollectionId);
        }

        /// <summary>
        /// Restored from 8.0.0. Uses one <see cref="CosmosClient"/> shared per <see cref="Settings.Endpoint"/> and <see cref="Settings.Key"/> (Gateway mode, as in 8.0.0), built from <see cref="Settings"/> with the SDK default
        /// (Newtonsoft) serializer, the 8.0.0 JSON format: property names as written and <c>[JsonProperty]</c> honored, unlike the camelCase System.Text.Json of the other constructors, and uses
        /// <see cref="Settings.CollectionId"/> and <see cref="Settings.PartitionKey"/>.
        /// </summary>
        [Obsolete("Use Repository(CosmosClient, IOptions<Settings>) with a shared CosmosClient (see AddCosmosClient).")]
        public Repository(IOptions<Settings> options) : this(
            options,
            options.Value.CollectionId,
            options.Value.PartitionKey)
        { }

        /// <summary>
        /// Restored from 8.0.0. Uses one <see cref="CosmosClient"/> shared per <see cref="Settings.Endpoint"/> and <see cref="Settings.Key"/> (Gateway mode, as in 8.0.0), built from <see cref="Settings"/> with the SDK default
        /// (Newtonsoft) serializer, the 8.0.0 JSON format: property names as written and <c>[JsonProperty]</c> honored, unlike the camelCase System.Text.Json of the other constructors, uses
        /// <see cref="Settings.CollectionId"/> and overrides the partition key path.
        /// </summary>
        [Obsolete("Use Repository(CosmosClient, IOptions<Settings>, string, string) with a shared CosmosClient (see AddCosmosClient).")]
        public Repository(IOptions<Settings> options, string partitionKey) : this(
            options,
            options.Value.CollectionId,
            partitionKey)
        { }

        /// <summary>
        /// Restored from 8.0.0. Uses one <see cref="CosmosClient"/> shared per <see cref="Settings.Endpoint"/> and <see cref="Settings.Key"/> (Gateway mode, as in 8.0.0), built from <see cref="Settings"/> with the SDK default
        /// (Newtonsoft) serializer, the 8.0.0 JSON format: property names as written and <c>[JsonProperty]</c> honored, unlike the camelCase System.Text.Json of the other constructors and
        /// overrides both the collection id and the partition key path.
        /// </summary>
        [Obsolete("Use Repository(CosmosClient, IOptions<Settings>, string, string) with a shared CosmosClient (see AddCosmosClient).")]
        public Repository(IOptions<Settings> options, string collectionId, string partitionKey)
            : this(GetOrCreateClient(options.Value), options, collectionId, partitionKey, true)
        { }

        private static readonly ConcurrentDictionary<(string Endpoint, string Key), Lazy<CosmosClient>> sharedClients = new();

        // One client per account for the application lifetime. Never disposed, as the SDK guidance asks.
        internal static CosmosClient GetOrCreateClient(Settings settings)
        {
            var key = (settings.Endpoint, settings.Key);
            var entry = sharedClients.GetOrAdd(key, k => new Lazy<CosmosClient>(
                () => new CosmosClient(k.Endpoint, k.Key, CreateClientOptions()),
                LazyThreadSafetyMode.ExecutionAndPublication));
            try
            {
                return entry.Value;
            }
            catch
            {
                // Do not cache a failure: remove this exact entry, then rethrow the original exception.
                sharedClients.TryRemove(new KeyValuePair<(string Endpoint, string Key), Lazy<CosmosClient>>(key, entry));
                throw;
            }
        }

        internal static CosmosClientOptions CreateClientOptions()
        {
            // 8.0.0 connected in Gateway mode (HTTPS). No Serializer set: the SDK default (Newtonsoft, property
            // names as written) is the 8.0.0 JSON format.
            return new CosmosClientOptions { ConnectionMode = ConnectionMode.Gateway };
        }

        private static readonly ConditionalWeakTable<CosmosClient, ConcurrentDictionary<(string Database, string Collection), Lazy<Task>>> initializations = new();

        /// <summary>
        /// Creates the database and the container on first use, once per <see cref="CosmosClient"/>, database id and
        /// container id for the application lifetime, by calling <see cref="CreateDatabaseIfNotExistsAsync"/> and
        /// <see cref="CreateCollectionIfNotExistsAsync"/>. Concurrent first calls run the creation once. A failed or canceled
        /// creation is not cached: the next call tries again, and the caller gets the original exception.
        /// When two repository types share a container, only the overrides of the first one that runs are called.
        /// The base implementations of the <c>*InternalAsync</c> methods call this method. A subclass that overrides
        /// one of them without calling the base method must call this method before it uses the container.
        /// It completes at once for repositories built with the protected test constructors (no client).
        /// </summary>
        protected Task EnsureInitializedAsync()
            => client == null ? Task.CompletedTask : EnsureInitializedCoreAsync();

        private async Task EnsureInitializedCoreAsync()
        {
            var entries = initializations.GetValue(client, _ => new ConcurrentDictionary<(string, string), Lazy<Task>>());
            var key = (DatabaseId, CollectionId);
            var entry = entries.GetOrAdd(key, _ => new Lazy<Task>(InitializeAsync, LazyThreadSafetyMode.ExecutionAndPublication));
            try
            {
                await entry.Value.ConfigureAwait(false);
            }
            catch
            {
                // Do not cache a failure: remove this exact entry, then rethrow the original exception.
                entries.TryRemove(new KeyValuePair<(string, string), Lazy<Task>>(key, entry));
                throw;
            }
        }

        private async Task InitializeAsync()
        {
            await CreateDatabaseIfNotExistsAsync().ConfigureAwait(false);
            await CreateCollectionIfNotExistsAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// Creates the database if it does not exist. Override to customize database creation.
        /// </summary>
        protected virtual async Task CreateDatabaseIfNotExistsAsync()
        {
            await client.CreateDatabaseIfNotExistsAsync(DatabaseId).ConfigureAwait(false);
        }

        /// <summary>
        /// Creates the container if it does not exist, with a default throughput of 1000 RU/s.
        /// Override to customize container properties or throughput.
        /// </summary>
        protected virtual async Task CreateCollectionIfNotExistsAsync()
        {
            var database = client.GetDatabase(DatabaseId);

            // Probe existence via a metadata query so an existing container is reused as-is,
            // regardless of its partition key. A FeedIterator may return an empty page while
            // more results remain, so every page must be drained before concluding absence.
            var iterator = database.GetContainerQueryIterator<ContainerProperties>(
                new QueryDefinition("SELECT * FROM c WHERE c.id = @id").WithParameter("@id", CollectionId));
            while (iterator.HasMoreResults)
            {
                if ((await iterator.ReadNextAsync().ConfigureAwait(false)).Any())
                    return;
            }

            var pk = string.IsNullOrEmpty(partitionKey) ? "/_partitionKey" : partitionKey;
            await database.CreateContainerIfNotExistsAsync(
                new ContainerProperties(CollectionId, pk), throughput: 1000).ConfigureAwait(false);
        }

        /// <summary>
        /// Returns the entity with the given id, or <c>null</c> if not found.
        /// Only valid for containers without a configured partition key (<c>PartitionKey.None</c>).
        /// For any container with a partition key, use <see cref="GetByID(string, string)"/> instead.
        /// </summary>
        [Obsolete("Use GetByID(string id). The dynamic overload is removed in 11.0.0.")]
        public virtual async Task<TEntity> GetByID(dynamic id)
        {
            return await ReadItemInternalAsync(id.ToString());
        }

        /// <summary>
        /// Returns the entity with the given id, or <c>null</c> if not found.
        /// Only valid for containers without a configured partition key (<c>PartitionKey.None</c>).
        /// For any container with a partition key, use <see cref="GetByID(string, string)"/> instead.
        /// </summary>
        // 10.x: calls the obsolete dynamic member, so a subclass that overrides it keeps working when a caller
        // passes a string. 11.0.0 (#9) removes the dynamic member and moves the body here.
        public virtual Task<TEntity> GetByID(string id)
#pragma warning disable CS0618
            => GetByID((object)id);
#pragma warning restore CS0618

        /// <summary>
        /// Returns the entity identified by <paramref name="id"/> and <paramref name="partitionKeyValue"/>,
        /// or <c>null</c> if not found. Use this overload for any container with a configured partition key.
        /// </summary>
        public virtual async Task<TEntity> GetByID(string id, string partitionKeyValue)
        {
            ArgumentNullException.ThrowIfNull(partitionKeyValue);
            return await ReadItemInternalAsync(id, new PartitionKey(partitionKeyValue));
        }

        /// <summary>
        /// Core read operation by id only. Valid when no partition key is configured; throws otherwise.
        /// </summary>
        protected virtual async Task<TEntity> ReadItemInternalAsync(string id)
            => await ReadItemInternalAsync(id, ResolvePartitionKey());

        /// <summary>
        /// Core read operation with explicit partition key. Override to customize read behavior (e.g. caching).
        /// </summary>
        protected virtual async Task<TEntity> ReadItemInternalAsync(string id, PartitionKey partitionKey)
        {
            await EnsureInitializedAsync().ConfigureAwait(false);
            try
            {
                var response = await container.ReadItemAsync<TEntity>(id, partitionKey);
                return response.Resource;
            }
            catch (CosmosException e)
            {
                if (e.StatusCode == System.Net.HttpStatusCode.NotFound)
                    return default;
                else
                    throw;
            }
        }

        /// <summary>
        /// Returns all entities in the container. Use with caution on large collections.
        /// </summary>
        public virtual async Task<IEnumerable<TEntity>> GetAll()
        {
            return await QueryAllItemsInternalAsync();
        }

        /// <summary>
        /// Core full-scan operation. Override to customize or restrict full collection reads.
        /// </summary>
        protected virtual async Task<IEnumerable<TEntity>> QueryAllItemsInternalAsync()
        {
            await EnsureInitializedAsync().ConfigureAwait(false);
            var iterator = container.GetItemLinqQueryable<TEntity>().ToFeedIterator();
            var results = new List<TEntity>();
            while (iterator.HasMoreResults)
            {
                var response = await iterator.ReadNextAsync();
                results.AddRange(response.Resource);
            }
            return results;
        }

        /// <summary>
        /// Returns all entities matching the given predicate.
        /// </summary>
        public virtual async Task<IEnumerable<TEntity>> GetAll(Expression<Func<TEntity, bool>> predicate)
        {
            return await QueryItemsInternalAsync(predicate);
        }

        /// <summary>
        /// Core query operation. Override to customize query behavior (e.g. partition targeting).
        /// </summary>
        protected virtual async Task<IEnumerable<TEntity>> QueryItemsInternalAsync(Expression<Func<TEntity, bool>> predicate)
        {
            await EnsureInitializedAsync().ConfigureAwait(false);
            var queryable = container.GetItemLinqQueryable<TEntity>().Where(predicate);
            var iterator = queryable.ToFeedIterator();
            var results = new List<TEntity>();
            while (iterator.HasMoreResults)
            {
                var response = await iterator.ReadNextAsync();
                results.AddRange(response.Resource);
            }
            return results;
        }

        /// <summary>
        /// Inserts the entity and returns the generated id as <c>string</c>.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when <typeparamref name="TEntity"/> does not expose an <c>Id</c> or <c>id</c> property,
        /// or when the partition key path resolves to a null value on the entity.
        /// </exception>
        [Obsolete("In 11.0.0 Add returns Task<string>. To get the typed id now, call Add through IRepository<TEntity, string>.")]
        public virtual async Task<dynamic> Add(TEntity item)
        {
            return await CreateItemInternalAsync(item);
        }

        /// <summary>
        /// Inserts the entity and returns the generated id. Typed-key counterpart of <see cref="Add(TEntity)"/>:
        /// call it through <see cref="IRepository{TEntity, TKey}"/>.
        /// </summary>
        // 10.x: calls the obsolete dynamic member, so a subclass that overrides it keeps working when a caller
        // passes a string. 11.0.0 (#9) removes the dynamic member and moves the body here.
        async Task<string> IAdd<TEntity, string>.Add(TEntity entity)
        {
#pragma warning disable CS0618
            object id = await Add(entity);
#pragma warning restore CS0618
            return id?.ToString();
        }

        /// <summary>
        /// Core insert operation. Override to customize creation behavior.
        /// </summary>
        protected virtual async Task<dynamic> CreateItemInternalAsync(TEntity item)
        {
            if (ResolvedIdProperty == null)
                throw new InvalidOperationException($"Type {typeof(TEntity).Name} must expose an Id or id property.");

            var id = ResolvedIdProperty.GetValue(item)?.ToString();
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString();
                ResolvedIdProperty.SetValue(item, id);
            }

            await EnsureInitializedAsync().ConfigureAwait(false);
            await container.CreateItemAsync(item, ResolvePartitionKey(item)).ConfigureAwait(false);
            return id;
        }

        /// <summary>
        /// Replaces the entity with the given id.
        /// </summary>
        [Obsolete("Use Update(TEntity item, string id). The dynamic overload is removed in 11.0.0.")]
        public virtual async Task Update(TEntity item, dynamic id)
        {
            await ReplaceItemInternalAsync(item, id.ToString());
        }

        /// <summary>
        /// Replaces the entity with the given id.
        /// </summary>
        // 10.x: calls the obsolete dynamic member, so a subclass that overrides it keeps working when a caller
        // passes a string. 11.0.0 (#9) removes the dynamic member and moves the body here.
        public virtual Task Update(TEntity item, string id)
#pragma warning disable CS0618
            => Update(item, (object)id);
#pragma warning restore CS0618

        /// <summary>
        /// Core replace operation. Override to customize update behavior.
        /// </summary>
        protected virtual async Task ReplaceItemInternalAsync(TEntity item, string id)
        {
            await EnsureInitializedAsync().ConfigureAwait(false);
            await container.ReplaceItemAsync(item, id, ResolvePartitionKey(item)).ConfigureAwait(false);
        }

        /// <summary>
        /// Deletes the entity with the given id.
        /// Only valid for containers without a configured partition key (<c>PartitionKey.None</c>).
        /// For any container with a partition key, use <see cref="DeleteBy(string, string)"/> instead.
        /// </summary>
        [Obsolete("Use DeleteBy(string id). The dynamic overload is removed in 11.0.0.")]
        public virtual async Task DeleteBy(dynamic id)
        {
            await DeleteItemInternalAsync(id.ToString());
        }

        /// <summary>
        /// Deletes the entity with the given id.
        /// Only valid for containers without a configured partition key (<c>PartitionKey.None</c>).
        /// For any container with a partition key, use <see cref="DeleteBy(string, string)"/> instead.
        /// </summary>
        // 10.x: calls the obsolete dynamic member, so a subclass that overrides it keeps working when a caller
        // passes a string. 11.0.0 (#9) removes the dynamic member and moves the body here.
        public virtual Task DeleteBy(string id)
#pragma warning disable CS0618
            => DeleteBy((object)id);
#pragma warning restore CS0618

        /// <summary>
        /// Deletes the entity identified by <paramref name="id"/> and <paramref name="partitionKeyValue"/>.
        /// Use this overload for any container with a configured partition key.
        /// </summary>
        public virtual async Task DeleteBy(string id, string partitionKeyValue)
        {
            ArgumentNullException.ThrowIfNull(partitionKeyValue);
            await DeleteItemInternalAsync(id, new PartitionKey(partitionKeyValue));
        }

        /// <summary>
        /// Deletes the given entity. The entity must expose an <c>Id</c> or <c>id</c> property with a non-null value.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when <typeparamref name="TEntity"/> does not expose an <c>Id</c> or <c>id</c> property,
        /// when the property value is null, or when the partition key path resolves to a null value on the entity.
        /// </exception>
        public virtual async Task DeleteBy(TEntity entity)
        {
            if (ResolvedIdProperty == null)
                throw new InvalidOperationException($"Type {typeof(TEntity).Name} must expose an Id or id property.");
            var id = ResolvedIdProperty.GetValue(entity)?.ToString();
            if (id == null)
                throw new InvalidOperationException($"The Id property of {typeof(TEntity).Name} cannot be null.");
            await DeleteItemInternalAsync(entity, id);
        }

        /// <summary>
        /// Core delete operation by id only. Valid when no partition key is configured; throws otherwise.
        /// </summary>
        protected virtual async Task DeleteItemInternalAsync(string id)
            => await DeleteItemInternalAsync(id, ResolvePartitionKey());

        /// <summary>
        /// Core delete operation with explicit partition key. Called by <see cref="DeleteBy(string, string)"/>.
        /// Override to customize deletion behavior for id-based deletes. If you previously overrode
        /// <see cref="DeleteItemInternalAsync(string)"/> for custom deletion logic (audit, soft-delete, etc.),
        /// override this method as well so that <see cref="DeleteBy(string, string)"/> also goes through your custom logic.
        /// </summary>
        protected virtual async Task DeleteItemInternalAsync(string id, PartitionKey partitionKey)
        {
            await EnsureInitializedAsync().ConfigureAwait(false);
            await container.DeleteItemAsync<TEntity>(id, partitionKey).ConfigureAwait(false);
        }

        /// <summary>
        /// Core delete operation using the entity for partition key resolution. Called by <see cref="DeleteBy(TEntity)"/>.
        /// Override to customize deletion behavior for entity-based deletes. If you previously overrode
        /// <see cref="DeleteItemInternalAsync(string, PartitionKey)"/> for custom deletion logic (audit, soft-delete, etc.),
        /// override this method as well so that <see cref="DeleteBy(TEntity)"/> also goes through your custom logic.
        /// </summary>
        protected virtual async Task DeleteItemInternalAsync(TEntity entity, string id)
        {
            await EnsureInitializedAsync().ConfigureAwait(false);
            await container.DeleteItemAsync<TEntity>(id, ResolvePartitionKey(entity)).ConfigureAwait(false);
        }

        /// <summary>
        /// Returns <c>true</c> if an entity with the given id exists.
        /// Only valid for containers without a configured partition key (<c>PartitionKey.None</c>).
        /// For any container with a partition key, use <see cref="FindByID(string, string)"/> instead.
        /// </summary>
        [Obsolete("Use FindByID(string id). The dynamic overload is removed in 11.0.0.")]
        public virtual async Task<bool> FindByID(dynamic identity)
        {
            // Cast to object so the call keeps binding to GetByID(dynamic), which subclasses may override.
#pragma warning disable CS0618
            return (await GetByID((object)identity)) != null;
#pragma warning restore CS0618
        }

        /// <summary>
        /// Returns <c>true</c> if an entity with the given id exists.
        /// Only valid for containers without a configured partition key (<c>PartitionKey.None</c>).
        /// For any container with a partition key, use <see cref="FindByID(string, string)"/> instead.
        /// </summary>
        // 10.x: calls the obsolete dynamic member, so a subclass that overrides it keeps working when a caller
        // passes a string. 11.0.0 (#9) removes the dynamic member and moves the body here.
        public virtual Task<bool> FindByID(string id)
#pragma warning disable CS0618
            => FindByID((object)id);
#pragma warning restore CS0618

        /// <summary>
        /// Returns <c>true</c> if an entity with the given <paramref name="id"/> and
        /// <paramref name="partitionKeyValue"/> exists. Use this overload for any container
        /// with a configured partition key.
        /// </summary>
        public virtual async Task<bool> FindByID(string id, string partitionKeyValue)
        {
            return (await GetByID(id, partitionKeyValue)) != null;
        }
    }
}
