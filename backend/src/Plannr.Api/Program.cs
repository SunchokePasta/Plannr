using Microsoft.EntityFrameworkCore;
using Plannr.Api.Middleware;
using Plannr.Data;
using Plannr.Data.DependencyInjection;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Serilog;

// First, before anything can fail: every reference this process mints
// says it came from Plannr.Api and is in its one log file.
ErrorReference.Configure(ErrorReference.ApiProgram, ErrorReference.MainLog);

var builder = WebApplication.CreateBuilder(args);

// Anchored to the API's content root rather than the process's working
// directory, so whatever starts it (dotnet run, Docker, ECS) the log file
// ends up in the same place.
builder.Host.UseSerilog((_, configuration) => configuration
    .UsePlannrDefaults(Path.Combine(builder.Environment.ContentRootPath, "logs")));

// Enums as names, the same as the worker's Refit client writes them (PlannrJson).
builder.Services.AddControllers()
    .AddJsonOptions(json => PlannrJson.Configure(json.JsonSerializerOptions));

// MySQL (M3). A missing Database:ConnectionString stops the server here.
builder.Services.AddPlannrData(builder.Configuration);

// TODO(S4.3): JWT sign-in, and a fallback policy so every endpoint needs a
// login unless marked otherwise (sign-up, login, /health, and the hand-off
// endpoints, which check the shared secret instead).

// TODO(S6.1): the OpenAPI document the phone app's client is generated from.

// TODO(H6.3): turn the hand-offs on, once M3's repositories (S3) and M4's
// SignalR notifier are registered above it (the wiring needs both):
//   builder.Services.AddPlannrApiHandOffs(builder.Configuration);

// What the AWS load balancer polls. Unhealthy (503) when MySQL can't be
// reached, or is missing a migration (dotnet ef database update hasn't run),
// so a server whose database is behind never gets users.
builder.Services.AddHealthChecks().AddDbContextCheck<PlannrDbContext>(
    customTestQuery: async (db, cancellationToken) => !(await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any());

var app = builder.Build();

// First in the pipeline on purpose: anything registered after this is
// wrapped by it, so a throw anywhere downstream becomes a logged
// ApiErrorResponse instead of an unhandled 500 with an empty body.
app.UseMiddleware<ExceptionHandlingMiddleware>();

// One line per request: method, path, status, elapsed ms. Replaces the
// four ASP.NET lines PlannrLogging suppresses.
app.UseSerilogRequestLogging();

app.MapHealthChecks("/health");
app.MapControllers();

app.Run();

// Lets the tests' WebApplicationFactory<Program> start this exact pipeline.
public partial class Program;
