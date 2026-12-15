using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Infrastructure.Data.CosmosDb.Tests
{
    // The 8.0.0 members are [Obsolete]; these tests use them on purpose.
#pragma warning disable CS0618
    public class RestoredApiTests
    {
        // Same shape as the README for 10.x clients.
        class ReadmeStyleRepository : Repository<FakeEntity>
        {
            public ReadmeStyleRepository(CosmosClient client, IOptions<Settings> options)
                : base(client, options) { }

            // The constructor must not reach a database.
            protected override Task CreateDatabaseIfNotExistsAsync() => Task.CompletedTask;
            protected override Task CreateCollectionIfNotExistsAsync() => Task.CompletedTask;
        }

        [Test]
        public void Client_options_keep_the_SDK_default_timeout_and_use_Gateway_mode()
        {
            // Settings.TimeOut is not an input: it had no effect on requests in 8.0.0.
            var options = Repository<FakeEntity>.CreateClientOptions();

            Assert.That(options.RequestTimeout, Is.EqualTo(new CosmosClientOptions().RequestTimeout));
            Assert.That(options.ConnectionMode, Is.EqualTo(ConnectionMode.Gateway));
        }

        [Test]
        public void Restored_constructors_use_the_SDK_default_serializer_not_System_Text_Json()
        {
            var options = Repository<FakeEntity>.CreateClientOptions();

            Assert.That(options.Serializer, Is.Null);
            Assert.That(options.SerializerOptions, Is.Null);
        }

        private static Settings NewSettings(string? timeOut = null, string? key = null) => new()
        {
            Endpoint = $"https://t-{Guid.NewGuid():N}.documents.azure.com:443/",
            Key = key ?? Convert.ToBase64String(new byte[64]),
            TimeOut = timeOut!
        };

        [Test]
        public void Same_Endpoint_and_Key_share_one_client_across_Settings_objects()
        {
            var first = NewSettings("100");
            var second = new Settings { Endpoint = first.Endpoint, Key = first.Key, TimeOut = "9000" };

            Assert.That(Repository<FakeEntity>.GetOrCreateClient(second),
                Is.SameAs(Repository<FakeEntity>.GetOrCreateClient(first)));
        }

        [Test]
        public void A_different_Endpoint_or_Key_gets_a_different_client()
        {
            var settings = NewSettings();
            var otherEndpoint = new Settings { Endpoint = NewSettings().Endpoint, Key = settings.Key };
            var otherKey = new Settings
            {
                Endpoint = settings.Endpoint,
                Key = Convert.ToBase64String(Enumerable.Repeat((byte)1, 64).ToArray())
            };
            var client = Repository<FakeEntity>.GetOrCreateClient(settings);

            Assert.That(Repository<FakeEntity>.GetOrCreateClient(otherEndpoint), Is.Not.SameAs(client));
            Assert.That(Repository<FakeEntity>.GetOrCreateClient(otherKey), Is.Not.SameAs(client));
        }

        [Test]
        public void Concurrent_calls_with_the_same_settings_create_one_client()
        {
            var settings = NewSettings();

            var clients = Enumerable.Range(0, 32).AsParallel().WithDegreeOfParallelism(16)
                .Select(_ => Repository<FakeEntity>.GetOrCreateClient(settings))
                .ToArray();

            Assert.That(clients.Distinct().Count(), Is.EqualTo(1));
        }

        [Test]
        public void A_failed_client_creation_is_not_cached()
        {
            var bad = new Settings { Endpoint = "not a uri " + Guid.NewGuid().ToString("N"), Key = "x" };

            var first = Assert.Catch(() => Repository<FakeEntity>.GetOrCreateClient(bad));
            var second = Assert.Catch(() => Repository<FakeEntity>.GetOrCreateClient(bad));

            Assert.That(second, Is.Not.SameAs(first)); // created again, not the cached exception
            Assert.That(second.GetType(), Is.EqualTo(first.GetType()));
        }

        [Test]
        public void TimeOut_roundtrips_as_a_string()
        {
            var settings = new Settings { TimeOut = "100" };

            Assert.That(settings.TimeOut, Is.EqualTo("100"));
        }

        [Test]
        public void Restored_constructors_exist_with_the_8_0_0_signatures()
        {
            var signatures = typeof(Repository<FakeEntity>)
                .GetConstructors()
                .Select(c => string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name)))
                .ToArray();

            Assert.That(signatures, Does.Contain("IOptions`1 options"));
            Assert.That(signatures, Does.Contain("IOptions`1 options,String partitionKey"));
            Assert.That(signatures, Does.Contain("IOptions`1 options,String collectionId,String partitionKey"));
            Assert.That(signatures, Does.Contain("CosmosClient cosmosClient,IOptions`1 options"));
            Assert.That(signatures, Does.Contain(
                "CosmosClient cosmosClient,IOptions`1 options,String collectionId,String partitionKey"));
        }

        [Test]
        public void Restored_constructors_are_obsolete_without_a_removal_version()
        {
            var restored = typeof(Repository<FakeEntity>).GetConstructors()
                .Where(c => c.GetParameters().FirstOrDefault()?.ParameterType != typeof(CosmosClient)
                            && c.GetParameters().Length > 0)
                .ToArray();

            Assert.That(restored, Has.Length.EqualTo(3));
            foreach (var ctor in restored)
            {
                var attribute = (ObsoleteAttribute?)Attribute.GetCustomAttribute(ctor, typeof(ObsoleteAttribute));
                Assert.That(attribute, Is.Not.Null);
                Assert.That(attribute!.Message, Does.Contain("CosmosClient"));
                Assert.That(attribute.Message, Does.Not.Contain("remove").IgnoreCase);
            }
        }

        // 10.2.1 client: AddCosmosClient + AddScoped<OrderRepository>() as in the README. Repository<T> is
        // abstract, so DI only reads the constructors of the derived class; the new base constructors cannot
        // change the selection or make it ambiguous.
        [Test]
        public void DI_registration_from_the_README_resolves_with_the_10_x_constructor()
        {
            var services = new ServiceCollection();
            services.Configure<Settings>(s =>
            {
                s.Endpoint = "https://localhost:8081";
                s.Key = Convert.ToBase64String(new byte[64]);
                s.DatabaseId = "Db";
                s.CollectionId = "Items";
                s.PartitionKey = "/id";
            });
            services.AddCosmosClient();
            services.AddScoped<ReadmeStyleRepository>();

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            Assert.DoesNotThrow(() => scope.ServiceProvider.GetRequiredService<ReadmeStyleRepository>());
        }

        // A derived class that exposes both the 10.x and the restored constructor shape still resolves:
        // DI takes the constructor with the most resolvable parameters, the 10.x one.
        class BothShapesRepository : Repository<FakeEntity>
        {
            public string Used { get; }

            public BothShapesRepository(CosmosClient client, IOptions<Settings> options) : base(client, options)
                => Used = "10.x";

            public BothShapesRepository(IOptions<Settings> options) : base(options)
                => Used = "8.0.0";

            protected override Task CreateDatabaseIfNotExistsAsync() => Task.CompletedTask;
            protected override Task CreateCollectionIfNotExistsAsync() => Task.CompletedTask;
        }

        [Test]
        public void DI_prefers_the_10_x_constructor_when_a_class_has_both_shapes()
        {
            var services = new ServiceCollection();
            services.Configure<Settings>(s =>
            {
                s.Endpoint = "https://localhost:8081";
                s.Key = Convert.ToBase64String(new byte[64]);
                s.DatabaseId = "Db";
                s.CollectionId = "Items";
            });
            services.AddCosmosClient();
            services.AddScoped<BothShapesRepository>();

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            Assert.That(scope.ServiceProvider.GetRequiredService<BothShapesRepository>().Used, Is.EqualTo("10.x"));
        }
    }
#pragma warning restore CS0618
}
