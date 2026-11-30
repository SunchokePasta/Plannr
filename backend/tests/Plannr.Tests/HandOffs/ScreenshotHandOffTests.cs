using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Plannr.Api.Controllers;
using Plannr.Api.HandOffs;
using Plannr.Api.Options;
using Plannr.Api.Services;
using Plannr.Data.Entities;
using Plannr.Services.APIs;
using Plannr.Services.DependencyInjection;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Plannr.Services.Exceptions;
using Plannr.Services.HandOffs;
using Plannr.Services.Options;
using Plannr.Services.Services;
using Plannr.Tests.Api;
using Plannr.Tests.Diagnostics;
using Plannr.Tests.Retrieval;
using Plannr.Worker.HandOffs;
using Plannr.Worker.Options;
using JsonOptions = Microsoft.AspNetCore.Mvc.JsonOptions;

namespace Plannr.Tests.HandOffs;

/// <summary>R2: screenshots through both hand-offs, without a database (the repository's own tests use MySQL).</summary>
[Collection(ErrorReferenceCollection.Name)]
public sealed class ScreenshotHandOffTests : IDisposable
{
    /// <summary>A PNG as far as anyone can tell: its signature, then anything.</summary>
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private readonly FakeCaptureRepository _captures = new();
    private readonly FakeWorkerNudger _nudger = new();
    private readonly HandOffOptions _options = new() { Secret = HandOffTestData.Secret, LeaseMinutes = 7, MaxAttempts = 2 };

    public ScreenshotHandOffTests() => ErrorReference.Configure(ErrorReference.WorkerProgram, ErrorReference.MainLog);

    public void Dispose() => ErrorReference.Reset();

    private CaptureService Service() => new(new LinkClassifier(), _captures, _nudger);

    private HandOffsController Controller() =>
        new(_captures, new FakeCardRepository(), new WakeSignal(TimeProvider.System), _options);

