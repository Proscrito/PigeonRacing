using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

const int maxAttempts = 5;
var eventInterval = TimeSpan.FromMilliseconds(250);
var replayInterval = TimeSpan.FromSeconds(30);
var configuredUrl = Environment.GetEnvironmentVariable("API_BASE_URL") ?? "http://localhost:18765";
if (!Uri.TryCreate(configuredUrl, UriKind.Absolute, out var apiUrl)
    || apiUrl.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(apiUrl.UserInfo))
{
    Console.Error.WriteLine("API_BASE_URL must be an absolute HTTP(S) URL without credentials.");
    return 1;
}

using var shutdown = new CancellationTokenSource();
var cancellationToken = shutdown.Token;
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    shutdown.Cancel();
};
using var sigterm = OperatingSystem.IsWindows() ? null : PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
{
    context.Cancel = true;
    shutdown.Cancel();
});
using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
{
    BaseAddress = apiUrl,
    Timeout = TimeSpan.FromSeconds(5),
};

try
{
    using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DemoScenario")
        ?? throw new InvalidOperationException("The embedded demo scenario is missing.");
    using var reader = new StreamReader(stream);
    var events = new List<byte[]>();
    while (await reader.ReadLineAsync(cancellationToken) is { } line)
    {
        events.Add(Encoding.UTF8.GetBytes(line));
    }

    Console.WriteLine($"Waiting for API readiness at {new Uri(apiUrl, "/health/ready")}.");
    while (!await SendAsync(HttpMethod.Get, "/health/ready", "API readiness"))
    {
        await Task.Delay(replayInterval, cancellationToken);
    }
    Console.WriteLine("API ready. Replaying race PR-DEMO-RACE-01.");

    var nextEvent = 0;
    while (true)
    {
        if (!await SendAsync(HttpMethod.Post, "/events", $"Demo event {nextEvent + 1}/{events.Count}", events[nextEvent]))
        {
            // Resume at the unacknowledged event; a timeout may have happened after acceptance.
            await Task.Delay(replayInterval, cancellationToken);
            continue;
        }

        if (++nextEvent == events.Count)
        {
            Console.WriteLine("Demo race PR-DEMO-RACE-01 replay complete.");
            await Task.Delay(replayInterval, cancellationToken);
            nextEvent = 0;
        }
        else
        {
            await Task.Delay(eventInterval, cancellationToken);
        }
    }
}
catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
{
    return 0;
}
catch (HttpRequestException ex) when (ex.StatusCode is not null)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

async Task<bool> SendAsync(HttpMethod method, string path, string description, byte[]? body = null)
{
    var delayMs = 250;
    for (var attempt = 1; ; attempt++)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string failure;
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            var statusCode = (int)response.StatusCode;
            failure = $"HTTP {statusCode}";
            if (response.StatusCode is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
                && statusCode is not (>= 500 and <= 599))
            {
                throw new HttpRequestException($"{description} failed permanently: {failure}.", null, response.StatusCode);
            }
        }
        catch (HttpRequestException ex) when (ex.StatusCode is null)
        {
            failure = ex.Message;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            failure = "HTTP request timed out";
        }

        if (attempt == maxAttempts)
        {
            Console.Error.WriteLine($"{description} failed after {maxAttempts} attempts ({failure}); pausing for {replayInterval.TotalSeconds} s.");
            return false;
        }

        Console.Error.WriteLine($"{description} attempt {attempt} failed ({failure}); retrying in {delayMs} ms.");
        await Task.Delay(delayMs, cancellationToken);
        delayMs = Math.Min(2 * delayMs, 1000);
    }
}
