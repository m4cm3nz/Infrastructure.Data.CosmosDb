using Infrastructure.Data.Abstractions;
using Microsoft.Azure.Cosmos;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Infrastructure.Data.CosmosDb.Tests
{
    // Records which public overload and which internal method ran. It overrides the obsolete dynamic
    // members on purpose, so CS0618 and CS0672 are expected here.
#pragma warning disable CS0618, CS0672
    class RecordingRepository : Repository<FakeEntity>
    {
        public readonly Dictionary<string, FakeEntity> Store = new();
        public readonly List<string> Calls = new();

        public RecordingRepository() : base() { }

        public override Task<FakeEntity> GetByID(dynamic id) { Calls.Add("GetByID(dynamic)"); return base.GetByID((object)id); }
        public override Task<FakeEntity> GetByID(string id) { Calls.Add("GetByID(string)"); return base.GetByID(id); }
        public override Task<bool> FindByID(dynamic identity) { Calls.Add("FindByID(dynamic)"); return base.FindByID((object)identity); }
        public override Task<bool> FindByID(string id) { Calls.Add("FindByID(string)"); return base.FindByID(id); }
        public override Task DeleteBy(dynamic id) { Calls.Add("DeleteBy(dynamic)"); return base.DeleteBy((object)id); }
        public override Task DeleteBy(string id) { Calls.Add("DeleteBy(string)"); return base.DeleteBy(id); }
        public override Task Update(FakeEntity item, dynamic id) { Calls.Add("Update(dynamic)"); return base.Update(item, (object)id); }
        public override Task Update(FakeEntity item, string id) { Calls.Add("Update(string)"); return base.Update(item, id); }

        protected override Task<FakeEntity> ReadItemInternalAsync(string id, PartitionKey partitionKey)
        {
            Calls.Add("ReadItemInternalAsync:" + id);
            Store.TryGetValue(id, out var v);
            return Task.FromResult(v!);
        }

        protected override Task<dynamic> CreateItemInternalAsync(FakeEntity item)
        {
            Calls.Add("CreateItemInternalAsync");
            if (string.IsNullOrEmpty(item.Id)) item.Id = Guid.NewGuid().ToString();
            Store[item.Id] = item;
            return Task.FromResult<dynamic>(item.Id);
        }

        protected override Task ReplaceItemInternalAsync(FakeEntity item, string id)
        {
            Calls.Add("ReplaceItemInternalAsync:" + id);
            Store[id] = item;
            return Task.CompletedTask;
        }

        protected override Task DeleteItemInternalAsync(string id, PartitionKey partitionKey)
        {
            Calls.Add("DeleteItemInternalAsync:" + id);
            Store.Remove(id);
            return Task.CompletedTask;
        }
    }
#pragma warning restore CS0618, CS0672

    // A configured partition key path makes the id-only members throw, through the real base-class resolution.
    class PkConfiguredRepository : Repository<FakeEntityWithNestedPk>
    {
        public PkConfiguredRepository() : base("/Header.VersionCode") { }

        protected override Task<FakeEntityWithNestedPk> ReadItemInternalAsync(string id, PartitionKey partitionKey)
            => Task.FromResult<FakeEntityWithNestedPk>(null!);

        protected override Task DeleteItemInternalAsync(string id, PartitionKey partitionKey) => Task.CompletedTask;
    }

    // No pragma in this class: if a call here bound to an obsolete member, the build would report CS0618.
    public class TypedKeyApiTests
    {
        [Test]
        public void Repository_ImplementsBothInterfaces()
        {
            var repo = new RecordingRepository();
            Assert.That(repo, Is.InstanceOf<IRepository<FakeEntity, string>>());
#pragma warning disable CS0618 // The old interface stays for compatibility.
            Assert.That(repo, Is.InstanceOf<IRepository<FakeEntity>>());
#pragma warning restore CS0618
        }

        [Test]
        public async Task StringArgument_BindsToTheTypedOverloads()
        {
            var repo = new RecordingRepository();
            var entity = new FakeEntity { Id = "abc", Name = "n" };
            repo.Store["abc"] = entity;

            Assert.That(await repo.GetByID("abc"), Is.SameAs(entity));
            Assert.That(await repo.FindByID("abc"), Is.True);
            await repo.Update(entity, "abc");
            await repo.DeleteBy("abc");

            Assert.That(repo.Calls, Does.Contain("GetByID(string)"));
            Assert.That(repo.Calls, Does.Contain("FindByID(string)"));
            Assert.That(repo.Calls, Does.Contain("Update(string)"));
            Assert.That(repo.Calls, Does.Contain("DeleteBy(string)"));
        }

        [Test]
        public async Task StringArgument_StillRunsTheOverridesOfTheDynamicMembers()
        {
            // In 10.x the typed members call the dynamic members, so a subclass written for 10.2 keeps working.
            var repo = new RecordingRepository();
            var entity = new FakeEntity { Id = "abc", Name = "n" };
            repo.Store["abc"] = entity;

            await repo.GetByID("abc");
            await repo.FindByID("abc");
            await repo.Update(entity, "abc");
            await repo.DeleteBy("abc");

            Assert.That(repo.Calls, Is.EqualTo(new[]
            {
                "GetByID(string)", "GetByID(dynamic)", "ReadItemInternalAsync:abc",
                "FindByID(string)", "FindByID(dynamic)", "GetByID(dynamic)", "ReadItemInternalAsync:abc",
                "Update(string)", "Update(dynamic)", "ReplaceItemInternalAsync:abc",
                "DeleteBy(string)", "DeleteBy(dynamic)", "DeleteItemInternalAsync:abc",
            }));
        }

        [Test]
        public async Task AddThroughTheTypedInterface_ReturnsTheIdAsString()
        {
            var repo = new RecordingRepository();
            IRepository<FakeEntity, string> typed = repo;

            string id = await typed.Add(new FakeEntity { Name = "n" });

            Assert.That(id, Is.Not.Empty);
            Assert.That(repo.Store.ContainsKey(id), Is.True);
            Assert.That(repo.Calls, Does.Contain("CreateItemInternalAsync"));
        }

        [Test]
        public async Task TypedMembers_ReachTheInternalMethods()
        {
            var repo = new RecordingRepository();
            var entity = new FakeEntity { Id = "abc", Name = "n" };
            repo.Store["abc"] = entity;

            await repo.GetByID("abc");
            await repo.Update(entity, "abc");
            await repo.DeleteBy("abc");

            Assert.That(repo.Calls, Does.Contain("ReadItemInternalAsync:abc"));
            Assert.That(repo.Calls, Does.Contain("ReplaceItemInternalAsync:abc"));
            Assert.That(repo.Calls, Does.Contain("DeleteItemInternalAsync:abc"));
        }

        [Test]
        public async Task TypedMembers_WithAPartitionKeyConfigured_ThrowLikeTheDynamicOnes()
        {
            var repo = new PkConfiguredRepository();

            var get = await Assert.ThrowsAsync<InvalidOperationException>(() => repo.GetByID("abc"));
            Assert.That(get!.Message, Does.Contain("requires the key value to be provided explicitly"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.FindByID("abc"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.DeleteBy("abc"));
        }
    }

    // The dynamic members behave as before. Obsolete on purpose, so CS0618 is expected here.
#pragma warning disable CS0618
    public class DynamicApiParityTests
    {
        [Test]
        public async Task GuidArgument_StillBindsToTheDynamicOverload()
        {
            var repo = new RecordingRepository();
            var id = Guid.NewGuid();
            repo.Store[id.ToString()] = new FakeEntity { Id = id.ToString() };

            Assert.That(await repo.GetByID(id), Is.Not.Null);
            Assert.That(await repo.FindByID(id), Is.True);
            await repo.DeleteBy(id);

            Assert.That(repo.Calls, Does.Contain("GetByID(dynamic)"));
            Assert.That(repo.Calls, Does.Contain("DeleteBy(dynamic)"));
            Assert.That(repo.Calls, Has.None.Contain("(string)"));
        }

        [Test]
        public async Task FindByIdDynamic_StillCallsTheDynamicGetByIdOverride()
        {
            var repo = new RecordingRepository();
            repo.Store["abc"] = new FakeEntity { Id = "abc" };

            await repo.FindByID((object)"abc");

            Assert.That(repo.Calls, Does.Contain("GetByID(dynamic)"));
            Assert.That(repo.Calls, Has.None.Contain("GetByID(string)"));
        }

        [Test]
        public async Task TypedAndDynamic_GiveTheSameResults()
        {
            var typedRepo = new RecordingRepository();
            var dynamicRepo = new RecordingRepository();
            var entity = new FakeEntity { Id = "abc", Name = "n" };
            typedRepo.Store["abc"] = entity;
            dynamicRepo.Store["abc"] = entity;

            Assert.That(await typedRepo.GetByID("abc"), Is.SameAs(await dynamicRepo.GetByID((object)"abc")));
            Assert.That(await typedRepo.GetByID("missing"), Is.Null);
            Assert.That(await dynamicRepo.GetByID((object)"missing"), Is.Null);
            Assert.That(await typedRepo.FindByID("missing"), Is.False);
            Assert.That(await dynamicRepo.FindByID((object)"missing"), Is.False);

            await typedRepo.DeleteBy("abc");
            await dynamicRepo.DeleteBy((object)"abc");
            Assert.That(typedRepo.Store, Is.Empty);
            Assert.That(dynamicRepo.Store, Is.Empty);

            var typedId = await ((IRepository<FakeEntity, string>)typedRepo).Add(new FakeEntity { Id = "x" });
            var dynamicId = await dynamicRepo.Add(new FakeEntity { Id = "x" });
            Assert.That(typedId, Is.EqualTo("x"));
            Assert.That((string)dynamicId, Is.EqualTo(typedId));
        }

        [Test]
        public async Task TypedAndDynamic_ThrowTheSameExceptionForANullId()
        {
            var repo = new RecordingRepository();

            Assert.That(await ErrorType(() => repo.GetByID((string)null!)), Is.Not.Null.And.EqualTo(await ErrorType(() => repo.GetByID((object)null!))));
            Assert.That(await ErrorType(() => repo.FindByID((string)null!)), Is.Not.Null.And.EqualTo(await ErrorType(() => repo.FindByID((object)null!))));
            Assert.That(await ErrorType(() => repo.DeleteBy((string)null!)), Is.Not.Null.And.EqualTo(await ErrorType(() => repo.DeleteBy((object)null!))));
            Assert.That(await ErrorType(() => repo.Update(new FakeEntity(), (string)null!)), Is.Not.Null.And.EqualTo(await ErrorType(() => repo.Update(new FakeEntity(), (object)null!))));
        }

        private static async Task<Type?> ErrorType(Func<Task> call)
        {
            try { await call(); return null; }
            catch (Exception e) { return e.GetType(); }
        }

        [Test]
        public async Task TypedAndDynamic_ThrowTheSameExceptionWithAPartitionKey()
        {
            var repo = new PkConfiguredRepository();

            var typed = await Assert.ThrowsAsync<InvalidOperationException>(() => repo.GetByID("abc"));
            var dyn = await Assert.ThrowsAsync<InvalidOperationException>(() => repo.GetByID((object)"abc"));
            Assert.That(typed!.Message, Is.EqualTo(dyn!.Message));

            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.FindByID((object)"abc"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.DeleteBy((object)"abc"));
        }
    }
#pragma warning restore CS0618
}
