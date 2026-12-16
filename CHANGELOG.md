# Changelog

All notable changes to this project are documented in this file. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed
- Package validation baseline version moved from `10.2.2` to `10.3.0`. `dotnet pack` now fails on an accidental breaking change against 10.3.0. The permanent 8.0.0 API check (`eng/check-api-compat.sh`) is unchanged. Repository tooling only — no change to the published library (#38).

## [10.3.0] - 2026-12-16

### Added
- The typed-key API. `Repository<TEntity>` now also implements `IRepository<TEntity, string>` from `Infrastructure.Data.Abstractions` 10.1.0, with new virtual members `GetByID(string id)`, `FindByID(string id)`, `DeleteBy(string id)` and `Update(TEntity item, string id)`. In 10.x they call the `dynamic` members, so a subclass that overrides a `dynamic` member keeps working. `Add` returns the id as `string` through an explicit implementation of `IAdd<TEntity, string>`: call it through `IRepository<TEntity, string>` (#7).

### Changed
- `Infrastructure.Data.Abstractions` 8.0.0 → 10.1.0. The obsolete `IRepository<TEntity>` stays implemented for compatibility (#7).
- `PackageRequireLicenseAcceptance` is `false`. The MIT license does not need acceptance at install (#27).
- Package validation baseline version moved from `10.2.1` to `10.2.2` (the release that restored the 8.0.0 members). `dotnet pack` now fails on an accidental breaking change against 10.2.2. The permanent 8.0.0 API check (`eng/check-api-compat.sh`) is unchanged. Repository tooling only — no change to the published library.
- The repository constructors no longer create the database and the container. They are created on the first operation, once per `CosmosClient`, database id and container id for the application lifetime. Concurrent first calls create them once, and a failed attempt is not cached: the next call tries again. A connection error now surfaces on the first operation, not in the constructor (so not at DI resolution), and a Scoped or Transient repository no longer makes network calls when it is created. The constructor was sync-over-async and ran on every instance (#10).
- New protected, non-virtual `EnsureInitializedAsync()`. The base `*InternalAsync` methods call it. A subclass that overrides one of them without calling the base method must call it before it uses the container. The virtual `CreateDatabaseIfNotExistsAsync` and `CreateCollectionIfNotExistsAsync` are still called, now lazily: when two repository types share a container, only the overrides of the first one that runs are called (#10).
- Minimum dependency versions raised: `Microsoft.Azure.Cosmos` 3.61.0 → 3.64.0, `Microsoft.Extensions.Options` 10.0.8 → 10.0.16 (still the 10.0.x line). `Newtonsoft.Json` stays an explicit dependency (13.0.4, already the latest 13.x). (#6)
- Test and tooling packages updated (`NUnit.Analyzers` 4.15.0 → 4.16.0, `Microsoft.Extensions.DependencyInjection` 10.0.8 → 10.0.16 in the unit and integration tests); the integration test teardown method is now `static`, as the new analyzer rule NUnit1039 requires. Repository tooling only — no change to the published library.

### Deprecated
- The `dynamic` members `GetByID(dynamic)`, `FindByID(dynamic)`, `DeleteBy(dynamic)`, `Update(TEntity, dynamic)` and `Add(TEntity)` (returns `Task<dynamic>`) are `[Obsolete]`. They are removed in 11.0.0. A subclass that overrides one gets CS0672: override the typed member instead. A call with a non-string key, such as a `Guid`, still compiles and warns with CS0618: pass `key.ToString()`. See the [migration guide](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb#migrating-to-the-typed-key-api) (#7, #8).

### Fixed
- The obsolete 8.0.0 constructors (`Repository(IOptions<Settings>, ...)`) no longer create a `CosmosClient` for each repository instance. They share one client per `Endpoint` and `Key` for the application lifetime. With a Scoped registration, 10.2.2 created a client on every request and never disposed it (#32).
- The obsolete 8.0.0 constructors connect in Gateway mode (HTTPS, port 443), as 8.0.0 did. 10.2.2 used the SDK default, Direct mode (TCP) (#32).
- `Settings.TimeOut` no longer sets the request timeout; the SDK default applies. In 8.0.0 it had no effect on requests: it was set after the client was built (#32).

## [10.2.2] - 2026-12-11

### Added
- Repository `CLAUDE.md`: a guide for coding agents. Repository documentation only — no change to the published library.
- CI workflow (`.github/workflows/ci.yml`) running build and tests on every push and pull request to `master`, plus a CI status badge in the README. Repository tooling only — no change to the published library.
- Community health files: issue templates (bug report, feature request), pull request template, `CONTRIBUTING.md` and `CODE_OF_CONDUCT.md`. Repository documentation only — no change to the published library.
- `LICENSE` file (MIT). The package already declared `PackageLicenseExpression` MIT; GitHub now detects the license too.
- `.github/dependabot.yml`: weekly NuGet and GitHub Actions updates, minor and patch grouped. Major updates of `Microsoft.Extensions.*`, `Microsoft.AspNetCore.*`, `Microsoft.Data.*`, `System.*` and `Infrastructure.Data.*` packages are ignored, because the major version follows .NET.
- `.editorconfig`, shared by the `Infrastructure.Data.*` and `Person.Model.*` repositories. Style rules are suggestions only.
- Package validation (`EnablePackageValidation`) in the library project, with baseline version `10.2.1`. `dotnet pack` now fails on an accidental breaking change against 10.2.1 in a minor or patch release.
- CI step `eng/check-api-compat.sh`: compares the public API with the published 8.0.0 package (Microsoft.DotNet.ApiCompat.Tool 10.0.405, SHA-512 checked). It is permanent and keeps 8.0.0 clients safe while 10.x is supported.
- Direct `Newtonsoft.Json` 13.0.4 dependency, needed by the default serializer of the restored constructors (the v3 SDK does not bring it in).

### Changed
- CI now runs `dotnet test` on the whole solution. The integration tests are ignored there (no emulator); their convention tests run. Repository tooling only — no change to the published library.
- Test projects migrated from xunit 2.5.3 (deprecated) to NUnit 5, with the latest `NUnit`, `NUnit3TestAdapter`, `NUnit.Analyzers`, `Microsoft.NET.Test.Sdk` and `coverlet.collector`; `Xunit.SkippableFact` removed. Every test case is kept (21 unit, 17 integration). Tests run in parallel with a new fixture instance per test (`AssemblyConfig.cs`), and `ConventionTests.cs` fails when either setting is missing. Integration tests share one emulator client, use unique data per test, and call `Assert.Ignore` when the emulator does not answer; with `COSMOS_REQUIRED=true` they fail instead. Test-infrastructure only — no change to the published library.
- README, CHANGELOG and `CONTRIBUTING.md` aligned with the shared documentation standard: README gains badges, Quick start, Compatibility and versioning, Migration, Contributing and License sections with absolute links. CHANGELOG headings follow Keep a Changelog 1.1.0 (section order only; entries unchanged). `CODE_OF_CONDUCT.md`, issue templates and pull request template are the shared copies. Repository documentation only — no change to the published library.
- Integration test fixture (`CosmosEmulatorFixture`) now probes the emulator gateway port and, once it is open, polls `ReadAccountAsync` for up to ~90 s before declaring the emulator unavailable. This lets the suite be run immediately after starting the emulator (no manual warm-up wait), while still skipping fast when no emulator is listening. Test-infrastructure only — no change to the published library.
- `.gitignore` now excludes `.claude/` (Claude Code local state).
- CI and publish workflows aligned with the shared workflow standard: `actions/checkout@v7`, `actions/setup-dotnet@v6`, `dotnet-version: 10.0.x`. CI and publish run only the unit tests (`Infrastructure.Data.CosmosDb.Tests`); the integration tests need the Cosmos DB Emulator. `publish.yml` now fails when the tag is not `v` + the csproj `<Version>`. Repository tooling only — no change to the published library.
- Package metadata: `NeutralLanguage` set to `en` (was `en-US`). The library has no resources, so this has no runtime effect. `PackageId` is now explicit (same value as before), and `Title` is set to the package id (10.2.1 had no title).
- `GeneratePackageOnBuild` removed from the library project: `dotnet build` no longer writes a `.nupkg`. The publish workflow already runs `dotnet pack`.

### Fixed
- Package readme: `PackageReadmeFile` and the packed file now use `README.md`, the real file name. The package entry was `readme.md`, which does not match the file on case-sensitive file systems.
- 8.0.0 clients can update to 10.x again: the public API that 10.0.0 removed is restored, marked `[Obsolete]` (no removal version). `Repository<TEntity>(IOptions<Settings>)`, `Repository<TEntity>(IOptions<Settings>, string partitionKey)` and `Repository<TEntity>(IOptions<Settings>, string collectionId, string partitionKey)` build their own `CosmosClient` from `Settings` and create the database and the container if they do not exist, as the 10.x constructor does. `Settings.TimeOut` (`string`, milliseconds) is back; only these constructors read it, and a valid value becomes `CosmosClientOptions.RequestTimeout`. Use the `CosmosClient` constructors and `AddCosmosClient()` instead.
- The restored constructors keep the 8.0.0 JSON format: they use the SDK default serializer (Newtonsoft.Json, default settings), so property names are written as in C# (PascalCase) and `[JsonProperty]` names are honored. The other constructors and `AddCosmosClient()` are unchanged (camelCase System.Text.Json). Data written by 8.0.0 stays readable and queryable only through the restored constructors (or after a data migration). With the restored constructors, the document id and the partition key path also resolve through `[JsonProperty]` names (an `Id` property without `[JsonProperty("id")]` does not write the `id` field the v3 SDK requires, as in 8.0.0 it needed the same attribute or a property named `id`).
- One case differs from 8.0.0 on purpose: an empty or invalid `Settings.TimeOut` keeps the SDK default request timeout. 8.0.0 used 3 ms in that case.
- Dependency injection does not change for 10.x clients: `Repository<TEntity>` is abstract, so only the constructors of the derived class take part in the resolution. A new test registers a repository as in the README and checks the selection.

### Security
- Workflows run with least privilege: top-level `permissions: contents: read` (publish adds only `id-token: write` at job level), `persist-credentials: false` on every checkout, and no `${{ }}` expressions inside `run:` scripts (the NuGet API key goes through `env:`).
- Actions are pinned by `.github/workflows/actions.lock` (generated by `gh actions-lock`), and the new `verify-lockfile.yml` workflow fails on push and pull request to `master` when the workflows and the lockfile disagree.

## [10.2.1] - 2026-06-16

### Fixed
- `CreateCollectionIfNotExistsAsync` no longer throws `ArgumentException` when the container already exists with a partition key path different from the one in settings (or from the `/_partitionKey` fallback). The method now probes container existence via a metadata query before attempting creation, so any pre-existing container is accepted as-is regardless of its partition key path. Creation (only when the container is genuinely absent) still uses the atomic, race-safe `CreateContainerIfNotExistsAsync`.
- Partition key path resolution no longer throws `ArgumentException` at startup when a path segment cannot be matched to a C# property on the entity type. Unresolvable paths now fall back silently to `PartitionKey.None`, restoring cross-partition behavior for containers whose configured path does not map directly to the C# model (e.g. containers created with a path that predates a model rename). Paths that do resolve — including via `[JsonPropertyName]` fallback introduced in v10.2.0 — continue to enable precise per-partition operations.

## [10.2.0] - 2026-06-15

### Breaking changes
- `GetByID(dynamic id)`, `FindByID(dynamic id)` and `DeleteBy(dynamic id)` now throw `InvalidOperationException` for any container with a configured partition key (any non-empty `Settings.PartitionKey`). Switch to `GetByID(id, partitionKeyValue)`, `FindByID(id, partitionKeyValue)` and `DeleteBy(id, partitionKeyValue)`.
- Subclasses that override `ReadItemInternalAsync(string id)` or `DeleteItemInternalAsync(string id)` for custom behavior (caching, audit) should also override the new `(string id, PartitionKey partitionKey)` overloads to apply that behavior to the new two-argument call paths.

### Added
- `GetByID(string id, string partitionKeyValue)` — point-read with explicit partition key value. Use whenever the container has a configured partition key.
- `FindByID(string id, string partitionKeyValue)` — existence check with explicit partition key value.
- `DeleteBy(string id, string partitionKeyValue)` — delete by id with explicit partition key value.
- `ReadItemInternalAsync(string id, PartitionKey partitionKey)` protected virtual overload — primary override point for partition-key-aware reads (e.g. caching). Called by `GetByID(string, string)`.
- `DeleteItemInternalAsync(string id, PartitionKey partitionKey)` protected virtual overload — primary override point for partition-key-aware deletes. Called by `DeleteBy(string, string)`. Override alongside `DeleteItemInternalAsync(TEntity entity, string id)` to apply custom logic (audit, soft-delete) to all delete paths.

### Changed
- `GetByID(dynamic id)`, `FindByID(dynamic id)` and `DeleteBy(dynamic id)` now throw `InvalidOperationException` when a partition key is configured. Use the new two-argument overloads instead.
- Partition key resolution for non-string properties now routes to the correct `PartitionKey` constructor — `bool` uses `PartitionKey(bool)`, numeric types (`int`, `long`, `float`, `double`, `decimal`) use `PartitionKey(double)`. Previously all types were coerced to string via `Convert.ToString`, causing a type mismatch in Cosmos DB for non-string partition keys.
- `GetByID(string, string)`, `FindByID(string, string)` and `DeleteBy(string, string)` throw `ArgumentNullException` immediately when `partitionKeyValue` is null.

### Fixed
- `CreateItemInternalAsync` now returns the locally-held id string directly instead of re-reading it from the Cosmos response via reflection — eliminates one redundant `PropertyInfo.GetValue` call per `Add` operation.

## [10.1.0] - 2026-06-12

### Breaking changes
- `DeleteBy(TEntity entity)` now dispatches to `DeleteItemInternalAsync(TEntity entity, string id)` instead of `DeleteItemInternalAsync(string id)`. Subclasses that override only the string-id overload for custom deletion logic will not have that override invoked when `DeleteBy(TEntity)` is called. Override the entity overload as well (or in addition) to restore the behavior.

### Added
- Entity-based partition key resolution — `Add`, `Update` and `DeleteBy(TEntity)` now resolve the partition key value from the entity at runtime via reflection on the configured `Settings.PartitionKey` path. Both slash notation (e.g. `/tenantId`, `/address/city`) and dot notation (e.g. `/address.city`) are supported. Property lookup is case-insensitive. This enables per-environment partition key strategies via `appsettings.json` with no code changes (e.g. no partition key in dev, `/tenantId` in production).
- `DeleteItemInternalAsync(TEntity entity, string id)` protected virtual overload — called by `DeleteBy(TEntity)`. Override alongside `DeleteItemInternalAsync(string id)` if you have custom deletion logic (audit, soft-delete, caching) that must apply to both delete paths.
- Protected constructor `Repository(string partitionKeyPath)` for unit testing — validates the partition key path against the entity type without establishing a Cosmos DB connection.
- `BuildPartitionKeyProperties` validates the configured partition key path against `TEntity` at construction time, throwing `ArgumentException` for invalid paths so misconfiguration is caught at startup rather than at runtime.

### Changed
- Partition key resolution for entity operations is now cached at construction time (`PropertyInfo[]`), matching the existing pattern for `IdProperty`. Reflection cost is paid once per instance rather than on every write operation.
- `GetByID` and `DeleteBy(dynamic id)` continue to use the document id as the partition key value — the only viable fallback when the entity is not available.
- `ReplaceItemAsync` now uses `ConfigureAwait(false)` consistently with all other async Cosmos DB calls.

### Fixed
- Partition key value for `Add`, `Update` and `DeleteBy(TEntity)` was always the document id, causing `400 Bad Request` or silent cross-partition operations when `Settings.PartitionKey` pointed to a field other than `id`.
- `ToString()` on the resolved partition key value now uses `CultureInfo.InvariantCulture`, preventing culture-sensitive serialization differences for non-string partition key types (e.g. `int`, `DateTime`).
- Null partition key value at runtime now throws `InvalidOperationException` with a descriptive message instead of silently sending `PartitionKey.None` to Cosmos DB.

## [10.0.0] - 2026-06-11

### Added
- `CosmosStjSerializer` — `CosmosLinqSerializer` baseado em `System.Text.Json` com camelCase; suporta `[JsonPropertyName]` em entidades e traduz queries LINQ corretamente
- `CosmosServiceExtensions.AddCosmosClient()` — registra `CosmosClient` singleton com `CosmosStjSerializer` (recomendado para projetos novos)
- `CosmosServiceExtensions.AddCosmosClientWithNewtonsoft()` — registra `CosmosClient` singleton com o serializador Newtonsoft.Json built-in do SDK (para projetos existentes)
- Projeto `Infrastructure.Data.CosmosDb.IntegrationTests` com 9 testes de integração contra o Azure Cosmos DB Emulator (auto-skip quando emulador não está disponível)
- `docker-compose.yml` com imagem Linux do emulador para ambiente Docker
- `CosmosClient` injection via constructor — recommended for production (shared connection pool)
- `GetAll()` full implementation returning all documents in the container
- `DeleteBy(TEntity entity)` full implementation resolving the document id via reflection
- Project `Infrastructure.Data.CosmosDb.Tests` with 8 unit tests covering all CRUD operations
- XML documentation on all public and protected members
- `[JsonPropertyName("id")]` support — entities whose id property uses a custom C# name with a JSON attribute are now resolved correctly
- `AzureCosmosDisableNewtonsoftJsonCheck` property — removes unnecessary Newtonsoft.Json dependency

### Changed
- **Breaking:** Construtores que criavam `CosmosClient` internamente foram removidos — `CosmosClient` singleton deve ser injetado via DI; use `AddCosmosClient()` ou `AddCosmosClientWithNewtonsoft()`
- **Breaking:** Migrated from deprecated `Microsoft.Azure.DocumentDB.Core` to `Microsoft.Azure.Cosmos` v3.61.0
- **Breaking:** Target framework updated from `net8.0` to `net10.0`
- `Settings.TimeOut` removed — no longer used; connection timeout is managed by the Cosmos SDK
- Constructor initialization changed from `.Wait()` to `.ConfigureAwait(false).GetAwaiter().GetResult()` with `ConfigureAwait(false)` propagated through all inner awaits — eliminates deadlock risk in synchronization-context environments
- `IdProperty` cached as `static readonly` — reflection lookup performed once per generic type instead of on every `Add` and `DeleteBy(entity)` call
- `GetItemLinqQueryable` called without deprecated `allowSynchronousQueryExecution: true` parameter
- `CreateItemInternalAsync` now throws `InvalidOperationException` when the entity does not expose a resolvable id property, instead of silently returning the full entity object
- `DeleteBy(TEntity entity)` now throws `InvalidOperationException` when the resolved id value is null, instead of passing null to the Cosmos SDK

### Fixed
- `CreateItemInternalAsync` gera GUID se o id da entidade for nulo e passa o partition key explicitamente — corrige `BadRequest 400` e `ArgumentException` ao criar itens
- `DeleteBy(dynamic id)` and `Update` were missing `PartitionKey` in `RequestOptions` — operations on partitioned containers would fail at runtime
- Read, update and delete operations now use `PartitionKey.None` when no partition key is configured (non-partitioned containers), instead of `new PartitionKey(id)` which caused 404 errors
- Package metadata corrected: `Version`, `AssemblyVersion`, `FileVersion`, `Description`, `PackageReleaseNotes`, `RepositoryType`, `NeutralLanguage`, `PackageTags`

## [8.0.0] - 2024-01-01

### Changed
- Target framework updated to `net8.0`
- Dependencies updated to .NET 8 compatible versions

## [6.0.0] - 2022-01-01

### Changed
- Target framework updated to `net6.0`

## [5.0.0] - 2021-01-01

### Changed
- Target framework updated to `net5.0`
