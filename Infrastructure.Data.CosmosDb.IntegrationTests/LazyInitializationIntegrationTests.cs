using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Infrastructure.Data.CosmosDb.IntegrationTests
{
    public class LazyInitializationIntegrationTests
    {
        class CountingOrderRepository : Repository<OrderEntity>
        {
            private readonly int[] counters;

            public CountingOrderRepository(CosmosClient client, IOptions<Settings> options, int[] counters)
                : base(client, options) => this.counters = counters;

            protected override Task CreateDatabaseIfNotExistsAsync()
            {
                Interlocked.Increment(ref counters[0]);
                return base.CreateDatabaseIfNotExistsAsync();
            }

            // The dev emulator allows 3 containers and the shared tests use them all, so these tests do not
            // create one. The container creation on first use is covered by the CRUD tests (CosmosEmulator).
            protected override Task CreateCollectionIfNotExistsAsync()
            {
                Interlocked.Increment(ref counters[1]);
                return Task.CompletedTask;
            }

            public Task Ensure() => EnsureInitializedAsync();
        }

        // Own client and own database per test: the initialization cache is static and keyed by client.
        private static CosmosClient NewClient() => new(CosmosEmulator.Endpoint, CosmosEmulator.Key,
            new CosmosClientOptions { ConnectionMode = ConnectionMode.Gateway, Serializer = new CosmosStjSerializer() });

        private static IOptions<Settings> Options(string database, string collection) =>
            Microsoft.Extensions.Options.Options.Create(new Settings
            {
                Endpoint = CosmosEmulator.Endpoint,
                Key = CosmosEmulator.Key,
                DatabaseId = database,
                CollectionId = collection,
                PartitionKey = "/id"
            });

        private static async Task<bool> DatabaseExistsAsync(CosmosClient client, string database)
        {
            using var iterator = client.GetDatabaseQueryIterator<DatabaseProperties>(
                new QueryDefinition("SELECT * FROM c WHERE c.id = @id").WithParameter("@id", database));
            while (iterator.HasMoreResults)
                if ((await iterator.ReadNextAsync()).Count > 0)
                    return true;
            return false;
        }

        [Test]
        public async Task The_database_is_created_on_first_use_not_in_the_constructor()
        {
            await CosmosEmulator.RequireAsync();
            var database = "Lazy" + Guid.NewGuid().ToString("N");
            using var client = NewClient();
            try
            {
                var counters = new int[2];
                var repository = new CountingOrderRepository(client, Options(database, "Orders"), counters);

                Assert.That(await DatabaseExistsAsync(client, database), Is.False);
                Assert.That(counters, Is.EqualTo(new[] { 0, 0 }));

                await repository.Ensure();

                Assert.That(await DatabaseExistsAsync(client, database), Is.True);
                Assert.That(counters, Is.EqualTo(new[] { 1, 1 }));
            }
            finally
            {
                try { await client.GetDatabase(database).DeleteAsync(); } catch { }
            }
        }

        [Test]
        public async Task Concurrent_first_calls_create_the_database_once()
        {
            await CosmosEmulator.RequireAsync();
            var database = "Lazy" + Guid.NewGuid().ToString("N");
            using var client = NewClient();
            try
            {
                var counters = new int[2];
                var calls = new List<Task>();
                for (var i = 0; i < 10; i++)
                {
                    var repository = new CountingOrderRepository(client, Options(database, "Orders"), counters);
                    calls.Add(Task.Run(repository.Ensure));
                }
                await Task.WhenAll(calls);

                Assert.That(counters, Is.EqualTo(new[] { 1, 1 }));
                Assert.That(await DatabaseExistsAsync(client, database), Is.True);
            }
            finally
            {
                try { await client.GetDatabase(database).DeleteAsync(); } catch { }
            }
        }

        [Test]
        public async Task A_connection_error_surfaces_on_the_first_operation_not_in_the_constructor()
        {
            await CosmosEmulator.RequireAsync();
            using var client = new CosmosClient("https://localhost:1/", CosmosEmulator.Key,
                new CosmosClientOptions
                {
                    ConnectionMode = ConnectionMode.Gateway,
                    RequestTimeout = TimeSpan.FromSeconds(3),
                    MaxRetryAttemptsOnRateLimitedRequests = 0
                });

            var repository = new OrderRepository(client, Options("Unreachable", "Orders"));

            Assert.That(() => repository.GetAll(), Throws.Exception);
        }
    }
}
