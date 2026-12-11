# Contributing

Thank you for your interest in contributing to **Infrastructure.Data.CosmosDb**.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Any editor — Visual Studio, Rider, or VS Code with the C# extension
- [Azure Cosmos DB Emulator](https://learn.microsoft.com/azure/cosmos-db/emulator) (only required to run the integration tests)

## Setting up

```bash
git clone https://github.com/m4cm3nz/Infrastructure.Data.CosmosDb.git
cd Infrastructure.Data.CosmosDb
dotnet build
dotnet test
```

The unit tests run without any external dependency. The integration tests target the
Cosmos DB Emulator and skip automatically when it is not running, so a plain
`dotnet test` always passes locally.

## How to contribute

### Reporting a bug

Open an issue using the **Bug report** template. Include a minimal reproduction snippet.

### Proposing a feature

Open an issue using the **Feature request** template **before writing any code**, so the
design can be discussed first.

### Submitting a pull request

1. Fork the repository and create a branch from `master`.
2. Make your changes following the conventions below.
3. Run `dotnet build` and `dotnet test` — both must pass with zero warnings.
4. Open a PR against `master` using the provided template. Put the issue number in the title, for example `feat: add explicit partition key to GetById (#12)`.

---

## Conventions

### Testing

- Every public behavior must have at least one test.
- Unit tests (`Infrastructure.Data.CosmosDb.Tests`) must not depend on a live database —
  mock or override the protected members exposed by the repository base class.
- Integration tests (`Infrastructure.Data.CosmosDb.IntegrationTests`) run against the
  Cosmos DB Emulator and must skip cleanly when it is unavailable.
- Use xUnit. Follow the naming pattern in existing test files.

### Commit messages

Use the conventional commits format:

```
feat: add explicit partition key to GetById
fix: reuse pre-existing container regardless of partition key path
docs: update README with partition key examples
chore: bump version to 10.2.1
perf: cache partition key resolution via reflection
```

### Breaking changes

- Breaking changes to the public API or behavior ship only in a major version, with the `breaking-change` label.
- Mark a member `[Obsolete]` for at least one minor version before you remove it.
- List the change under "Breaking changes" in `CHANGELOG.md` and add migration notes.
- Package validation (`EnablePackageValidation`) makes `dotnet pack` fail on an accidental break.

### Changelog

Add every user-visible change under `## [Unreleased]` in `CHANGELOG.md`, in the same pull request.

### Workflows

After any change to `uses:` in `.github/workflows`, regenerate `actions.lock` with `gh actions-lock` and run `gh actions-lock --verify`.

### Comments

Write no comments unless the *why* is non-obvious — a hidden constraint, an SDK edge case,
or a workaround for a specific bug. Do not describe what the code does.

---

## Branch and release model

- `master` is the stable branch. Do not commit to it directly: all changes go through PRs that target `master`.
- Merge with a merge commit (no squash).
- Versions follow [Semantic Versioning](https://semver.org). Breaking changes increment the major version.
- Pushing a `vX.Y.Z` tag publishes the package to NuGet through Trusted Publishing. The tag must equal the `<Version>` in the csproj. Only the maintainer tags releases.
