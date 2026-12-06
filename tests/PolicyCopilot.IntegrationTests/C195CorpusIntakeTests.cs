using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Infrastructure.SemanticKernel;
using PolicyCopilot.Web.Components.Pages;
using PolicyCopilot.Web.Services;

namespace PolicyCopilot.IntegrationTests;

public sealed class C195CorpusIntakeTests
{
    private const string RetainedPlanRelativePath =
        "results/reviews/CODEXPROMPT191-evidence/c192-h171-be08b146-execution-plan.json";
    private const string FrozenCorpusRelativePath =
        "results/reviews/CODEXPROMPT191A-evidence/frozen-corpus";
    private const string RetainedPlanSha256 =
        "777a69706cda2917fa9aa75622b95321038e92cb4b8ea8668ac808b33512d7a6";
    private const string RunId = "C191-dd1e29e6e0634fd298a7edb287917e2d";
    private const string SourceCommit = "be08b146531f241450fc1f28a9c63aadb2ef7617";
    private const string CorpusRejection =
        "The synthetic document is not part of the owner-approved experimental corpus.";

    private static readonly JsonSerializerOptions PlanJson = new(JsonSerializerDefaults.Web);

    private static readonly IReadOnlyDictionary<string, string> CorpusFileNames =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Kestrel Outpatient MRI Standard"] = "kestrel-mri-standard.txt",
            ["Kestrel Outpatient MRI Exclusion"] = "kestrel-mri-exclusion.txt",
            ["Oriole Mobility Equipment Policy"] = "oriole-mobility-equipment.txt",
            ["Marlowe Diagnostic Ultrasound Policy"] = "marlowe-ultrasound.txt",
            ["Juniper Home Infusion Standard"] = "juniper-home-infusion-standard.txt",
            ["Juniper Home Infusion Authorization Addendum"] = "juniper-home-infusion-authorization.txt",
            ["Aster Home Rehabilitation Base Standard"] = "aster-home-rehabilitation-base.txt",
            ["Aster Home Therapy Rider"] = "aster-home-therapy-rider.txt"
        };

    [Fact]
    public async Task AllRetainedC192CorpusDocumentsPassThroughWebClientAndRealApiMatcher()
    {
        var root = FindRepositoryRoot();
        var plan = LoadC192Plan(root);
        Assert.Equal(RunId, plan.RunId);
        Assert.Equal(SourceCommit, plan.SourceCommit);
        Assert.Equal(8, plan.Documents.Count);

        var capture = new IntakeCapture();
        var matcher = new RecordingExecutionPlan(plan);
        using var factory = new CorpusApiFactory(matcher, capture);
        using var http = factory.CreateClient();
        var webClient = new PolicyCopilotApiClient(http);

        foreach (var expected in plan.Documents)
        {
            var fileName = CorpusFileNames[expected.Title];
            var filePath = Path.Combine(root, FrozenCorpusRelativePath, fileName);
            var bytes = await File.ReadAllBytesAsync(filePath);
            var localHash = Sha256(bytes);
            Assert.Equal(expected.ContentSha256, localHash);

            var index = capture.Records.Length;
            var component = new Documents();
            SetProperty(component, "Api", webClient);
            SetProperty(component, "HostEnvironment", factory.Services.GetRequiredService<IWebHostEnvironment>());
            SetField(component, "file", new TestBrowserFile(fileName, bytes));
            SetField(component, "title", expected.Title);
            SetField(component, "jurisdiction", expected.Jurisdiction);
            SetField(component, "planType", expected.PlanType);
            SetField(component, "effectiveDate", expected.EffectiveDate!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            SetField(component, "expirationDate", string.Empty);
            SetField(component, "syntheticForDevelopment", true);
            var upload = typeof(Documents).GetMethod("Upload", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(upload);
            await (Task)upload.Invoke(component, null)!;

            var wire = Assert.Single(capture.Records.Skip(index));
            var bound = Assert.Single(matcher.Attempts.Skip(index));
            var diagnostics = Describe(expected, new UploadInput(fileName, expected.Title, expected.Jurisdiction,
                expected.PlanType, expected.EffectiveDate, expected.ExpirationDate, bytes), wire, bound);

            AssertMultipartFileBoundary(wire, bytes.Length, localHash, expected.EffectiveDate,
                expected.ExpirationDate is not null);
            Assert.Equal(expected.Title, wire.Title);
            Assert.Equal(expected.Jurisdiction, wire.Jurisdiction);
            Assert.Equal(expected.PlanType, wire.PlanType);
            Assert.Equal(expected.EffectiveDate?.ToString("O", CultureInfo.InvariantCulture), wire.EffectiveDate);
            Assert.False(wire.ExpirationDatePartPresent);
            Assert.Equal(expected.Title, bound.Title);
            Assert.Equal(expected.Jurisdiction, bound.Jurisdiction);
            Assert.Equal(expected.PlanType, bound.PlanType);
            Assert.Equal(expected.EffectiveDate, bound.EffectiveDate);
            Assert.Equal(expected.ExpirationDate, bound.ExpirationDate);
            Assert.Equal(localHash, bound.ContentSha256);
            Assert.True(bound.Authorized, diagnostics);
            Assert.Null(GetField<string?>(component, "uploadError"));
            Assert.NotNull(GetField<object?>(component, "success"));
        }

        var documents = await webClient.DocumentsAsync();
        Assert.True(documents.IsSuccess, documents.Error);
        Assert.NotNull(documents.Value);
        Assert.Equal(8, documents.Value.Length);
        Assert.All(documents.Value, document => Assert.True(document.IsSyntheticData));
    }

    [Fact]
    public async Task RealMatcherRejectsEachSingleFieldAndRawContentVariation()
    {
        var root = FindRepositoryRoot();
        var plan = LoadC192Plan(root);
        var expected = plan.Documents[0];
        var fileName = CorpusFileNames[expected.Title];
        var bytes = await File.ReadAllBytesAsync(Path.Combine(root, FrozenCorpusRelativePath, fileName));
        var original = new UploadInput(fileName, expected.Title, expected.Jurisdiction, expected.PlanType,
            expected.EffectiveDate, expected.ExpirationDate, bytes);
        var variations = new (string Name, UploadInput Input)[]
        {
            ("title", original with { Title = expected.Title + " altered" }),
            ("jurisdiction", original with { Jurisdiction = expected.Jurisdiction + " altered" }),
            ("plan type", original with { PlanType = expected.PlanType + " altered" }),
            ("effective date", original with { EffectiveDate = expected.EffectiveDate!.Value.AddDays(1) }),
            ("expiration date", original with { ExpirationDate = new DateOnly(2025, 1, 2) }),
            ("file content/hash", original with { Bytes = [.. bytes, (byte)'!'] }),
            ("empty file/hash", original with { Bytes = [] })
        };

        var capture = new IntakeCapture();
        var matcher = new RecordingExecutionPlan(plan);
        using var factory = new CorpusApiFactory(matcher, capture);
        using var http = factory.CreateClient();
        var webClient = new PolicyCopilotApiClient(http);

        foreach (var (name, input) in variations)
        {
            var index = capture.Records.Length;
            var logIndex = capture.Logs.Length;
            using var stream = new MemoryStream(input.Bytes, writable: false);
            var result = await webClient.UploadAsync(stream, input.FileName, input.Title, input.Jurisdiction,
                input.PlanType, input.EffectiveDate, input.ExpirationDate, $"c195-negative-{name}",
                syntheticForDevelopment: true);

            var wire = Assert.Single(capture.Records.Skip(index));
            var bound = Assert.Single(matcher.Attempts.Skip(index));
            var diagnostics = Describe(expected, input, wire, bound);
            var predicate = name switch
            {
                "title" => "title",
                "jurisdiction" => "jurisdiction",
                "plan type" => "planType",
                "effective date" => "effectiveDate",
                "expiration date" => "expirationDate",
                _ => "contentSha256"
            };

            AssertMultipartFileBoundary(wire, input.Bytes.Length, Sha256(input.Bytes), input.EffectiveDate,
                input.ExpirationDate is not null);
            Assert.False(bound.Authorized, $"The changed {name} unexpectedly matched the C191 plan. {diagnostics}");
            Assert.Contains(predicate, bound.FailedPredicates);
            Assert.False(result.IsSuccess, $"The changed {name} was unexpectedly accepted. {diagnostics}");
            Assert.Equal(CorpusRejection, result.Error);
            var rejectionLog = Assert.Single(capture.Logs.Skip(logIndex));
            Assert.Contains($"Failed predicates: {predicate}", rejectionLog, StringComparison.Ordinal);
            Assert.DoesNotContain(input.Title, rejectionLog, StringComparison.Ordinal);
            Assert.DoesNotContain(input.Jurisdiction, rejectionLog, StringComparison.Ordinal);
            Assert.DoesNotContain(Sha256(input.Bytes), rejectionLog, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task EmptyExpirationMultipartPartIsRejectedBeforeCorpusAuthorization()
    {
        var root = FindRepositoryRoot();
        var plan = LoadC192Plan(root);
        var expected = plan.Documents.First(document => document.ExpirationDate is null);
        var fileName = CorpusFileNames[expected.Title];
        var bytes = await File.ReadAllBytesAsync(Path.Combine(root, FrozenCorpusRelativePath, fileName));
        var capture = new IntakeCapture();
        var matcher = new RecordingExecutionPlan(plan);
        using var factory = new CorpusApiFactory(matcher, capture);
        using var http = factory.CreateClient();

        using var form = new MultipartFormDataContent();
        using var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new("text/plain");
        form.Add(file, "file", fileName);
        form.Add(new StringContent(expected.Title), "title");
        form.Add(new StringContent(expected.Jurisdiction), "jurisdiction");
        form.Add(new StringContent(expected.PlanType), "planType");
        form.Add(new StringContent(expected.EffectiveDate!.Value.ToString("O", CultureInfo.InvariantCulture)), "effectiveDate");
        form.Add(new StringContent(string.Empty), "expirationDate");
        form.Add(new StringContent("true"), "syntheticForDevelopment");

        using var response = await http.PostAsync("/api/documents", form);
        var wire = Assert.Single(capture.Records);
        var responseBody = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("The value '' is not valid for 'ExpirationDate'.", responseBody, StringComparison.Ordinal);
        Assert.Empty(matcher.Attempts);
        Assert.True(wire.ExpirationDatePartPresent);
        Assert.Equal(string.Empty, wire.ExpirationDate);
    }

    private static void AssertMultipartFileBoundary(IntakeRequestRecord actual,
        int expectedLength, string expectedSha256, DateOnly? expectedEffectiveDate,
        bool expectedExpirationDatePresent)
    {
        Assert.StartsWith("multipart/form-data", actual.ContentType, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("boundary=", actual.ContentType, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(expectedLength, actual.FileLength);
        Assert.Equal(expectedSha256, actual.RawFileSha256);
        Assert.Equal("text/plain", actual.FileContentType);
        Assert.Equal("true", actual.SyntheticForDevelopment);
        Assert.Equal(expectedEffectiveDate?.ToString("O", CultureInfo.InvariantCulture), actual.EffectiveDate);
        Assert.Equal(expectedExpirationDatePresent, actual.ExpirationDatePartPresent);
    }

    private static string Describe(C191ApprovedDocument expected, UploadInput input,
        IntakeRequestRecord wire, DocumentAuthorizationAttempt bound) =>
        JsonSerializer.Serialize(new
        {
            expected = new
            {
                expected.Title,
                expected.Jurisdiction,
                expected.PlanType,
                expected.EffectiveDate,
                expected.ExpirationDate,
                FileLength = input.Bytes.Length,
                expected.ContentSha256
            },
            webClientInput = new
            {
                input.Title,
                input.Jurisdiction,
                input.PlanType,
                input.EffectiveDate,
                input.ExpirationDate,
                FileLength = input.Bytes.Length,
                ContentSha256 = Sha256(input.Bytes)
            },
            multipart = new
            {
                wire.Title,
                wire.Jurisdiction,
                wire.PlanType,
                wire.EffectiveDate,
                wire.ExpirationDatePartPresent,
                wire.ExpirationDate,
                wire.FileName,
                wire.FileLength,
                wire.RawFileSha256
            },
            apiBound = new
            {
                bound.Title,
                bound.Jurisdiction,
                bound.PlanType,
                bound.EffectiveDate,
                bound.ExpirationDate,
                bound.ContentSha256,
                bound.Authorized
            }
        });

    internal static C191ExecutionPlan LoadC192Plan(string root)
    {
        var path = Path.Combine(root, RetainedPlanRelativePath);
        if (File.Exists(path))
        {
            var bytes = File.ReadAllBytes(path);
            Assert.Equal(RetainedPlanSha256, Sha256(bytes));
            var plan = JsonSerializer.Deserialize<C191ExecutionPlan>(bytes, PlanJson);
            Assert.NotNull(plan);
            return plan;
        }

        // The C192 plan is a local run artifact. This portable test fallback preserves its exact
        // document authorization entries without copying or modifying the retained plan file.
        return new C191ExecutionPlan(
            "healthcarepolicycopilot.c191-execution-plan.v1",
            RunId,
            SourceCommit,
            "CODEXPROMPT191",
            "1749c4f29d76939082bcabfc37d7eca650fd5c0e6fe8238cc820ecf0ed8488b3",
            C191LiveEvidenceSelectionConfiguration.ModelName,
            C191LiveEvidenceSelectionConfiguration.ModelDigest,
            C191LiveEvidenceSelectionConfiguration.ModelDigest,
            C191LiveEvidenceSelectionConfiguration.PromptContractVersion,
            4_096,
            256,
            5,
            300,
            1_200,
            [],
            [
                new("Kestrel Outpatient MRI Standard", "Kestrel-State", "Kestrel-Choice", new(2025, 1, 1), null,
                    "25e503fc5b05272d060edb73c95d0bf30b31050635d2a53bac96b8ebccdceca0"),
                new("Kestrel Outpatient MRI Exclusion", "Kestrel-State", "Kestrel-Choice", new(2025, 1, 1), null,
                    "56f1639163c57c990c072cd14c7b6a60c16ae5ee4a0ab6f2a93e4ed9229f2444"),
                new("Oriole Mobility Equipment Policy", "Oriole-State", "Oriole-Choice", new(2025, 1, 1), null,
                    "d0f4a98e25376ca85520432b031edad5dec6a6235671166bc7960b541c600af2"),
                new("Marlowe Diagnostic Ultrasound Policy", "Marlowe-State", "Marlowe-Choice", new(2025, 1, 1), null,
                    "0a971bb73ab2488b337f04080bd6bc01f1fdf22dbd304e9810d375e4fe0f1350"),
                new("Juniper Home Infusion Standard", "Juniper-State", "Juniper-Select", new(2025, 1, 1), null,
                    "eb5a012efb0a3783748a9ba8ab2b86367ff69d0ddcf52f0f23c706392d1b6d2c"),
                new("Juniper Home Infusion Authorization Addendum", "Juniper-State", "Juniper-Select", new(2025, 1, 1), null,
                    "be2da41d3db79573ec28c616bc690bf4e4bb75e6961d057922df517cdd779526"),
                new("Aster Home Rehabilitation Base Standard", "Aster-State", "Aster-Choice", new(2025, 1, 1), null,
                    "3d9f0ea9d2259ca1250245718b0ff76cd022d91d1d54f4c42444a8159aae55c2"),
                new("Aster Home Therapy Rider", "Aster-State", "Aster-Choice", new(2025, 1, 1), null,
                    "c0f0607c912c5c65283450ae7ceb838d5a11b10b5072391e33e8b29642a923d9")
            ]);
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "HealthcarePolicyCopilot.sln")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Could not locate the HealthcarePolicyCopilot repository root.");
    }

    private static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void SetProperty(object target, string name, object value)
    {
        var property = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.NotNull(property);
        property.SetValue(target, value);
    }

    private static void SetField(object target, string name, object value)
    {
        var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        field.SetValue(target, value);
    }

    private static T? GetField<T>(object target, string name)
    {
        var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return (T?)field.GetValue(target);
    }

    private sealed record UploadInput(
        string FileName,
        string Title,
        string Jurisdiction,
        string PlanType,
        DateOnly? EffectiveDate,
        DateOnly? ExpirationDate,
        byte[] Bytes);

    private sealed class TestBrowserFile(string name, byte[] bytes) : IBrowserFile
    {
        public string Name => name;
        public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;
        public long Size => bytes.Length;
        public string ContentType => "text/plain";

        public Stream OpenReadStream(long maxAllowedSize, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Size > maxAllowedSize)
                throw new IOException("The test document exceeds the component upload limit.");
            return new MemoryStream(bytes, writable: false);
        }
    }

    internal sealed record IntakeRequestRecord(
        string ContentType,
        string FileName,
        string FileContentType,
        long FileLength,
        string RawFileSha256,
        string Title,
        string Jurisdiction,
        string PlanType,
        string? EffectiveDate,
        bool ExpirationDatePartPresent,
        string ExpirationDate,
        string SyntheticForDevelopment);

    internal sealed record DocumentAuthorizationAttempt(
        string Title,
        string Jurisdiction,
        string PlanType,
        DateOnly? EffectiveDate,
        DateOnly? ExpirationDate,
        string ContentSha256,
        bool Authorized,
        IReadOnlyList<string> FailedPredicates);

    internal sealed class IntakeCapture
    {
        private readonly ConcurrentQueue<IntakeRequestRecord> _records = new();
        private readonly ConcurrentQueue<string> _logs = new();
        public IntakeRequestRecord[] Records => _records.ToArray();
        public string[] Logs => _logs.ToArray();
        public void Add(IntakeRequestRecord record) => _records.Enqueue(record);
        public void AddLog(string message) => _logs.Enqueue(message);
    }

    internal sealed class RecordingExecutionPlan(C191ExecutionPlan plan) : IEvidenceSelectionExecutionPlan,
        IC191SyntheticDocumentAuthorizationDiagnostics
    {
        private readonly C191EvidenceSelectionExecutionPlan _matcher = new(plan);
        private readonly ConcurrentQueue<DocumentAuthorizationAttempt> _attempts = new();
        public DocumentAuthorizationAttempt[] Attempts => _attempts.ToArray();

        public EvidenceSelectionExecutionAuthorization Authorize(bool operatorIntent,
            EvaluatePolicyQuestionRequest request) => _matcher.Authorize(operatorIntent, request);

        public bool IsApprovedSyntheticDocument(string title, string jurisdiction, string planType,
            DateOnly? effectiveDate, DateOnly? expirationDate, string contentSha256)
        {
            var authorized = _matcher.IsApprovedSyntheticDocument(title, jurisdiction, planType,
                effectiveDate, expirationDate, contentSha256);
            var failedPredicates = authorized ? [] : _matcher.GetSyntheticDocumentAuthorizationFailurePredicates(
                title, jurisdiction, planType, effectiveDate, expirationDate, contentSha256);
            _attempts.Enqueue(new(title, jurisdiction, planType, effectiveDate, expirationDate,
                contentSha256, authorized, failedPredicates));
            return authorized;
        }

        public IReadOnlyList<string> GetSyntheticDocumentAuthorizationFailurePredicates(string title,
            string jurisdiction, string planType, DateOnly? effectiveDate, DateOnly? expirationDate,
            string contentSha256) => _matcher.GetSyntheticDocumentAuthorizationFailurePredicates(title,
            jurisdiction, planType, effectiveDate, expirationDate, contentSha256);
    }

    internal sealed class CorpusApiFactory(
        IEvidenceSelectionExecutionPlan matcher,
        IntakeCapture capture) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Hcp:ExperimentalEvidenceSelection:Enabled"] = "true",
                    ["Hcp:ExperimentalEvidenceSelection:LiveProviderEnabled"] = "false",
                    ["Hcp:ExperimentalEvidenceSelection:OwnerExecutionPlanOptIn"] = "false"
                }));
            builder.ConfigureLogging(logging => logging.AddProvider(new IntakeLogProvider(capture)));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEvidenceSelectionExecutionPlan>();
                services.AddSingleton(matcher);
                services.AddSingleton<IStartupFilter>(new IntakeCaptureStartupFilter(capture));
            });
        }
    }

    private sealed class IntakeCaptureStartupFilter(IntakeCapture capture) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (HttpMethods.IsPost(context.Request.Method) &&
                    context.Request.Path.Equals("/api/documents", StringComparison.OrdinalIgnoreCase))
                {
                    context.Request.EnableBuffering();
                    var form = await context.Request.ReadFormAsync(context.RequestAborted);
                    var file = Assert.Single(form.Files);
                    await using var stream = file.OpenReadStream();
                    var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, context.RequestAborted))
                        .ToLowerInvariant();
                    capture.Add(new IntakeRequestRecord(
                        context.Request.ContentType ?? string.Empty,
                        file.FileName,
                        file.ContentType,
                        file.Length,
                        hash,
                        form["title"].ToString(),
                        form["jurisdiction"].ToString(),
                        form["planType"].ToString(),
                        form.ContainsKey("effectiveDate") ? form["effectiveDate"].ToString() : null,
                        form.ContainsKey("expirationDate"),
                        form["expirationDate"].ToString(),
                        form["syntheticForDevelopment"].ToString()));
                    if (context.Request.Body.CanSeek)
                        context.Request.Body.Position = 0;
                }

                await nextMiddleware(context);
            });
            next(app);
        };
    }

    private sealed class IntakeLogProvider(IntakeCapture capture) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new IntakeLogger(capture);
        public void Dispose() { }
    }

    private sealed class IntakeLogger(IntakeCapture capture) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
                capture.AddLog(formatter(state, exception));
        }
    }
}
