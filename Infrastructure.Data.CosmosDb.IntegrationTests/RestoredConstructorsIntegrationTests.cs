using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Infrastructure.Data.CosmosDb.IntegrationTests
{
#pragma warning disable CS0618 // the restored 8.0.0 members are [Obsolete]; these tests use them on purpose.

    // One repository per restored 8.0.0 constructor. Each one builds its own CosmosClient from Settings.
    // They reuse the containers that CosmosEmulator creates up front: the dev emulator allows only 3.
    public class RestoredOneArgRepository : Repository<LegacyOrder>
    {
        public RestoredOneArgRepository(IOptions<Settings> options) : base(options) { }
    }

    public class RestoredTwoArgRepository : Repository<LegacyOrder>
    {
        public RestoredTwoArgRepository(IOptions<Settings> options, string partitionKey)
            : base(options, partitionKey) { }
    }

    public class RestoredThreeArgRepository : Repository<LegacyOrder>
    {
        public RestoredThreeArgRepository(IOptions<Settings> options, string collectionId, string partitionKey)
            : base(options, collectionId, partitionKey) { }
    }

    // 8.0.0 shape: Newtonsoft attributes and PascalCase property names.
    public class LegacyOrder
    {
        [Newtonsoft.Json.JsonProperty("id")]
        public string? Id { get; set; }
        public string? CustomerName { get; set; }
        [Newtonsoft.Json.JsonProperty("cust_ref")]
        public string? Reference { get; set; }
    }

    public class LegacyOrderRepository : Repository<LegacyOrder>
    {
        public LegacyOrderRepository(IOptions<Settings> options) : base(options) { }
    }

    public class LegacyTenantDoc
    {
        [Newtonsoft.Json.JsonProperty("id")]
        public string? Id { get; set; }
        [Newtonsoft.Json.JsonProperty("tenantId")]
        public string? Owner { get; set; }
    }

    public class LegacyTenantRepository : Repository<LegacyTenantDoc>
    {
        public LegacyTenantRepository(IOptions<Settings> options) : base(options) { }
    }

    public class RestoredConstructorsIntegrationTests
    {
        [Test]
        public async Task Partition_key_path_resolves_through_a_JsonProperty_name()
        {
            await CosmosEmulator.RequireAsync();

            var repo = new LegacyTenantRepository(CosmosEmulator.CreateOptions("Tenants", "/tenantId"));
            var id = (string)await repo.Add(new LegacyTenantDoc { Owner = "acme" });

            Assert.That(await repo.GetByID(id, "acme"), Is.Not.Null);
            await repo.DeleteBy(id, "acme");
            Assert.That(await repo.GetByID(id, "acme"), Is.Null);
        }

        [Test]
        public async Task Restored_constructor_writes_the_8_0_0_JSON_format_and_LINQ_finds_it()
        {
            await CosmosEmulator.RequireAsync();

            var repo = new LegacyOrderRepository(CosmosEmulator.CreateOptions("Orders", "/id"));
            var marker = System.Guid.NewGuid().ToString("N");
            var id = (string)await repo.Add(new LegacyOrder { CustomerName = "Legacy", Reference = marker });

            // Raw document: names as 8.0.0 wrote them (PascalCase, [JsonProperty] name), not camelCase.
            var container = CosmosEmulator.Client.GetContainer(CosmosEmulator.DatabaseId, "Orders");
            using var response = await container.ReadItemStreamAsync(id, new Microsoft.Azure.Cosmos.PartitionKey(id));
            using var json = await JsonDocument.ParseAsync(response.Content);
            var names = json.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
            Assert.That(names, Does.Contain("id"));
            Assert.That(names, Does.Contain("CustomerName"));
            Assert.That(names, Does.Contain("cust_ref"));
            Assert.That(names, Does.Not.Contain("customerName"));
            Assert.That(names, Does.Not.Contain("Reference"));

            // LINQ by a non-key property uses the same names.
            var found = (await repo.GetAll(o => o.Reference == marker)).ToList();
            Assert.That(found, Has.Count.EqualTo(1));
            Assert.That(found[0].CustomerName, Is.EqualTo("Legacy"));
            var byName = (await repo.GetAll(o => o.CustomerName == "Legacy" && o.Reference == marker)).ToList();
            Assert.That(byName, Has.Count.EqualTo(1));
        }

        private static async Task AddAndGetAsync(Repository<LegacyOrder> repo, string customer)
        {
            var id = (string)await repo.Add(new LegacyOrder { CustomerName = customer });

            var fetched = await repo.GetByID(id, id);
            Assert.That(fetched, Is.Not.Null);
            Assert.That(fetched.CustomerName, Is.EqualTo(customer));
        }

        [Test]
        public async Task OneArg_uses_CollectionId_and_PartitionKey_from_Settings()
        {
            await CosmosEmulator.RequireAsync();

            await AddAndGetAsync(
                new RestoredOneArgRepository(CosmosEmulator.CreateOptions("Orders", "/id")), "one-arg");
        }

        [Test]
        public async Task TwoArg_overrides_the_partition_key_path()
        {
            await CosmosEmulator.RequireAsync();

            // Settings carries a wrong path; the second argument wins.
            await AddAndGetAsync(
                new RestoredTwoArgRepository(CosmosEmulator.CreateOptions("Orders", "/wrong"), "/id"), "two-arg");
        }

        [Test]
        public async Task ThreeArg_overrides_collection_and_partition_key()
        {
            await CosmosEmulator.RequireAsync();

            await AddAndGetAsync(
                new RestoredThreeArgRepository(CosmosEmulator.CreateOptions("Ignored", "/ignored"), "Orders", "/id"),
                "three-arg");
        }

        [Test]
        public async Task TimeOut_setting_is_accepted_by_the_restored_constructors()
        {
            await CosmosEmulator.RequireAsync();

            var options = CosmosEmulator.CreateOptions("Orders", "/id");
            options.Value.TimeOut = "30000";

            await AddAndGetAsync(new RestoredOneArgRepository(options), "timeout");
        }
    }

#pragma warning restore CS0618
}
