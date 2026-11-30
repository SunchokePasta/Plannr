using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Plannr.Api.Accounts;
using Plannr.Api.HandOffs;
using Plannr.Api.Hubs;
using Plannr.Api.Services;
using Plannr.Api.Middleware;
using Plannr.Api.Models;
using Plannr.Api.OpenApi;
using Plannr.Data;
using Plannr.Data.DependencyInjection;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Scalar.AspNetCore;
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

// Every answer is JSON. Enums as names, the same as the worker's Refit client
// writes them (PlannrJson).
// A request that fails its checks ([Required], [EmailAddress] ...) answers in
// the ApiErrorResponse shape too, with the first of our own messages; a
// malformed body's parser message is never shown.
builder.Services.AddControllers(mvc => mvc.Filters.Add(new ProducesAttribute("application/json")))
    .AddJsonOptions(json => PlannrJson.Configure(json.JsonSerializerOptions))
    .ConfigureApiBehaviorOptions(api => api.InvalidModelStateResponseFactory = context =>
        ApiErrors.Result(StatusCodes.Status400BadRequest,
            // A body the JSON reader couldn't read at all (its errors are filed under "$..."), such
            // as a number sent as text: say so, rather than whichever field it stopped at.
            context.ModelState.Keys.Any(key => key.StartsWith('$'))
                ? WrongShape
                : context.ModelState.Values
                    .SelectMany(entry => entry.Errors)
                    .Where(error => error.Exception is null && error.ErrorMessage.Length > 0)
                    .Select(error => error.ErrorMessage)
                    .FirstOrDefault() ?? WrongShape));

// MySQL (M3). A missing Database:ConnectionString stops the server here.
builder.Services.AddPlannrData(builder.Configuration);

// Plans (R4) and the group changes members hear about (R5): scoped, like the repositories they use.
builder.Services.AddScoped<PlanService>();
builder.Services.AddScoped<GroupService>();

// Accounts: sign-up, login and the two tokens. Every endpoint needs a login
// unless it's marked [AllowAnonymous]; a missing Jwt:SigningKey stops the
// server here.
builder.Services.AddPlannrAccounts(builder.Configuration);

// The live connection an open app keeps, the notifier the announcer uses (C1), and push notifications through Expo (R6).
builder.Services.AddPlannrLiveUpdates(builder.Configuration);

// The API description (S6): what the phone app's client is generated from,
// saved in docs/api/plannr-api.json. Its generator reads the minimal-API JSON
// settings rather than the controllers', so enums are names there too.
builder.Services.ConfigureHttpJsonOptions(json => PlannrJson.Configure(json.SerializerOptions));
builder.Services.AddOpenApi(openApi =>
{
    openApi.AddDocumentTransformer<LoginTransformer>();
    openApi.AddOperationTransformer<LoginTransformer>();
    openApi.AddDocumentTransformer<LiveMessagesTransformer>();
    openApi.AddSchemaTransformer<RequestRulesTransformer>();
});

// The hand-offs (D37): the announcer, the worker nudger and the capture
// service. Needs the repositories, the accounts and the notifier above it; a
// missing HandOffs:Secret stops the server here.
builder.Services.AddPlannrApiHandOffServices(builder.Configuration);

// The allowances: a bucket per user for sharing (C3) and for invite codes (R3), refilled one at a time.
builder.Services.AddPlannrAllowances(builder.Configuration);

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

// Who's asking (the access token), then whether they may.
app.UseAuthentication();
app.UseAuthorization();

// After the login checks, so each user has their own allowance.
app.UseRateLimiter();

// The load balancer has no login.
app.MapHealthChecks("/health").AllowAnonymous();

// On the laptop only: the description at /openapi/v1.json, and a page at
// /scalar to try the API from a browser.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}
app.MapControllers();
app.MapHub<UpdatesHub>(UpdatesHub.Path);

app.Run();

// Lets the tests' WebApplicationFactory<Program> start this exact pipeline.
public partial class Program
{
    private const string WrongShape = "That request wasn't in the right shape.";
}
