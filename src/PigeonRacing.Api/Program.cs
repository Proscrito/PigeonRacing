using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using PigeonRacing.Api.Endpoints;
using PigeonRacing.Api.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<EventDatabase>();
builder.Services.AddSingleton<EventStore>();
builder.Services.AddHostedService<InitializeEventSchema>();
builder.Services.AddHealthChecks()
    .AddCheck<EventSchemaHealthCheck>("event-store", tags: ["ready"], timeout: TimeSpan.FromSeconds(5));

var app = builder.Build();
app.MapGet("/", () => Results.Text(
    "Pigeon Racing results API\n" +
    "GET  /health/live\n" +
    "GET  /health/ready\n" +
    "POST /events\n" +
    "GET  /races/{race_id}/results\n"));
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapPost("/events", PostEventsEndpoint.HandleAsync)
    .WithName("PostEvents")
    .ProducesProblem(StatusCodes.Status400BadRequest)
    .ProducesProblem(StatusCodes.Status409Conflict);
app.MapGet("/races/{raceId}/results", GetRaceResultsEndpoint.HandleAsync)
    .WithName("GetRaceResults")
    .ProducesProblem(StatusCodes.Status404NotFound);
app.Run();

public partial class Program;
