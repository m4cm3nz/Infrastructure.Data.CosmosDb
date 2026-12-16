#pragma warning disable CS0618 // These tests exercise the obsolete dynamic API on purpose (it stays until 11.0.0).
using Infrastructure.Data.CosmosDb;
using Microsoft.Azure.Cosmos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Infrastructure.Data.CosmosDb.Tests
{
    // --- Entities ---

    public class FakeEntity
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
    }

    public class FakeEntityWithJsonProperty
    {
        [JsonPropertyName("id")]
        public string? DocumentId { get; set; }
        public string? Name { get; set; }
    }

    public class FakeNestedHeader
    {
        public string? VersionCode { get; set; }
    }

    public class FakeEntityWithNestedPk
    {
        public string? Id { get; set; }
        public FakeNestedHeader? Header { get; set; }
        public string? Name { get; set; }
    }

    // A nested type whose C# property name differs from its JSON name.
    public class FakeNestedHeaderWithJsonName
    {
        [JsonPropertyName("VersionCode")]
        public string? Code { get; set; }
    }

    public class FakeEntityWithJsonNamedNestedPk
    {
        public string? Id { get; set; }
        [JsonPropertyName("Header")]
        public FakeNestedHeaderWithJsonName? ResponseHeader { get; set; }
        public string? Name { get; set; }
    }

    // --- Test repositories ---

    class TestRepository : Repository<FakeEntity>
    {
        private readonly Dictionary<string, FakeEntity> store = new();

        public TestRepository() : base() { }

        protected override Task<FakeEntity> ReadItemInternalAsync(string id)
        {
            store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }

        protected override Task<IEnumerable<FakeEntity>> QueryAllItemsInternalAsync()
            => Task.FromResult<IEnumerable<FakeEntity>>(new List<FakeEntity>(store.Values));

        protected override Task<IEnumerable<FakeEntity>> QueryItemsInternalAsync(System.Linq.Expressions.Expression<Func<FakeEntity, bool>> predicate)
        {
            var func = predicate.Compile();
            return Task.FromResult(store.Values.Where(func));
        }

        protected override Task<dynamic> CreateItemInternalAsync(FakeEntity item)
        {
            if (string.IsNullOrEmpty(item.Id)) item.Id = Guid.NewGuid().ToString();
            store[item.Id] = item;
            return Task.FromResult<object>(item.Id);
        }

        protected override Task ReplaceItemInternalAsync(FakeEntity item, string id)
        {
            store[id] = item;
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(string id)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(string id, PartitionKey partitionKey)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(FakeEntity entity, string id)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task<FakeEntity> ReadItemInternalAsync(string id, PartitionKey partitionKey)
        {
            store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }
    }

    class TestRepositoryWithJsonProperty : Repository<FakeEntityWithJsonProperty>
    {
        private readonly Dictionary<string, FakeEntityWithJsonProperty> store = new();

        public TestRepositoryWithJsonProperty() : base() { }

        protected override Task<FakeEntityWithJsonProperty> ReadItemInternalAsync(string id)
        {
            store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }

        protected override Task<dynamic> CreateItemInternalAsync(FakeEntityWithJsonProperty item)
        {
            if (string.IsNullOrEmpty(item.DocumentId)) item.DocumentId = Guid.NewGuid().ToString();
            store[item.DocumentId] = item;
            return Task.FromResult<object>(item.DocumentId);
        }

        protected override Task DeleteItemInternalAsync(string id)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(string id, PartitionKey partitionKey)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(FakeEntityWithJsonProperty entity, string id)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task<FakeEntityWithJsonProperty> ReadItemInternalAsync(string id, PartitionKey partitionKey)
        {
            store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }
    }

    /// <summary>
    /// Tracks which overload was called to verify dispatch behavior.
    /// </summary>
    class TrackingRepository : Repository<FakeEntity>
    {
        private readonly Dictionary<string, FakeEntity> store = new();
        public bool StringOverloadCalled { get; private set; }
        public bool EntityOverloadCalled { get; private set; }
        public bool StringPkOverloadCalled { get; private set; }

        public TrackingRepository() : base() { }

        protected override Task<dynamic> CreateItemInternalAsync(FakeEntity item)
        {
            if (string.IsNullOrEmpty(item.Id)) item.Id = Guid.NewGuid().ToString();
            store[item.Id] = item;
            return Task.FromResult<object>(item.Id);
        }

        protected override Task<FakeEntity> ReadItemInternalAsync(string id)
        {
            store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }

        protected override Task DeleteItemInternalAsync(string id)
        {
            StringOverloadCalled = true;
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(string id, PartitionKey partitionKey)
        {
            StringPkOverloadCalled = true;
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(FakeEntity entity, string id)
        {
            EntityOverloadCalled = true;
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task<FakeEntity> ReadItemInternalAsync(string id, PartitionKey partitionKey)
        {
            store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }
    }

    class TestRepositoryWithNestedPk : Repository<FakeEntityWithNestedPk>
    {
        private readonly Dictionary<string, FakeEntityWithNestedPk> store = new();

        public TestRepositoryWithNestedPk() : base("/Header.VersionCode") { }

        protected override Task<FakeEntityWithNestedPk> ReadItemInternalAsync(string id)
        {
            store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }

        protected override Task<dynamic> CreateItemInternalAsync(FakeEntityWithNestedPk item)
        {
            if (string.IsNullOrEmpty(item.Id)) item.Id = Guid.NewGuid().ToString();
            store[item.Id] = item;
            return Task.FromResult<object>(item.Id);
        }

        protected override Task DeleteItemInternalAsync(string id)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(string id, PartitionKey partitionKey)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(FakeEntityWithNestedPk entity, string id)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task<FakeEntityWithNestedPk> ReadItemInternalAsync(string id, PartitionKey partitionKey)
        {
            store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }
    }

    // Validates that the old single-arg path throws when a partition key is configured.
    // Overrides only the new PartitionKey overloads, leaving the legacy ones to hit the base class.
    class TestRepositoryThrowsOnLegacyPath : Repository<FakeEntityWithNestedPk>
    {
        public TestRepositoryThrowsOnLegacyPath() : base("/Header.VersionCode") { }

        protected override Task<FakeEntityWithNestedPk> ReadItemInternalAsync(string id, PartitionKey partitionKey)
            => Task.FromResult<FakeEntityWithNestedPk>(null!);

        protected override Task DeleteItemInternalAsync(string id, PartitionKey partitionKey)
            => Task.CompletedTask;

        protected override Task DeleteItemInternalAsync(FakeEntityWithNestedPk entity, string id)
            => Task.CompletedTask;

        protected override Task<dynamic> CreateItemInternalAsync(FakeEntityWithNestedPk item)
        {
            item.Id ??= "fake-id";
            return Task.FromResult<dynamic>(item.Id);
        }
    }

    // --- Tests ---

    public class RepositoryTests
    {
        [Test]
        public async Task Add_And_GetById_Should_Work()
        {
            var repo = new TestRepository();
            var entity = new FakeEntity { Name = "test" };

            var id = await repo.Add(entity);
            Assert.That(id, Is.Not.Null);

            var fetched = await repo.GetByID(id);
            Assert.That(fetched, Is.Not.Null);
            Assert.That(fetched.Name, Is.EqualTo("test"));
        }

        [Test]
        public async Task Update_Should_Replace()
        {
            var repo = new TestRepository();
            var entity = new FakeEntity { Name = "test" };
            var id = await repo.Add(entity);

            entity.Name = "updated";
            await repo.Update(entity, id);

            var fetched = await repo.GetByID(id);
            Assert.That(fetched.Name, Is.EqualTo("updated"));
        }

        [Test]
        public async Task DeleteBy_Id_Should_Remove()
        {
            var repo = new TestRepository();
            var entity = new FakeEntity { Name = "test" };
            var id = await repo.Add(entity);

            await repo.DeleteBy(id);
            var fetched = await repo.GetByID(id);
            Assert.That(fetched, Is.Null);
        }

        [Test]
        public async Task DeleteBy_Entity_Should_Remove()
        {
            var repo = new TestRepository();
            var entity = new FakeEntity { Name = "test" };
            await repo.Add(entity);

            await repo.DeleteBy(entity);
            var fetched = await repo.GetByID(entity.Id);
            Assert.That(fetched, Is.Null);
        }

        [Test]
        public async Task GetAll_Should_Return_All_Items()
        {
            var repo = new TestRepository();
            await repo.Add(new FakeEntity { Name = "a" });
            await repo.Add(new FakeEntity { Name = "b" });

            var results = await repo.GetAll();
            Assert.That(results.Count(), Is.EqualTo(2));
        }

        [Test]
        public async Task Add_With_JsonPropertyName_Should_Resolve_Id()
        {
            var repo = new TestRepositoryWithJsonProperty();
            var entity = new FakeEntityWithJsonProperty { Name = "test" };

            var id = await repo.Add(entity);
            Assert.That(id, Is.Not.Null);

            var fetched = await repo.GetByID(id);
            Assert.That(fetched, Is.Not.Null);
            Assert.That(fetched.Name, Is.EqualTo("test"));
        }

        [Test]
        public async Task DeleteBy_Entity_With_JsonPropertyName_Should_Remove()
        {
            var repo = new TestRepositoryWithJsonProperty();
            var entity = new FakeEntityWithJsonProperty { Name = "test" };
            await repo.Add(entity);

            await repo.DeleteBy(entity);
            var fetched = await repo.GetByID(entity.DocumentId);
            Assert.That(fetched, Is.Null);
        }

        [Test]
        public async Task GetAll_With_Predicate_Should_Filter()
        {
            var repo = new TestRepository();
            await repo.Add(new FakeEntity { Name = "a" });
            await repo.Add(new FakeEntity { Name = "b" });

            var results = await repo.GetAll(x => x.Name == "a");
            Assert.That(results, Has.Exactly(1).Items);
        }

        // --- Partition key dispatch tests ---

        [Test]
        public async Task DeleteBy_Id_Calls_StringId_Overload()
        {
            var repo = new TrackingRepository();
            var entity = new FakeEntity { Name = "test" };
            var id = await repo.Add(entity);

            await repo.DeleteBy(id);

            Assert.That(repo.StringOverloadCalled, Is.True);
            Assert.That(repo.EntityOverloadCalled, Is.False);
        }

        [Test]
        public async Task DeleteBy_Entity_Calls_Entity_Overload()
        {
            var repo = new TrackingRepository();
            var entity = new FakeEntity { Name = "test" };
            await repo.Add(entity);

            await repo.DeleteBy(entity);

            Assert.That(repo.EntityOverloadCalled, Is.True);
            Assert.That(repo.StringOverloadCalled, Is.False);
        }

        // --- Partition key path validation tests ---

        [Test]
        public void Constructor_WithInvalidPartitionKeyPath_DoesNotThrow()
        {
            // Unresolvable path falls back to PartitionKey.None — not a hard error.
            var repo = new InvalidPkPathRepository();
            Assert.That(repo, Is.Not.Null);
        }

        [Test]
        public void Constructor_WithValidNestedPartitionKeyPath_DoesNotThrow()
        {
            var repo = new TestRepositoryWithNestedPk();
            Assert.That(repo, Is.Not.Null);
        }

        [Test]
        public async Task Add_And_Delete_WithNestedPartitionKey_Should_Work()
        {
            var repo = new TestRepositoryWithNestedPk();
            var entity = new FakeEntityWithNestedPk
            {
                Name = "test",
                Header = new FakeNestedHeader { VersionCode = "v1" }
            };

            var id = await repo.Add(entity);
            Assert.That(id, Is.Not.Null);

            await repo.DeleteBy(entity);
            var fetched = await repo.GetByID(entity.Id, "v1");
            Assert.That(fetched, Is.Null);
        }

        // --- New two-argument API tests ---

        [Test]
        public async Task GetByID_WithPartitionKey_ReturnsCorrectEntity()
        {
            var repo = new TestRepositoryWithNestedPk();
            var entity = new FakeEntityWithNestedPk { Name = "test", Header = new FakeNestedHeader { VersionCode = "v1" } };
            var id = (string)await repo.Add(entity);

            var fetched = await repo.GetByID(id, "v1");
            Assert.That(fetched, Is.Not.Null);
            Assert.That(fetched.Name, Is.EqualTo("test"));
        }

        [Test]
        public async Task FindByID_WithPartitionKey_ReturnsTrueForExisting()
        {
            var repo = new TestRepositoryWithNestedPk();
            var entity = new FakeEntityWithNestedPk { Name = "test", Header = new FakeNestedHeader { VersionCode = "v1" } };
            var id = (string)await repo.Add(entity);

            Assert.That(await repo.FindByID(id, "v1"), Is.True);
            Assert.That(await repo.FindByID("does-not-exist", "v1"), Is.False);
        }

        [Test]
        public async Task DeleteBy_WithPartitionKey_RemovesEntity()
        {
            var repo = new TestRepositoryWithNestedPk();
            var entity = new FakeEntityWithNestedPk { Name = "test", Header = new FakeNestedHeader { VersionCode = "v1" } };
            var id = (string)await repo.Add(entity);

            await repo.DeleteBy(id, "v1");
            var fetched = await repo.GetByID(id, "v1");
            Assert.That(fetched, Is.Null);
        }

        [Test]
        public async Task DeleteBy_WithPartitionKey_Calls_StringPk_Overload()
        {
            var repo = new TrackingRepository();
            var entity = new FakeEntity { Name = "test" };
            var id = (string)await repo.Add(entity);

            await repo.DeleteBy(id, "any-pk");

            Assert.That(repo.StringPkOverloadCalled, Is.True);
            Assert.That(repo.StringOverloadCalled, Is.False);
            Assert.That(repo.EntityOverloadCalled, Is.False);
        }

        // --- JsonPropertyName fallback in partition key path resolution ---

        [Test]
        public void Constructor_WithJsonPropertyNamedPartitionKey_DoesNotThrow()
        {
            var repo = new TestRepositoryWithJsonNamedNestedPk();
            Assert.That(repo, Is.Not.Null);
        }

        [Test]
        public async Task Add_WithJsonPropertyNamedPartitionKey_ResolvesKeyFromEntity()
        {
            var repo = new TestRepositoryWithJsonNamedNestedPk();
            var entity = new FakeEntityWithJsonNamedNestedPk
            {
                Name = "test",
                ResponseHeader = new FakeNestedHeaderWithJsonName { Code = "v2" }
            };

            var id = await repo.Add(entity);
            var fetched = await repo.GetByID((string)id, "v2");
            Assert.That(fetched, Is.Not.Null);
            Assert.That(fetched.Name, Is.EqualTo("test"));
        }

        // --- Legacy path throws when PK is configured ---

        [Test]
        public async Task GetByID_LegacyOverload_WhenPkConfigured_ThrowsInvalidOperationException()
        {
            var repo = new TestRepositoryThrowsOnLegacyPath();
            await Assert.ThatAsync(() => repo.GetByID("any-id"), Throws.TypeOf<InvalidOperationException>());
        }

        [Test]
        public async Task DeleteBy_LegacyOverload_WhenPkConfigured_ThrowsInvalidOperationException()
        {
            var repo = new TestRepositoryThrowsOnLegacyPath();
            await Assert.ThatAsync(() => repo.DeleteBy("any-id"), Throws.TypeOf<InvalidOperationException>());
        }
    }

    // Intentionally broken: Header exists but VersionCode.NonExistent does not.
    class InvalidPkPathRepository : Repository<FakeEntityWithNestedPk>
    {
        public InvalidPkPathRepository() : base("/Header.NonExistent") { }
    }

    class TestRepositoryWithJsonNamedNestedPk : Repository<FakeEntityWithJsonNamedNestedPk>
    {
        private readonly Dictionary<string, FakeEntityWithJsonNamedNestedPk> store = new();

        // Path uses JSON property names: Header (mapped via [JsonPropertyName]) and VersionCode (also via [JsonPropertyName])
        public TestRepositoryWithJsonNamedNestedPk() : base("/Header.VersionCode") { }

        protected override Task<FakeEntityWithJsonNamedNestedPk> ReadItemInternalAsync(string id, PartitionKey partitionKey)
        {
            store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }

        protected override Task<dynamic> CreateItemInternalAsync(FakeEntityWithJsonNamedNestedPk item)
        {
            if (string.IsNullOrEmpty(item.Id)) item.Id = Guid.NewGuid().ToString();
            store[item.Id] = item;
            return Task.FromResult<dynamic>(item.Id);
        }

        protected override Task DeleteItemInternalAsync(FakeEntityWithJsonNamedNestedPk entity, string id)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(string id, PartitionKey partitionKey)
        {
            store.Remove(id);
            return Task.CompletedTask;
        }
    }
}
