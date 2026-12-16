#pragma warning disable CS0618 // These tests exercise the obsolete dynamic API on purpose (it stays until 11.0.0).
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Infrastructure.Data.CosmosDb.IntegrationTests
{
    // --- Entities ---

    public class OrderEntity
    {
        public string? Id { get; set; }
        public string? CustomerName { get; set; }
        public decimal Total { get; set; }
    }

    public class PackageEntity
    {
        [JsonPropertyName("id")]
        public string? DocumentId { get; set; }
        public string? Content { get; set; }
    }

    /// <summary>Partition key is /tenantId (non-id field) to validate entity-based PK resolution.</summary>
    public class TenantEntity
    {
        public string? Id { get; set; }
        public string? TenantId { get; set; }
        public string? Name { get; set; }
    }

    public class TenantEntityWithNullPk
    {
        public string? Id { get; set; }
        public string? TenantId { get; set; }  // will be left null to trigger the throw
        public string? Name { get; set; }
    }

    // --- Repositories ---

    public class OrderRepository : Repository<OrderEntity>
    {
        public OrderRepository(CosmosClient client, IOptions<Settings> options)
            : base(client, options) { }
    }

    public class PackageRepository : Repository<PackageEntity>
    {
        public PackageRepository(CosmosClient client, IOptions<Settings> options)
            : base(client, options, "Packages", "") { }
    }

    public class TenantRepository : Repository<TenantEntity>
    {
        public TenantRepository(CosmosClient client, IOptions<Settings> options)
            : base(client, options) { }
    }

    public class TenantNullPkRepository : Repository<TenantEntityWithNullPk>
    {
        public TenantNullPkRepository(CosmosClient client, IOptions<Settings> options)
            : base(client, options) { }
    }

    // --- Tests ---

    public class RepositoryIntegrationTests
    {
        private OrderRepository CreateOrderRepo() =>
            new(CosmosEmulator.Client, CosmosEmulator.CreateOptions("Orders", "/id"));

        private PackageRepository CreatePackageRepo() =>
            new(CosmosEmulator.Client, CosmosEmulator.CreateOptions("Packages", ""));

        private TenantRepository CreateTenantRepo() =>
            new(CosmosEmulator.Client, CosmosEmulator.CreateOptions("Tenants", "/tenantId"));

        private TenantNullPkRepository CreateTenantNullPkRepo() =>
            new(CosmosEmulator.Client, CosmosEmulator.CreateOptions("Tenants", "/tenantId"));

        [Test]
        public async Task Add_And_GetById_Should_Work()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateOrderRepo();
            var entity = new OrderEntity { CustomerName = "Cliente Teste", Total = 99.99m };

            var id = (string)await repo.Add(entity);
            Assert.That(id, Is.Not.Null);

            // OrderRepository uses PK=/id, so the partition key value equals the document id.
            var fetched = await repo.GetByID(id, id);
            Assert.That(fetched, Is.Not.Null);
            Assert.That(fetched.CustomerName, Is.EqualTo("Cliente Teste"));
        }

        [Test]
        public async Task Update_Should_Replace_Entity()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateOrderRepo();
            var entity = new OrderEntity { CustomerName = "Original", Total = 10m };
            var id = (string)await repo.Add(entity);

            entity.CustomerName = "Atualizado";
            await repo.Update(entity, id);

            var fetched = await repo.GetByID(id, id);
            Assert.That(fetched.CustomerName, Is.EqualTo("Atualizado"));
        }

        [Test]
        public async Task DeleteBy_Id_Should_Remove()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateOrderRepo();
            var entity = new OrderEntity { CustomerName = "Para Deletar", Total = 1m };
            var id = (string)await repo.Add(entity);

            await repo.DeleteBy(id, id);

            var fetched = await repo.GetByID(id, id);
            Assert.That(fetched, Is.Null);
        }

        [Test]
        public async Task DeleteBy_Entity_Should_Remove()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateOrderRepo();
            var entity = new OrderEntity { CustomerName = "Para Deletar", Total = 1m };
            await repo.Add(entity);

            await repo.DeleteBy(entity);

            var fetched = await repo.GetByID(entity.Id, entity.Id);
            Assert.That(fetched, Is.Null);
        }

        [Test]
        public async Task FindByID_Should_Return_True_When_Exists()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateOrderRepo();
            var entity = new OrderEntity { CustomerName = "Existe", Total = 5m };
            var id = (string)await repo.Add(entity);

            Assert.That(await repo.FindByID(id, id), Is.True);
            Assert.That(await repo.FindByID("nao-existe", "nao-existe"), Is.False);
        }

        [Test]
        public async Task GetAll_Should_Return_All_Items()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateOrderRepo();
            await repo.Add(new OrderEntity { CustomerName = "A", Total = 1m });
            await repo.Add(new OrderEntity { CustomerName = "B", Total = 2m });

            var results = await repo.GetAll();
            Assert.That(results.Count() >= 2, Is.True);
        }

        [Test]
        public async Task GetAll_With_Predicate_Should_Filter()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateOrderRepo();
            var name = $"Filtrar-{Guid.NewGuid():N}";
            await repo.Add(new OrderEntity { CustomerName = name, Total = 50m });
            await repo.Add(new OrderEntity { CustomerName = "Ignorar", Total = 50m });

            var results = await repo.GetAll(x => x.CustomerName == name);
            Assert.That(results, Has.Exactly(1).Items);
        }

        [Test]
        public async Task Entity_With_JsonPropertyName_Should_Work()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreatePackageRepo();
            var entity = new PackageEntity { Content = "conteudo teste" };

            var id = await repo.Add(entity);
            Assert.That(id, Is.Not.Null);

            var fetched = await repo.GetByID(id);
            Assert.That(fetched, Is.Not.Null);
            Assert.That(fetched.Content, Is.EqualTo("conteudo teste"));
        }

        [Test]
        public async Task Entity_With_JsonPropertyName_DeleteBy_Entity_Should_Work()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreatePackageRepo();
            var entity = new PackageEntity { Content = "para deletar" };
            await repo.Add(entity);

            await repo.DeleteBy(entity);

            var fetched = await repo.GetByID(entity.DocumentId);
            Assert.That(fetched, Is.Null);
        }

        // --- Non-id partition key tests ---

        [Test]
        public async Task NonIdPartitionKey_Add_And_GetAll_Should_Work()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateTenantRepo();
            var tenantId = $"tenant-{Guid.NewGuid():N}";
            var entity = new TenantEntity { TenantId = tenantId, Name = "Empresa A" };

            var id = await repo.Add(entity);
            Assert.That(id, Is.Not.Null);

            var results = await repo.GetAll(x => x.TenantId == tenantId);
            Assert.That(results, Has.Exactly(1).Items);
            Assert.That(results.First().Name, Is.EqualTo("Empresa A"));
        }

        [Test]
        public async Task NonIdPartitionKey_GetById_Should_Work()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateTenantRepo();
            var entity = new TenantEntity { TenantId = $"tenant-getbyid-{Guid.NewGuid():N}", Name = "Point Read Test" };
            var id = (string)await repo.Add(entity);

            var fetched = await repo.GetByID(id, entity.TenantId);
            Assert.That(fetched, Is.Not.Null);
            Assert.That(fetched.Name, Is.EqualTo("Point Read Test"));
        }

        [Test]
        public async Task NonIdPartitionKey_FindById_Should_Work()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateTenantRepo();
            var entity = new TenantEntity { TenantId = $"tenant-findbyid-{Guid.NewGuid():N}", Name = "Exists Test" };
            var id = (string)await repo.Add(entity);

            Assert.That(await repo.FindByID(id, entity.TenantId), Is.True);
            Assert.That(await repo.FindByID("nao-existe", entity.TenantId), Is.False);
        }

        [Test]
        public async Task NonIdPartitionKey_DeleteBy_Id_Should_Remove()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateTenantRepo();
            var entity = new TenantEntity { TenantId = $"tenant-deleteid-{Guid.NewGuid():N}", Name = "Para Deletar" };
            var id = (string)await repo.Add(entity);

            await repo.DeleteBy(id, entity.TenantId);

            var fetched = await repo.GetByID(id, entity.TenantId);
            Assert.That(fetched, Is.Null);
        }

        [Test]
        public async Task NonIdPartitionKey_Update_Should_Replace()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateTenantRepo();
            var entity = new TenantEntity { TenantId = $"tenant-b-{Guid.NewGuid():N}", Name = "Original" };
            var id = await repo.Add(entity);

            entity.Name = "Atualizado";
            await repo.Update(entity, id);

            var idStr = (string)id;
            var results = await repo.GetAll(x => x.Id == idStr);
            Assert.That(results.First().Name, Is.EqualTo("Atualizado"));
        }

        [Test]
        public async Task NonIdPartitionKey_DeleteBy_Entity_Should_Remove()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateTenantRepo();
            var entity = new TenantEntity { TenantId = $"tenant-c-{Guid.NewGuid():N}", Name = "Para Deletar" };
            await repo.Add(entity);

            await repo.DeleteBy(entity);

            var results = await repo.GetAll(x => x.Id == entity.Id);
            Assert.That(results, Is.Empty);
        }

        [Test]
        public async Task NonIdPartitionKey_NullValue_Should_ThrowInvalidOperationException()
        {
            await CosmosEmulator.RequireAsync();

            var repo = CreateTenantNullPkRepo();
            var entity = new TenantEntityWithNullPk { TenantId = null, Name = "sem pk" };

            await Assert.ThatAsync(() => repo.Add(entity), Throws.TypeOf<InvalidOperationException>());
        }

        [Test]
        public async Task InvalidPartitionKeyPath_DoesNotThrow_FallsBackToPartitionKeyNone()
        {
            await CosmosEmulator.RequireAsync();

            // An unresolvable path is not a hard error — it falls back to PartitionKey.None.
            var repo = new OrderRepository(CosmosEmulator.Client, CosmosEmulator.CreateOptions("Orders", "/NonExistentProperty"));
            Assert.That(repo, Is.Not.Null);
        }
    }
}
