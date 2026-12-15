using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Infrastructure.Data.CosmosDb.IntegrationTests
{
#pragma warning disable CS0618 // the restored 8.0.0 constructors are [Obsolete]; these tests use them on purpose.

    public enum GoldenStatus { Unknown = 0, Active = 1, Closed = 2 }

    public class GoldenNested
    {
        public string? City { get; set; }
        public int Number { get; set; }
    }

    // Carries both attribute families, so one entity works with every serializer path.
    public class GoldenEntity
    {
        [Newtonsoft.Json.JsonProperty("id")]
        [System.Text.Json.Serialization.JsonPropertyName("id")]
        public string? Id { get; set; }

        [Newtonsoft.Json.JsonProperty("cust_ref")]
        public string? Reference { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("stj_label")]
        public string? Label { get; set; }

        public string? PlainName { get; set; }
        public GoldenNested? Nested { get; set; }
        public GoldenStatus Status { get; set; }
        public DateTime CreatedAt { get; set; }
        public string? Missing { get; set; }
    }

    public class GoldenRestoredRepository : Repository<GoldenEntity>
    {
        public GoldenRestoredRepository(IOptions<Settings> options) : base(options) { }
    }

    public class GoldenClientRepository : Repository<GoldenEntity>
    {
        public GoldenClientRepository(CosmosClient client, IOptions<Settings> options) : base(client, options) { }
    }

    /// <summary>
    /// Pins the JSON written to the container for each serializer path. The expected strings were recorded from
    /// 10.2.2 (master before #32); a change here is a change of the data format.
    /// </summary>
    public class GoldenJsonTests
    {
        private static readonly string[] SystemProperties = { "_rid", "_self", "_etag", "_attachments", "_ts" };

        private static GoldenEntity NewEntity() => new()
        {
            Id = "golden-" + Guid.NewGuid().ToString("N"),
            Reference = "ref-1",
            Label = "label-1",
            PlainName = "Plain",
            Nested = new GoldenNested { City = "Lisbon", Number = 7 },
            Status = GoldenStatus.Closed,
            CreatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            Missing = null
        };

        private static async Task<string> WriteAndReadRawAsync(Repository<GoldenEntity> repo, GoldenEntity entity)
        {
            await repo.Add(entity);

            var container = CosmosEmulator.Client.GetContainer(CosmosEmulator.DatabaseId, "Orders");
            using var response = await container.ReadItemStreamAsync(entity.Id!, new PartitionKey(entity.Id));
            var node = (await JsonNode.ParseAsync(response.Content))!.AsObject();
            foreach (var name in SystemProperties)
                node.Remove(name);
            return node.ToJsonString().Replace(entity.Id!, "<id>");
        }

        private static IOptions<Settings> Options() => CosmosEmulator.CreateOptions("Orders", "/id");

        private static CosmosClient ClientFrom(Action<IServiceCollection> register)
        {
            var services = new ServiceCollection();
            services.AddSingleton(Options());
            register(services);
            return services.BuildServiceProvider().GetRequiredService<CosmosClient>();
        }

        [Test]
        public async Task Restored_constructors_write_the_8_0_0_format()
        {
            await CosmosEmulator.RequireAsync();

            var actual = await WriteAndReadRawAsync(new GoldenRestoredRepository(Options()), NewEntity());

            Assert.That(actual, Is.EqualTo("{\"id\":\"<id>\",\"cust_ref\":\"ref-1\",\"Label\":\"label-1\",\"PlainName\":\"Plain\",\"Nested\":{\"City\":\"Lisbon\",\"Number\":7},\"Status\":2,\"CreatedAt\":\"2026-01-02T03:04:05Z\",\"Missing\":null}"));
        }

        [Test]
        public async Task AddCosmosClient_writes_camelCase_System_Text_Json()
        {
            await CosmosEmulator.RequireAsync();

            var client = ClientFrom(s => s.AddCosmosClient());
            var actual = await WriteAndReadRawAsync(new GoldenClientRepository(client, Options()), NewEntity());

            Assert.That(actual, Is.EqualTo("{\"id\":\"<id>\",\"reference\":\"ref-1\",\"stj_label\":\"label-1\",\"plainName\":\"Plain\",\"nested\":{\"city\":\"Lisbon\",\"number\":7},\"status\":2,\"createdAt\":\"2026-01-02T03:04:05Z\",\"missing\":null}"));
        }

        [Test]
        public async Task AddCosmosClientWithNewtonsoft_writes_camelCase_Newtonsoft()
        {
            await CosmosEmulator.RequireAsync();

            var client = ClientFrom(s => s.AddCosmosClientWithNewtonsoft());
            var actual = await WriteAndReadRawAsync(new GoldenClientRepository(client, Options()), NewEntity());

            Assert.That(actual, Is.EqualTo("{\"id\":\"<id>\",\"cust_ref\":\"ref-1\",\"label\":\"label-1\",\"plainName\":\"Plain\",\"nested\":{\"city\":\"Lisbon\",\"number\":7},\"status\":2,\"createdAt\":\"2026-01-02T03:04:05Z\",\"missing\":null}"));
        }
    }

#pragma warning restore CS0618
}
