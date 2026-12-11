using System.Runtime.InteropServices;

// Stub until S2-6: waits for API readiness, logs readiness changes, and keeps retrying until stopped.
var apiBaseUrl = new Uri(Environment.GetEnvironmentVariable("API_BASE_URL") ?? "http://localhost:8080");
var pollInterval = TimeSpan.FromSeconds(2);

using var shutdown = new CancellationTokenSource();
void Stop(PosixSignalContext context)
{
    context.Cancel = true;
    shutdown.Cancel();
}
using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);

using var http = new HttpClient { BaseAddress = apiBaseUrl, Timeout = TimeSpan.FromSeconds(5) };
Console.WriteLine($"Simulator stub (scenario replay arrives in S2-6); polling {new Uri(apiBaseUrl, "health/ready")}.");

bool? wasReady = null;
while (!shutdown.IsCancellationRequested)
{
    string state;
    try
    {
        using var response = await http.GetAsync(new Uri("health/ready", UriKind.Relative), shutdown.Token);
        state = response.IsSuccessStatusCode ? "ready" : $"not ready (HTTP {(int)response.StatusCode})";
    }
    catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !shutdown.IsCancellationRequested)
    {
        state = $"unavailable ({ex.GetType().Name}); retrying";
    }
    catch (OperationCanceledException)
    {
        break;
    }

    var isReady = state == "ready";
    if (isReady != wasReady)
    {
        Console.WriteLine($"API {state}.");
        wasReady = isReady;
    }

    try
    {
        await Task.Delay(pollInterval, shutdown.Token);
    }
    catch (OperationCanceledException)
    {
        break;
    }
}

Console.WriteLine("Simulator stub stopped.");
