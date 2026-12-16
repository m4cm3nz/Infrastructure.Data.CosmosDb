# Infrastructure.Data.CosmosDb

[![CI](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/actions/workflows/ci.yml/badge.svg)](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/Infrastructure.Data.CosmosDb)](https://www.nuget.org/packages/Infrastructure.Data.CosmosDb)
[![NuGet downloads](https://img.shields.io/nuget/dt/Infrastructure.Data.CosmosDb)](https://www.nuget.org/packages/Infrastructure.Data.CosmosDb)
[![License](https://img.shields.io/github/license/m4cm3nz/Infrastructure.Data.CosmosDb)](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/blob/master/LICENSE)

A generic repository base class for Azure Cosmos DB, built on the [Microsoft.Azure.Cosmos](https://www.nuget.org/packages/Microsoft.Azure.Cosmos) SDK v3.
It implements `IRepository<TEntity>` from [Infrastructure.Data.Abstractions](https://www.nuget.org/packages/Infrastructure.Data.Abstractions) for .NET applications that use the repository pattern.
Targets `net10.0`.

## Installation

```bash
dotnet add package Infrastructure.Data.CosmosDb
```

## Quick start

`appsettings.json`:

```json
{
  "CosmosDb": {
    "Endpoint": "https://<your-account>.documents.azure.com:443/",
    "Key": "<your-primary-key>",
    "DatabaseId": "Shop",
    "CollectionId": "Orders",
    "PartitionKey": "/customerId"
  }
}
```

`Program.cs` (ASP.NET Core minimal API):

```csharp
using Infrastructure.Data.Abstractions;
using Infrastructure.Data.CosmosDb;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<Settings>(builder.Configuration.GetSection("CosmosDb"));
builder.Services.AddCosmosClient();              // CosmosClient singleton, System.Text.Json, camelCase
builder.Services.AddScoped<OrderRepository>();

var app = builder.Build();

app.MapPost("/orders", async (Order order, OrderRepository orders) =>
{
    // Typed Add through IRepository<Order, string>. A GUID is generated when Id is empty.
    string id = await ((IRepository<Order, string>)orders).Add(order);
    return Results.Created($"/orders/{order.CustomerId}/{id}", order);
});

app.MapGet("/orders/{customerId}/{id}", async (string customerId, string id, OrderRepository orders) =>
    await orders.GetByID(id, customerId) is Order order ? Results.Ok(order) : Results.NotFound());

app.Run();

public class Order
{
    public string Id { get; set; }
    public string CustomerId { get; set; }
    public decimal Total { get; set; }
}

public class OrderRepository : Repository<Order>
{
    public OrderRepository(CosmosClient client, IOptions<Settings> options)
        : base(client, options) { }
}
```

The repository creates the database and the container on first use if they do not exist.

## Configuration

Add the connection settings to your `appsettings.json`:

```json
{
  "CosmosDb": {
    "Endpoint": "https://<your-account>.documents.azure.com:443/",
    "Key": "<your-primary-key>",
    "DatabaseId": "MyDatabase",
    "CollectionId": "MyCollection",
    "PartitionKey": "/id"
  }
}
```

Register the settings in your application startup:

```csharp
services.Configure<Settings>(configuration.GetSection("CosmosDb"));
```

## Usage

### 1. Create your entity

The entity must expose a string property that maps to the Cosmos DB document `id`. The repository resolves it in this order:

1. A property named `Id`
2. A property named `id`
3. Any property decorated with `[JsonPropertyName("id")]`

The `CosmosClient` serializer must map the chosen property to the JSON field `id`. Using a camelCase naming policy covers options 1 and 2 automatically; `[JsonPropertyName("id")]` covers option 3 regardless of naming policy.

```csharp
// Option 1 — property named Id (most common)
public class Order
{
    public string Id { get; set; }
    public string CustomerId { get; set; }
    public decimal Total { get; set; }
}

// Option 2 — property named id
public class Order
{
    public string id { get; set; }
}

// Option 3 — custom property name with JSON attribute
// With AddCosmosClient() (STJ):
public class Order
{
    [JsonPropertyName("id")]
    public string DocumentId { get; set; }
}

// With AddCosmosClientWithNewtonsoft():
public class Order
{
    [Newtonsoft.Json.JsonProperty("id")]
    public string DocumentId { get; set; }
}
```

### 2. Create your repository

Inherit from `Repository<TEntity>` and inject `CosmosClient` and `IOptions<Settings>`:

```csharp
public class OrderRepository : Repository<Order>
{
    public OrderRepository(CosmosClient client, IOptions<Settings> options)
        : base(client, options) { }
}
```

To override the collection or partition key defined in configuration:

```csharp
public class ProductRepository : Repository<Product>
{
    public ProductRepository(CosmosClient client, IOptions<Settings> options)
        : base(client, options, collectionId: "Products", partitionKey: "/category") { }
}
```

For containers without a partition key, pass an empty string:

```csharp
public class LogRepository : Repository<LogEntry>
{
    public LogRepository(CosmosClient client, IOptions<Settings> options)
        : base(client, options, collectionId: "Logs", partitionKey: "") { }
}
```

### 3. Register and use

Register `CosmosClient` as a singleton using one of the provided extension methods:

```csharp
// Program.cs
services.Configure<Settings>(configuration.GetSection("CosmosDb"));

// Option A — System.Text.Json with camelCase (recommended for new projects)
// Supports [JsonPropertyName] attributes
services.AddCosmosClient();

// Option B — Newtonsoft.Json with camelCase (for existing projects or preference)
// Supports [Newtonsoft.Json.JsonProperty] attributes
services.AddCosmosClientWithNewtonsoft();

// Both accept an optional delegate for additional configuration
services.AddCosmosClient(opt => opt.ConnectionMode = ConnectionMode.Gateway);

services.AddScoped<OrderRepository>();
```

**Lifetime.** Register the `CosmosClient` as a singleton (the SDK guidance). Repositories can be Scoped or Transient: they are cheap to create and make no network call in the constructor. The database and the container are created on the first operation, once per `CosmosClient`, database id and container id, so a connection error shows up on that first operation, not at DI resolution. If you override a protected `*InternalAsync` method without calling the base method, call `EnsureInitializedAsync()` before you use the container.

```csharp
// Usage
public class OrderService
{
    private readonly OrderRepository _repository;

    public OrderService(OrderRepository repository) => _repository = repository;

    // When PartitionKey is "/id": the partition key value equals the document id.
    public Task<Order> GetOrder(string id) => _repository.GetByID(id, id);

    // When PartitionKey is "/customerId": supply the partition key value explicitly.
    // public Task<Order> GetOrder(string id, string customerId)
    //     => _repository.GetByID(id, customerId);

    public Task<IEnumerable<Order>> GetByCustomer(string customerId)
        => _repository.GetAll(o => o.CustomerId == customerId);

    public Task<string> CreateOrder(Order order)
        => ((IRepository<Order, string>)_repository).Add(order);

    public Task UpdateOrder(Order order) => _repository.Update(order, order.Id);

    // When PartitionKey is "/id": the partition key value equals the document id.
    public Task DeleteOrder(string id) => _repository.DeleteBy(id, id);
}
```

## Overriding behavior

All data access operations are delegated to `protected virtual` methods, making it easy to customize or test without a real Cosmos DB connection:

| Public method | Protected override |
|---|---|
| `GetByID(string id)` | `ReadItemInternalAsync(string id)` — only for containers without a partition key |
| `GetByID(string id, string pk)` | `ReadItemInternalAsync(string id, PartitionKey pk)` |
| `GetAll()` | `QueryAllItemsInternalAsync` |
| `GetAll(predicate)` | `QueryItemsInternalAsync` |
| `Add` | `CreateItemInternalAsync` |
| `Update` | `ReplaceItemInternalAsync` |
| `DeleteBy(string id)` | `DeleteItemInternalAsync(string id)` — only for containers without a partition key |
| `DeleteBy(string id, string pk)` | `DeleteItemInternalAsync(string id, PartitionKey pk)` |
| `DeleteBy(TEntity entity)` | `DeleteItemInternalAsync(TEntity entity, string id)` |

Database and container creation are overridable too: `CreateDatabaseIfNotExistsAsync` and `CreateCollectionIfNotExistsAsync`.

```csharp
public class CachedOrderRepository : Repository<Order>
{
    private readonly IMemoryCache _cache;

    public CachedOrderRepository(CosmosClient client, IOptions<Settings> options, IMemoryCache cache)
        : base(client, options) => _cache = cache;

    // Called by GetByID(string id, string partitionKeyValue).
    protected override async Task<Order> ReadItemInternalAsync(string id, PartitionKey partitionKey)
    {
        return await _cache.GetOrCreateAsync(id, _ => base.ReadItemInternalAsync(id, partitionKey));
    }
}
```

### Testing without Cosmos DB

Use the parameterless protected constructor and override the internal methods with an in-memory store:

```csharp
class TestOrderRepository : Repository<Order>
{
    private readonly Dictionary<string, Order> _store = new();

    public TestOrderRepository() : base() { }

    protected override Task<Order> ReadItemInternalAsync(string id)
    {
        _store.TryGetValue(id, out var item);
        return Task.FromResult(item);
    }

    // Called by GetByID(string id, string partitionKeyValue).
    protected override Task<Order> ReadItemInternalAsync(string id, PartitionKey partitionKey)
    {
        _store.TryGetValue(id, out var item);
        return Task.FromResult(item);
    }

    protected override Task<dynamic> CreateItemInternalAsync(Order item)
    {
        if (string.IsNullOrEmpty(item.Id)) item.Id = Guid.NewGuid().ToString();
        _store[item.Id] = item;
        return Task.FromResult<dynamic>(item.Id);
    }

    protected override Task DeleteItemInternalAsync(string id)
    {
        _store.Remove(id);
        return Task.CompletedTask;
    }

    // Called by DeleteBy(string id, string partitionKeyValue).
    protected override Task DeleteItemInternalAsync(string id, PartitionKey partitionKey)
    {
        _store.Remove(id);
        return Task.CompletedTask;
    }

    protected override Task DeleteItemInternalAsync(Order entity, string id)
    {
        _store.Remove(id);
        return Task.CompletedTask;
    }
}
```

To test partition key resolution without a connection, use the protected `Repository(string partitionKeyPath)` constructor instead.

## Notes

- The database and container are created automatically on first use if they do not exist.
- Default container throughput is **1000 RU/s**. Override `CreateCollectionIfNotExistsAsync` to customize.
- When no partition key is configured (empty `PartitionKey`), a new container is created with the path `/_partitionKey` and operations use `PartitionKey.None`. An existing container is reused as-is, whatever its partition key path.
- `Add` generates a GUID id if the entity's id property is null or empty.
- The partition key **value** for `Add`, `Update` and `DeleteBy(entity)` is resolved automatically from the entity via reflection on the configured `PartitionKey` path. Both slash notation (e.g. `/tenantId` or `/address/city`) and dot notation (e.g. `/address.city`) are supported. Property lookup is case-insensitive and also matches `[JsonPropertyName]` attributes. If the path cannot be resolved against the entity type (e.g. a pre-existing container whose path predates a model rename), operations fall back to `PartitionKey.None` (cross-partition). A null value at runtime for a resolvable path throws `InvalidOperationException` with a descriptive message.
- For point reads and id-based deletes, the partition key value must be supplied explicitly via `GetByID(id, partitionKeyValue)`, `FindByID(id, partitionKeyValue)` and `DeleteBy(id, partitionKeyValue)`. The single-argument overloads (`GetByID(dynamic id)`, etc.) throw `InvalidOperationException` when the configured partition key path resolves against the entity type — they are only valid for containers without a partition key.
- Partition key properties of type `bool`, `int`, `long`, `float`, `double` or `decimal` are mapped to the correct Cosmos DB native type — `bool` uses `PartitionKey(bool)`, numeric types use `PartitionKey(double)`. String properties always use `PartitionKey(string)`.
- If you override `DeleteItemInternalAsync(string id)` or `DeleteItemInternalAsync(string id, PartitionKey partitionKey)` for custom deletion logic (audit, soft-delete, etc.), also override `DeleteItemInternalAsync(TEntity entity, string id)` — `DeleteBy(TEntity)` dispatches to the entity overload.
- `Add` returns `dynamic` (interface contract) — call `.ToString()` to get the id as a string.
- Entities must expose a string property that resolves to the Cosmos DB document `id` — either named `Id`, `id`, or decorated with `[JsonPropertyName("id")]`. If none is found, `Add` and `DeleteBy(entity)` throw `InvalidOperationException`.

## Compatibility and versioning

| Package version | Target framework | Status |
|---|---|---|
| 10.x | net10.0 | Supported |
| 8.x | net8.0 | Not supported (.NET 8 support ended on 2026-11-10) |
| 6.x | net6.0 | Not supported (.NET 6 support ended on 2024-11-12) |
| 2.x | net5.0 | Not supported (unlisted on nuget.org) |
| 1.x | netcoreapp3.1 | Not supported (unlisted on nuget.org) |

Version 10.3.0 depends on `Microsoft.Azure.Cosmos` 3.64.0 and `Infrastructure.Data.Abstractions` 10.1.0.

The major version follows the .NET version (8.x → net8.0, 10.x → net10.0). Minor and patch versions follow
Semantic Versioning: they never break the public API. Breaking changes only ship in a major version, are listed
under "Breaking changes" in the [CHANGELOG](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/blob/master/CHANGELOG.md), and come with migration notes. Members are marked
`[Obsolete]` for at least one minor version before they are removed.

## Migration

- **From 8.x to 10.x:** see [10.0.0 in the CHANGELOG](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/blob/master/CHANGELOG.md#1000---2026-06-11). The constructors that created a `CosmosClient` internally were removed: register a `CosmosClient` singleton with `AddCosmosClient()` or `AddCosmosClientWithNewtonsoft()` and inject it. The package moved from `Microsoft.Azure.DocumentDB.Core` to `Microsoft.Azure.Cosmos` v3, the target framework is `net10.0`, and `Settings.TimeOut` was removed (both are back as `[Obsolete]` since 10.2.2, see below).
- **From 10.0.0 to 10.2.x:** see the "Breaking changes" of [10.2.0](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/blob/master/CHANGELOG.md#1020---2026-06-15) and [10.1.0](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/blob/master/CHANGELOG.md#1010---2026-06-12). With a configured partition key, use `GetByID(id, partitionKeyValue)`, `FindByID(id, partitionKeyValue)` and `DeleteBy(id, partitionKeyValue)`. `DeleteBy(TEntity)` calls `DeleteItemInternalAsync(TEntity entity, string id)`.

- **From 8.x clients that cannot change yet (10.2.2 and later):** the three constructors `Repository(IOptions<Settings>)`, `Repository(IOptions<Settings>, string partitionKey)` and `Repository(IOptions<Settings>, string collectionId, string partitionKey)`, and `Settings.TimeOut`, are back as `[Obsolete]`. They share one `CosmosClient` per `Endpoint` and `Key` for the application lifetime (since 10.3.0), connect in Gateway mode as 8.0.0 did, and create the database and the container on first use if they do not exist. `Settings.TimeOut` has no effect on requests, as in 8.0.0 (the SDK default timeout applies). Move to `Repository(CosmosClient, IOptions<Settings>)` or `Repository(CosmosClient, IOptions<Settings>, string collectionId, string partitionKey)` with a shared client from `AddCosmosClient()`, and set the timeout with `AddCosmosClient(options => options.RequestTimeout = ...)`. **JSON format:** the restored constructors keep the 8.0.0 format (Newtonsoft.Json, property names as written in C#, `[JsonProperty]` honored). The 10.x constructors and `AddCosmosClient()` use camelCase System.Text.Json and ignore Newtonsoft attributes. Data written by 8.0.0 needs the restored constructors (or a data migration) to stay readable and queryable after you move to a 10.x constructor. A CI check keeps the public API compatible with 8.0.0.

## Migrating to the typed-key API

10.3.0 adds the typed-key API (`IRepository<TEntity, string>`) and marks the `dynamic` API `[Obsolete]`.

| Version | `dynamic` members |
|---|---|
| 10.3.0 and later 10.x | Still work. Code that uses them gets warning CS0618 (calls) or CS0672 (overrides). |
| 11.0.0 | Removed. Code that uses them does not compile. |

| `dynamic` member (obsolete) | Typed replacement |
|---|---|
| `Task<TEntity> GetByID(dynamic id)` | `Task<TEntity> GetByID(string id)` |
| `Task<bool> FindByID(dynamic identity)` | `Task<bool> FindByID(string id)` |
| `Task DeleteBy(dynamic id)` | `Task DeleteBy(string id)` |
| `Task Update(TEntity item, dynamic id)` | `Task Update(TEntity item, string id)` |
| `Task<dynamic> Add(TEntity item)` | `Task<string> Add(TEntity entity)` through `IRepository<TEntity, string>` (on the class itself in 11.0.0) |

A call with a `string` argument binds to the typed member with no code change. The cases below need a change.

**Keys that are not strings** (`Guid`, `int`): pass `.ToString()`.

```csharp
await repository.GetByID(orderId);            // Guid: binds to GetByID(dynamic), warning CS0618
await repository.GetByID(orderId.ToString()); // typed member
```

**Subclasses that override a `dynamic` member** (warning CS0672): override the typed member instead.

```csharp
// Before
public override Task<Order> GetByID(dynamic id) { /* ... */ }
// After
public override Task<Order> GetByID(string id) { /* ... */ }
```

In 10.x the typed members call the `dynamic` members, so an existing override keeps running until you move it. After
the move, a call with a non-string key still goes to the `dynamic` member and skips your typed override: change those
calls to `.ToString()` at the same time.

**Code and DI registrations that use `IRepository<TEntity>`** (obsolete in `Infrastructure.Data.Abstractions` 10.x):
use `IRepository<TEntity, string>`.

```csharp
// Before
builder.Services.AddScoped<IRepository<Order>, OrderRepository>();
// After
builder.Services.AddScoped<IRepository<Order, string>, OrderRepository>();
```

The members with an explicit partition key value, such as `GetByID(id, partitionKeyValue)`, are on the repository
class only. Inject the class when you need them.

**Typed result of `Add` in 10.3.0**: call it through `IRepository<TEntity, string>`.

```csharp
IRepository<Order, string> typed = repository;
string id = await typed.Add(order);
```

## Building and testing

```bash
dotnet build
dotnet test Infrastructure.Data.CosmosDb.Tests               # unit tests, no emulator needed
dotnet test Infrastructure.Data.CosmosDb.IntegrationTests    # integration tests, need the Cosmos DB Emulator
```

The unit tests always run. CI runs the whole solution; the integration tests are ignored there, because CI has no emulator.

The integration tests connect to a Cosmos DB Emulator at `https://localhost:8081` and are skipped automatically if it is not available — they never block the build. The first test probes the gateway and, once the port is open, waits up to ~90 s for the emulator to finish starting, so you can launch the emulator and run the tests right away without guessing a warm-up delay. The tests use NUnit and call `Assert.Ignore` when the emulator does not answer; run with a verbose logger (`-v normal`) to see the reason. Set `COSMOS_REQUIRED=true` to make them fail instead of skip.

### Option 1 — Windows native emulator

```powershell
winget install Microsoft.Azure.CosmosEmulator
# start via Start Menu or (headless):
& "C:\Program Files\Azure Cosmos DB Emulator\CosmosDB.Emulator.exe" /NoExplorer
```

The Windows installer imports the emulator's TLS certificate into the local trust store, so the tests connect over HTTPS with no extra setup.

### Option 2 — Docker

The repository's [`docker-compose.yml`](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/blob/master/docker-compose.yml) starts the Linux emulator (`mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator`) on ports 8081 and 10250–10255:

```bash
docker compose up -d
```

> **Note:** the Linux emulator's self-signed certificate is **not** trusted by the host automatically. The test fixture does not bypass certificate validation, so until you import the emulator certificate into your machine's trust store, `ReadAccountAsync` fails and the integration tests are **skipped** (not run).

## Contributing

Contributions are welcome. See [CONTRIBUTING.md](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/blob/master/CONTRIBUTING.md).

## License

MIT. See [LICENSE](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/blob/master/LICENSE).
