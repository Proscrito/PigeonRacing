using System.Net;
using System.Net.Sockets;
using Npgsql;
using Xunit;

namespace PigeonRacing.IntegrationTests;

public class SchemaBootstrapTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DatabaseBecomesReachableAfterStartup_BootstrapRecoversWithoutApiRestart(bool stalledConnection)
    {
        var configured = Environment.GetEnvironmentVariable("ConnectionStrings__PigeonRacing");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(configured), "No PostgreSQL integration test connection configured.");
        var ct = TestContext.Current.CancellationToken;
        var schema = $"test_{Guid.NewGuid():N}";
        await using var admin = NpgsqlDataSource.Create(configured);
        await using var create = admin.CreateCommand($"CREATE SCHEMA {schema}");
        await create.ExecuteNonQueryAsync(ct);

        try
        {
            var target = new NpgsqlConnectionStringBuilder(configured);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            listener = new TcpListener(IPAddress.Loopback, port);
            var settings = new NpgsqlConnectionStringBuilder(configured)
            {
                Host = "127.0.0.1", Port = port, SearchPath = schema, Timeout = stalledConnection ? 30 : 1,
                SslMode = SslMode.Disable, Pooling = false
            };
            await using var application = HealthTests.CreateApplication(settings.ConnectionString);
            if (stalledConnection)
            {
                // Queue TCP connections without answering the PostgreSQL handshake.
                listener.Start();
            }

            try
            {
                using var startupClient = await Task.Run(() => application.CreateClient(), ct)
                    .WaitAsync(TimeSpan.FromSeconds(15), ct);
                using var live = await startupClient.GetAsync("/health/live", ct);
                Assert.Equal(HttpStatusCode.OK, live.StatusCode);
                using var before = await startupClient.GetAsync("/health/ready", ct);
                Assert.Equal(HttpStatusCode.ServiceUnavailable, before.StatusCode);
            }
            finally
            {
                listener.Stop();
            }

            using var relayCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
            listener.Start();
            var relay = RelayAsync(listener, Assert.IsType<string>(target.Host), target.Port, relayCancellation.Token);
            try
            {
                using var client = application.CreateClient();
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(30));
                while (true)
                {
                    using var response = await client.GetAsync("/health/ready", deadline.Token);
                    if (response.StatusCode == HttpStatusCode.OK)
                    {
                        break;
                    }

                    Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
                    await Task.Delay(TimeSpan.FromMilliseconds(100), deadline.Token);
                }

                await using var count = admin.CreateCommand($"""
                    SELECT count(*) FROM information_schema.tables
                    WHERE table_schema = '{schema}' AND table_name IN ('races', 'timer_events', 'ring_replacements')
                    """);
                Assert.Equal(3L, await count.ExecuteScalarAsync(ct));
            }
            finally
            {
                await relayCancellation.CancelAsync();
                listener.Stop();
                await relay;
            }
        }
        finally
        {
            await using var drop = admin.CreateCommand($"DROP SCHEMA {schema} CASCADE");
            await drop.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static async Task RelayAsync(TcpListener listener, string host, int port, CancellationToken ct)
    {
        var connections = new List<Task>();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var incoming = await listener.AcceptTcpClientAsync(ct);
                connections.Add(ForwardAsync(incoming, host, port, ct));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            await Task.WhenAll(connections);
        }
    }

    private static async Task ForwardAsync(TcpClient incoming, string host, int port, CancellationToken ct)
    {
        using (incoming)
        using (var outgoing = new TcpClient())
        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            await outgoing.ConnectAsync(host, port, ct);
            var upload = incoming.GetStream().CopyToAsync(outgoing.GetStream(), stop.Token);
            var download = outgoing.GetStream().CopyToAsync(incoming.GetStream(), stop.Token);
            try
            {
                await Task.WhenAny(upload, download);
                await stop.CancelAsync();
                await Task.WhenAll(upload, download);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
            }
        }
    }
}
