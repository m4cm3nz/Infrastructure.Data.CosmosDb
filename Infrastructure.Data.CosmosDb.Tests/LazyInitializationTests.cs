using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Infrastructure.Data.CosmosDb.Tests
{
    // The initialization cache is static and keyed by client, so each test builds its own CosmosClient.
    public class LazyInitializationTests
    {
        sealed class Counters
        {
            public int Databases;
            public int Collections;
            public int FailuresLeft;
            public TaskCompletionSource? Gate;
        }

        class CountingRepository : Repository<FakeEntity>
        {
            private readonly Counters counters;

            public CountingRepository(CosmosClient client, IOptions<Settings> options, Counters counters)
                : base(client, options) => this.counters = counters;

            public Task Ensure() => EnsureInitializedAsync();

            protected override async Task CreateDatabaseIfNotExistsAsync()
            {
                Interlocked.Increment(ref counters.Databases);
                if (counters.Gate != null)
                    await counters.Gate.Task;
                if (Interlocked.Decrement(ref counters.FailuresLeft) >= 0)
                    throw new InvalidOperationException("boom");
            }

            protected override Task CreateCollectionIfNotExistsAsync()
            {
                Interlocked.Increment(ref counters.Collections);
                return Task.CompletedTask;
            }
        }

        // A client builds no connection until the first request, so it is safe in unit tests.
        private static CosmosClient NewClient() =>
            new($"https://t-{Guid.NewGuid():N}.documents.azure.com:443/", Convert.ToBase64String(new byte[64]));

        private static IOptions<Settings> Options(string database = "db", string collection = "col") =>
            Microsoft.Extensions.Options.Options.Create(new Settings { DatabaseId = database, CollectionId = collection, PartitionKey = "/id" });

        [Test]
        public void The_constructor_does_not_run_the_initialization()
        {
            var counters = new Counters();
            using var client = NewClient();

            _ = new CountingRepository(client, Options(), counters);

            Assert.That(counters.Databases, Is.Zero);
            Assert.That(counters.Collections, Is.Zero);
        }

        [Test]
        public async Task Many_instances_with_the_same_client_database_and_container_initialize_once()
        {
            var counters = new Counters();
            using var client = NewClient();

            for (var i = 0; i < 5; i++)
                await new CountingRepository(client, Options(), counters).Ensure();

            Assert.That(counters.Databases, Is.EqualTo(1));
            Assert.That(counters.Collections, Is.EqualTo(1));
        }

        [Test]
        public async Task A_different_container_or_client_initializes_again()
        {
            var counters = new Counters();
            using var client = NewClient();
            using var other = NewClient();

            await new CountingRepository(client, Options("db", "a"), counters).Ensure();
            await new CountingRepository(client, Options("db", "b"), counters).Ensure();
            await new CountingRepository(other, Options("db", "a"), counters).Ensure();

            Assert.That(counters.Databases, Is.EqualTo(3));
        }

        [Test]
        public async Task A_faulted_attempt_is_not_cached_and_the_next_call_runs_again()
        {
            var counters = new Counters { FailuresLeft = 1 };
            using var client = NewClient();
            var repository = new CountingRepository(client, Options(), counters);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => repository.Ensure());
            Assert.That(ex!.Message, Is.EqualTo("boom"));

            await repository.Ensure();
            await repository.Ensure();

            Assert.That(counters.Databases, Is.EqualTo(2));
            Assert.That(counters.Collections, Is.EqualTo(1));
        }

        [Test]
        public async Task Concurrent_first_calls_run_the_initialization_once()
        {
            var counters = new Counters { Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
            using var client = NewClient();

            var calls = new List<Task>();
            for (var i = 0; i < 20; i++)
            {
                var repository = new CountingRepository(client, Options(), counters);
                calls.Add(Task.Run(repository.Ensure));
            }
            counters.Gate.SetResult();
            await Task.WhenAll(calls);

            Assert.That(counters.Databases, Is.EqualTo(1));
            Assert.That(counters.Collections, Is.EqualTo(1));
        }

        [Test]
        public async Task A_faulted_attempt_fails_all_concurrent_callers_and_the_next_call_retries()
        {
            var counters = new Counters
            {
                FailuresLeft = 1,
                Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
            };
            using var client = NewClient();
            var repository = new CountingRepository(client, Options(), counters);

            var first = repository.Ensure();
            var second = repository.Ensure();
            counters.Gate.SetResult();

            await Assert.ThrowsAsync<InvalidOperationException>(() => first);
            await Assert.ThrowsAsync<InvalidOperationException>(() => second);
            await repository.Ensure();

            Assert.That(counters.Databases, Is.EqualTo(2));
        }

        class TestConstructorRepository : Repository<FakeEntity>
        {
            public Task Ensure() => EnsureInitializedAsync();
        }

        [Test]
        public void The_protected_test_constructors_do_not_initialize_and_do_not_throw()
        {
            Assert.That(new TestConstructorRepository().Ensure().IsCompletedSuccessfully, Is.True);
        }
    }
}
