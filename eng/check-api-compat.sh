#!/usr/bin/env bash
# Fails when the public API of the library breaks compatibility with the published 8.0.0 package.
#
# PERMANENT CHECK. It is not temporary: it keeps 8.0.0 clients safe for as long as 10.x is supported. 10.x restored
# the 8.0.0 members that 10.0.0 removed (see the 10.2.2 entry in CHANGELOG.md), and this script stops them from
# disappearing again. Remove or change it only in a major version that is allowed to break 8.0.0 clients.
# (<PackageValidationBaselineVersion> in the library csproj is a separate check against the last 10.x release.
# It cannot use 8.0.0, because the target framework changed from net8.0 to net10.0.)
#
# Usage (from the repo root): eng/check-api-compat.sh
set -euo pipefail

BASELINE_VERSION="8.0.0"
# SHA-512 of the published 8.0.0 package (nuget.org). A published version never changes.
BASELINE_SHA512="9651c477485f915d95830e7ee893b443cf800ec7ee966f3f0bdcb114049bd47329f703cdc0e49e504e7076814c0a1fbad4cd04ecdcaed00bd7508e734491a893"
BASELINE_URL="https://api.nuget.org/v3-flatcontainer/infrastructure.data.cosmosdb/${BASELINE_VERSION}/infrastructure.data.cosmosdb.${BASELINE_VERSION}.nupkg"
DLL="Infrastructure.Data.CosmosDb.dll"

cd "$(dirname "$0")/.."
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

echo "Downloading baseline package ${BASELINE_VERSION}"
curl -fsSL "$BASELINE_URL" -o "$work/baseline.nupkg"
echo "${BASELINE_SHA512}  $work/baseline.nupkg" | sha512sum --check --status \
  || { echo "ERROR: SHA-512 of the ${BASELINE_VERSION} package does not match." >&2; exit 1; }
unzip -q "$work/baseline.nupkg" "lib/net8.0/${DLL}" -d "$work/old"

echo "Building the current library"
dotnet tool restore
dotnet build Infrastructure.Data.CosmosDb/Infrastructure.Data.CosmosDb.csproj \
  -c Release -o "$work/new" -p:CopyLocalLockFileAssemblies=true --nologo -v quiet

# Reference assemblies that the two libraries need but the build output does not contain: the DocumentDB SDK v2
# (used by 8.0.0 only) and Newtonsoft.Json (a dependency of Microsoft.Azure.Cosmos).
mkdir "$work/refs"
cat > "$work/refs/refs.csproj" <<'XML'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Azure.DocumentDB.Core" Version="2.21.0" />
    <PackageReference Include="Newtonsoft.Json" Version="13.0.3" />
  </ItemGroup>
</Project>
XML
dotnet publish "$work/refs/refs.csproj" -o "$work/refs/out" --nologo -v quiet

# References: build dependencies plus the .NET shared framework. Without them ApiCompat checks less.
fx="$(ls -d "$(dirname "$(dotnet --list-runtimes | grep -m1 'Microsoft.NETCore.App 10\.' | sed 's/.*\[\(.*\)\]/\1/')")"/Microsoft.NETCore.App/10.* | head -1)"
echo "Comparing with ${BASELINE_VERSION} (framework: ${fx})"
output="$(dotnet tool run apicompat -- \
  -l "$work/old/lib/net8.0/${DLL}" -r "$work/new/${DLL}" \
  --left-assembly-references "$work/refs/out,$work/new,$fx" --right-assembly-references "$work/refs/out,$work/new,$fx" 2>&1)" \
  || { echo "$output"; echo "ERROR: public API is not compatible with ${BASELINE_VERSION}." >&2; exit 1; }
echo "$output"
if grep -q "Could not resolve reference" <<<"$output"; then
  echo "ERROR: ApiCompat could not resolve all references; the check is incomplete." >&2
  exit 1
fi
