using System;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Infrastructure.Data.CosmosDb.IntegrationTests;

/// <summary>
/// Shared access to the Cosmos DB Emulator. The first test that calls <see cref="RequireAsync"/> probes the
/// emulator once (and waits until it is ready); every test then skips fast when it is missing, or fails when
/// COSMOS_REQUIRED=true, so CI never skips silently.
/// </summary>
public static class CosmosEmulator
{
    public const string Key = "C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==";
    public const string DatabaseId = "IntegrationTests";

    // The endpoint can be overridden to prove the skip path (for example, a closed port).
    public static string Endpoint =>
        Environment.GetEnvironmentVariable("COSMOS_ENDPOINT") ?? "https://localhost:8081";

    private static bool Required =>
        string.Equals(Environment.GetEnvironmentVariable("COSMOS_REQUIRED"), "true", StringComparison.OrdinalIgnoreCase);

    // The process accepts TCP connections well before the gateway answers ReadAccountAsync.
    private static readonly TimeSpan ReadinessTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan ReadinessPollInterval = TimeSpan.FromSeconds(3);

    private static readonly Lazy<Task<State>> state = new(ProbeAsync);

    private sealed record State(CosmosClient? Client, string? Error);

    /// <summary>The client shared by all tests. Only valid after <see cref="RequireAsync"/> returned.</summary>
    public static CosmosClient Client => state.Value.Result.Client!;

    public static async Task RequireAsync()
    {
        var result = await state.Value;
        if (result.Client is not null)
            return;

        var reason = $"Cosmos DB Emulator does not answer on {Endpoint}. " +
                     "Start it with './dev cosmos' or 'docker compose up -d'. " + result.Error;

        if (Required)
            Assert.Fail("COSMOS_REQUIRED=true, but " + reason);

        Assert.Ignore(reason);
    }

    /// <summary>Deletes the test database. Called once after all tests (see <see cref="TeardownFixture"/>).</summary>
    internal static async Task CleanUpAsync()
    {
        if (!state.IsValueCreated)
            return;

        var result = await state.Value;
        if (result.Client is null)
            return;

        try { await result.Client.GetDatabase(DatabaseId).DeleteAsync(); } catch { }
        result.Client.Dispose();
    }

    public static IOptions<Settings> CreateOptions(string collectionId, string partitionKey = "/id") =>
        Options.Create(new Settings
        {
            Endpoint = Endpoint,
            Key = Key,
            DatabaseId = DatabaseId,
            CollectionId = collectionId,
            PartitionKey = partitionKey
        });

    private static async Task<State> ProbeAsync()
    {
        // Fast check: when nothing listens on the gateway port, the emulator was not started.
        if (!await IsGatewayListeningAsync())
            return new State(null, "Nothing listens on the gateway port.");

        CosmosClient client;
        try
        {
            client = new CosmosClient(Endpoint, Key, new CosmosClientOptions
            {
                ConnectionMode = ConnectionMode.Gateway,
                Serializer = new CosmosStjSerializer()
            });
        }
        catch (Exception ex)
        {
            return new State(null, Describe(ex));
        }

        // The port is open, but the emulator may still be starting: poll until it answers.
        var deadline = DateTime.UtcNow + ReadinessTimeout;
        while (true)
        {
            try
            {
                await client.ReadAccountAsync();
                try { await client.GetDatabase(DatabaseId).DeleteAsync(); } catch { }
                await EnsureContainersAsync(client);
                return new State(client, null);
            }
            catch (Exception ex)
            {
                if (DateTime.UtcNow >= deadline)
                {
                    client.Dispose();
                    return new State(null, Describe(ex));
                }
                await Task.Delay(ReadinessPollInterval);
            }
        }
    }

    // Create the containers once (3 in total; the dev emulator has 3 partitions, see ./dev cosmos), before the tests run in parallel, so no two tests race to create the same one.
    private static async Task EnsureContainersAsync(CosmosClient client)
    {
        // The containers are created on first use, so run one read on each.
        await new OrderRepository(client, CreateOptions("Orders", "/id")).GetAll();
        await new PackageRepository(client, CreateOptions("Packages", "")).GetAll();
        await new TenantRepository(client, CreateOptions("Tenants", "/tenantId")).GetAll();
    }

    private static async Task<bool> IsGatewayListeningAsync()
    {
        var uri = new Uri(Endpoint);

        System.Net.IPAddress[] addresses;
        try
        {
            // "localhost" resolves to ::1 (IPv6) and 127.0.0.1 (IPv4); the emulator listens on IPv4 only.
            addresses = await System.Net.Dns.GetHostAddressesAsync(uri.Host);
        }
        catch
        {
            return false;
        }

        foreach (var address in addresses)
        {
            try
            {
                using var tcp = new TcpClient(address.AddressFamily);
                var connect = tcp.ConnectAsync(address, uri.Port);
                if (await Task.WhenAny(connect, Task.Delay(TimeSpan.FromSeconds(2))) != connect)
                    continue;

                await connect;
                if (tcp.Connected)
                    return true;
            }
            catch
            {
                // This address refused the connection: try the next one.
            }
        }

        return false;
    }

    private static string Describe(Exception ex)
    {
        var text = $"{ex.GetType().Name}: {ex.Message}";
        for (var inner = ex.InnerException; inner is not null; inner = inner.InnerException)
            text += $" -> {inner.GetType().Name}: {inner.Message}";
        return text;
    }
}

/// <summary>Runs once after all tests of the assembly and deletes the test database.</summary>
[SetUpFixture]
public class TeardownFixture
{
    [OneTimeTearDown]
    public static Task TearDown() => CosmosEmulator.CleanUpAsync();
}
