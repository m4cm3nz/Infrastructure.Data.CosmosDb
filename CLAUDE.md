# CLAUDE.md

Guide for coding agents working in this repository only.

## What this is

`Infrastructure.Data.CosmosDb` is a NuGet package (`net10.0`): a generic repository base class for Azure Cosmos DB,
built on `Microsoft.Azure.Cosmos` v3. `Repository<TEntity>` implements `IRepository<TEntity, string>` from
`Infrastructure.Data.Abstractions` 10.x, and the obsolete `IRepository<TEntity>` until 11.0.0.

## Layout

- `Infrastructure.Data.CosmosDb/`: the library (`Repository.cs`, `Settings.cs`, `CosmosServiceExtensions.cs`, `CosmosStjSerializer.cs`).
- `Infrastructure.Data.CosmosDb.Tests/`: unit tests (NUnit). No database needed.
- `Infrastructure.Data.CosmosDb.IntegrationTests/`: integration tests (NUnit). They need the Cosmos DB Emulator and skip when it is not available.
- `README.md` is also the NuGet package README: every link and image must be absolute.

## Build and test

```bash
dotnet build                                                  # must have 0 warnings
dotnet test Infrastructure.Data.CosmosDb.Tests                # unit tests
dotnet test Infrastructure.Data.CosmosDb.IntegrationTests     # needs the Cosmos DB Emulator (docker-compose.yml)
```

CI runs build, `eng/check-api-compat.sh` (public API against the published 8.0.0 package, permanent) and the unit tests only. `dotnet pack` runs package validation against the last published version.

## Public API and breaking changes

The major version follows the .NET version (8.x → net8.0, 10.x → net10.0). Minor and patch versions follow
Semantic Versioning: they never break the public API. Breaking changes only ship in a major version, are listed
under "Breaking changes" in the [CHANGELOG](https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb/blob/master/CHANGELOG.md), and come with migration notes. Members are marked
`[Obsolete]` for at least one minor version before they are removed.

Protected virtual members are part of the public API. Behavior changes in them count as breaking.

## Conventions

- Everything in English: code, comments, commits, branches, PRs, issues.
- Conventional Commits (`feat:`, `fix:`, `chore:`, `docs:`, `test:`, `ci:`). Put the issue number in the PR title.
- Do not commit to `master`. Open a branch and a PR. Merge with a merge commit, never squash.
- Update `CHANGELOG.md` under `## [Unreleased]` in the same PR (Keep a Changelog headings).
- Write code comments only when the why is not obvious.
- A `vX.Y.Z` tag publishes to NuGet (Trusted Publishing). The tag must equal `<Version>` in the library csproj. Do not tag or publish unless the maintainer asks.

## Workflows

After any change to `uses:` in `.github/workflows`, regenerate `actions.lock` with `gh actions-lock` and run
`gh actions-lock --verify`. Workflows use `permissions: contents: read` at the top and `persist-credentials: false`.
