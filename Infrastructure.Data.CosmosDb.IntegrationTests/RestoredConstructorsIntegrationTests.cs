using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Infrastructure.Data.CosmosDb.IntegrationTests
{
#pragma warning disable CS0618 // the restored 8.0.0 members are [Obsolete]; these tests use them on purpose.

    // One repository per restored 8.0.0 constructor. Each one builds its own CosmosClient from Settings.
    // They reuse the containers that CosmosEmulator creates up front: the dev emulator allows only 3.
    public class RestoredOneArgRepository : Repository<OrderEntity>
    {
        public RestoredOneArgRepository(IOptions<Settings> options) : base(options) { }
    }

    public class RestoredTwoArgRepository : Repository<OrderEntity>
    {
        public RestoredTwoArgRepository(IOptions<Settings> options, string partitionKey)
            : base(options, partitionKey) { }
    }

    public class RestoredThreeArgRepository : Repository<OrderEntity>
    {
        public RestoredThreeArgRepository(IOptions<Settings> options, string collectionId, string partitionKey)
            : base(options, collectionId, partitionKey) { }
    }

    public class RestoredConstructorsIntegrationTests
    {
        private static async Task AddAndGetAsync(Repository<OrderEntity> repo, string customer)
        {
            var id = (string)await repo.Add(new OrderEntity { CustomerName = customer, Total = 5m });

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
