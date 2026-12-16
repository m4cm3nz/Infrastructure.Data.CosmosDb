using Infrastructure.Data.Abstractions;
using NUnit.Framework;
using System.Threading.Tasks;

namespace Infrastructure.Data.CosmosDb.IntegrationTests
{
    // The typed-key members against the emulator, on a container without a partition key.
    // No pragma: a call that bound to an obsolete member would report CS0618 at build time.
    public class TypedKeyApiIntegrationTests
    {
        private static PackageRepository CreateRepo() =>
            new(CosmosEmulator.Client, CosmosEmulator.CreateOptions("Packages", ""));

        [Test]
        public async Task TypedMembers_RoundTripAnEntity()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateRepo();
            IRepository<PackageEntity, string> typed = repo;

            string id = await typed.Add(new PackageEntity { Content = "typed" });
            Assert.That(id, Is.Not.Empty);

            var fetched = await repo.GetByID(id);
            Assert.That(fetched, Is.Not.Null);
            Assert.That(fetched.Content, Is.EqualTo("typed"));
            Assert.That(await repo.FindByID(id), Is.True);

            fetched.Content = "updated";
            await repo.Update(fetched, id);
            Assert.That((await repo.GetByID(id)).Content, Is.EqualTo("updated"));

            await repo.DeleteBy(id);
            Assert.That(await repo.GetByID(id), Is.Null);
            Assert.That(await repo.FindByID(id), Is.False);
        }
    }
}