    /// <summary>An upload as the server hands it to the endpoint; <paramref name="length"/> can claim more than is there.</summary>
    private static IFormFile Upload(byte[] bytes, string contentType = "image/png", long? length = null) =>
        new FormFile(new MemoryStream(bytes), 0, length ?? bytes.Length, "image", "screenshot.png")
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };

    // ---- The server: sharing a screenshot (R2.1) ----

    [Fact]
    public async Task AScreenshot_IsSavedWithItsPicture_AndTheWorkerNudged()
    {
        var capture = await Service().AcceptImageAsync("user-1", Upload(Png));

        Assert.Equal(CaptureKind.Image, capture.Kind);
        Assert.Null(capture.SourceUrl);
        var picture = _captures.Images[capture.Id];
        Assert.Equal(Png, picture.Bytes);
        Assert.Equal("image/png", picture.MediaType);
        Assert.Equal(32, picture.Fingerprint.Length);
        Assert.Equal(1, _nudger.Nudges);
    }

    [Fact]
    public async Task TheSamePictureSentAgainWhileWaiting_IsOneCapture()
    {
        var first = await Service().AcceptImageAsync("user-1", Upload(Png));
        var again = await Service().AcceptImageAsync("user-1", Upload(Png));

        Assert.Same(first, again);
        Assert.Single(_captures.Saved);
        Assert.Equal(1, _nudger.Nudges);
    }

    [Fact]
    public async Task TheSamePictureFromSomeoneElse_IsTheirOwnCapture()
    {
        var mine = await Service().AcceptImageAsync("user-1", Upload(Png));
        var theirs = await Service().AcceptImageAsync("user-2", Upload(Png));

        Assert.NotSame(mine, theirs);
        Assert.Equal(2, _captures.Saved.Count);
    }

    [Theory]
    [InlineData("%PDF-1.7 a document")]
    [InlineData("GIF89a an animation")]
    [InlineData("")]
    public async Task AFileThatIsntAPngJpegOrWebP_IsRefused_WhateverItClaimsToBe(string content)
    {
        var exception = await Assert.ThrowsAsync<UnsupportedImageException>(() =>
            Service().AcceptImageAsync("user-1", Upload(Encoding.ASCII.GetBytes(content), contentType: "image/png")));

        Assert.Equal("That file isn't a screenshot Plannr can read. Share a PNG, JPEG or WebP image.", exception.UserMessage);
        Assert.Empty(_captures.Saved);
        Assert.Equal(0, _nudger.Nudges);
    }

    [Fact]
    public async Task APictureOver10MB_IsRefused_BeforeItsRead()
    {
        var exception = await Assert.ThrowsAsync<UnsupportedImageException>(() =>
            Service().AcceptImageAsync("user-1", Upload(Png, length: CaptureImage.MaxBytes + 1)));

        Assert.Equal("That image is too large. Share a screenshot under 10 MB.", exception.UserMessage);
        Assert.Empty(_captures.Saved);
    }

    [Fact]
    public void TheServersLimit_IsTheWorkersLimit() =>
        Assert.Equal(CaptureImage.MaxBytes, new ExtractionOptions().MaxImageBytes);

    // ---- The server: handing the picture to the worker (R2.3) ----

    [Fact]
    public async Task AClaimedScreenshot_SaysImage_WithNoLink()
    {
        _captures.NextClaims.Enqueue(new Capture { Id = 7, Kind = CaptureKind.Image, Attempts = 1, Status = CaptureStatus.Processing });

        var answer = await Controller().ClaimAsync(new ClaimRequest("worker-a"), CancellationToken.None);

        Assert.Equal(new ClaimedCapture(7, CaptureKind.Image, null, 1), answer.Value);
    }

    [Fact]
    public async Task ThePicture_GoesToTheWorkerProcessingIt_WithItsType()
    {
        var capture = await Service().AcceptImageAsync("user-1", Upload(Png));
        capture.Status = CaptureStatus.Processing;

        var answer = await Controller().GetCaptureImageAsync(capture.Id, CancellationToken.None);

        var file = Assert.IsType<FileContentResult>(answer);
        Assert.Equal(Png, file.FileContents);
        Assert.Equal("image/png", file.ContentType);
    }

    [Theory]
    [InlineData(CaptureStatus.Waiting)]
    [InlineData(CaptureStatus.Done)]
    [InlineData(CaptureStatus.Failed)]
    public async Task ThePictureOfACaptureThatIsntBeingProcessed_Is404(CaptureStatus status)
    {
        var capture = await Service().AcceptImageAsync("user-1", Upload(Png));
        capture.Status = status;

        Assert.IsType<NotFoundResult>(await Controller().GetCaptureImageAsync(capture.Id, CancellationToken.None));
    }

    // ---- The worker (R2.3) ----

    private static readonly ClaimedCapture ScreenshotJob = new(43, CaptureKind.Image, null, 1);

    private static CaptureJobProcessor Processor(FakePipeline pipeline, FakePlannrInternalApi api, FakeLogger<CaptureJobProcessor> logger) =>
        new(pipeline, api, new WorkerOptions { Secret = HandOffTestData.Secret, ReportAttempts = 1, ReportRetryBaseSeconds = 0 },
            new FakeTimeProvider(), logger);

    [Fact]
    public async Task TheWorker_FetchesAScreenshotsPicture_AndReadsIt()
    {
        var api = new FakePlannrInternalApi();
        api.Pictures[43] = (Png, "image/png");
        var pipeline = new FakePipeline(_ => throw new InvalidOperationException("Not a link."), (_, _) => HandOffTestData.Card());

        await Processor(pipeline, api, new FakeLogger<CaptureJobProcessor>()).ProcessAsync(ScreenshotJob, CancellationToken.None);

        Assert.Equal([43L], api.PicturesFetched);
        var (image, declared) = Assert.Single(pipeline.Screenshots);
        Assert.Equal(Png, image);
        Assert.Equal("image/png", declared);
        Assert.Equal("Thrift Market", Assert.Single(api.Reported).Result.Card!.Title);
    }

    [Fact]
    public async Task AScreenshotRemovedWhileBeingRead_FailsAsAnExpectedFailure_NotABug()
    {
        var api = new FakePlannrInternalApi();
        var pipeline = new FakePipeline(_ => throw new InvalidOperationException("Not a link."), (_, _) => HandOffTestData.Card());
        var logger = new FakeLogger<CaptureJobProcessor>();

        await Processor(pipeline, api, logger).ProcessAsync(ScreenshotJob, CancellationToken.None);

        Assert.Empty(pipeline.Screenshots);
        Assert.NotNull(Assert.Single(api.Reported).Result.Failure);
        Assert.Equal(LogLevel.Warning, logger.Collector.LatestRecord.Level);
    }

    // ---- The contract: what the two programs send each other (R2.3) ----

    private static readonly Uri ApiUrl = new("http://api.test");

    private static IPlannrInternalApi InternalApi(Action<HttpRequestMessage> record, HttpResponseMessage answer)
    {
        var stub = new StubHttpHandler((request, _) =>
        {
            record(request);
            return Task.FromResult(answer);
        });

        var services = new ServiceCollection();
        services.AddPlannrInternalApi(ApiUrl, HandOffTestData.Secret, TimeSpan.FromSeconds(5))
            .ConfigurePrimaryHttpMessageHandler(() => stub);

        return services.BuildServiceProvider().GetRequiredService<IPlannrInternalApi>();
    }

    [Fact]
    public async Task TheWorker_ReadsAScreenshotClaim_AsTheServerWritesIt()
    {
        JsonSerializerOptions apiJson;
        using (var api = new PlannrApiFactory())
        {
            apiJson = api.Services.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
        }

        var job = new ClaimedCapture(7, CaptureKind.Image, null, 1);
        var answer = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(job, apiJson), Encoding.UTF8, "application/json")
        };

        Assert.Equal(job, await InternalApi(_ => { }, answer).ClaimAsync(new ClaimRequest("worker-a")));
    }

    [Fact]
    public async Task TheWorker_FetchesThePicture_WithTheSecret_AsBytesAndType()
    {
        HttpRequestMessage? asked = null;
        var answer = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png) };
        answer.Content.Headers.ContentType = new MediaTypeHeaderValue("image/webp");

        using var picture = await InternalApi(request => asked = request, answer).GetCaptureImageAsync(42);

        Assert.Equal(HttpMethod.Get, asked!.Method);
        Assert.Equal("http://api.test/internal/captures/42/image", asked.RequestUri!.ToString());
        Assert.Equal(HandOffTestData.Secret, Assert.Single(asked.Headers.GetValues(SharedSecret.HeaderName)));
        Assert.Equal(Png, await picture.ReadAsByteArrayAsync());
        Assert.Equal("image/webp", picture.Headers.ContentType!.MediaType);
    }
}
