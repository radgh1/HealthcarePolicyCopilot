using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using PolicyCopilot.Infrastructure.SemanticKernel;
using Xunit.Sdk;

namespace PolicyCopilot.IntegrationTests;

public sealed class C197RenderedCorpusIntakeBrowserTests
{
    private const string CorpusRelativePath = "results/reviews/CODEXPROMPT191A-evidence/frozen-corpus";
    private const string CorpusRejection =
        "The synthetic document is not part of the owner-approved experimental corpus.";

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

    [C197BrowserFact]
    [Trait("Category", "Browser")]
    public async Task RenderedWebUploadUsesBlazorBoundValuesAndRealC191Matcher()
    {
        var root = FindRepositoryRoot();
        var plan = C195CorpusIntakeTests.LoadC192Plan(root);
        Assert.Equal(8, plan.Documents.Count);

        var capture = new C195CorpusIntakeTests.IntakeCapture();
        var matcher = new C195CorpusIntakeTests.RecordingExecutionPlan(plan);
        using var apiFactory = new C195CorpusIntakeTests.CorpusApiFactory(matcher, capture);
        using var apiClient = apiFactory.CreateClient();
        await using var proxy = await StartApiProxyAsync(root, apiClient);

        var webPort = ReserveLoopbackPort();
        var webAddress = $"http://127.0.0.1:{webPort}";
        var webProcess = StartWebApplication(root, webAddress, proxy.Address);
        var processOutput = new ConcurrentQueue<string>();
        webProcess.OutputDataReceived += (_, args) => { if (args.Data is not null) processOutput.Enqueue(args.Data); };
        webProcess.ErrorDataReceived += (_, args) => { if (args.Data is not null) processOutput.Enqueue(args.Data); };
        webProcess.BeginOutputReadLine();
        webProcess.BeginErrorReadLine();

        try
        {
            await WaitForWebAsync(webProcess, webAddress, processOutput);
            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = true,
                ExecutablePath = FindBrowserExecutable()
            });
            var page = await browser.NewPageAsync();
            page.SetDefaultTimeout(30_000);
            page.SetDefaultNavigationTimeout(30_000);

            foreach (var expected in plan.Documents)
            {
                var path = Path.Combine(root, CorpusRelativePath, CorpusFileNames[expected.Title]);
                var bytes = await File.ReadAllBytesAsync(path);
                var expectedHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))
                    .ToLowerInvariant();
                Assert.Equal(expected.ContentSha256, expectedHash);

                await NavigateAfterCircuitConnectAsync(page, $"{webAddress}/documents");
                await ConfirmCircuitDispatchAsync(page, proxy);
                await SelectAndWaitForServerAsync(page, path);
                await FillExpectedValuesAsync(page, expected);
                var dom = await ReadDomValuesAsync(page);

                var recordIndex = capture.Records.Length;
                var attemptIndex = matcher.Attempts.Length;
                await page.Locator("button.btn-primary").ClickAsync();
                await page.Locator(".alert-success").WaitForAsync(new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Visible,
                    Timeout = 30_000
                });

                var wire = Assert.Single(capture.Records.Skip(recordIndex));
                var attempt = Assert.Single(matcher.Attempts.Skip(attemptIndex));
                var diagnostics = $"DOM={dom}; multipart={wire}; API/matcher={attempt}";
                Assert.Equal(expected.Title, dom.Title);
                Assert.Equal(expected.Jurisdiction, dom.Jurisdiction);
                Assert.Equal(expected.PlanType, dom.PlanType);
                Assert.Equal(expected.EffectiveDate!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), dom.EffectiveDate);
                Assert.Equal(string.Empty, dom.ExpirationDate);
                Assert.Equal(expected.Title, wire.Title);
                Assert.Equal(expected.Jurisdiction, wire.Jurisdiction);
                Assert.Equal(expected.PlanType, wire.PlanType);
                Assert.Equal(expected.EffectiveDate.Value.ToString("O", CultureInfo.InvariantCulture), wire.EffectiveDate);
                Assert.False(wire.ExpirationDatePartPresent);
                Assert.Equal(bytes.Length, wire.FileLength);
                Assert.Equal(expectedHash, wire.RawFileSha256);
                Assert.Equal(expected.Title, attempt.Title);
                Assert.Equal(expected.Jurisdiction, attempt.Jurisdiction);
                Assert.Equal(expected.PlanType, attempt.PlanType);
                Assert.Equal(expected.EffectiveDate, attempt.EffectiveDate);
                Assert.Equal(expected.ExpirationDate, attempt.ExpirationDate);
                Assert.Equal(expectedHash, attempt.ContentSha256);
                Assert.True(attempt.Authorized, diagnostics);
            }

            var baseline = plan.Documents[0];
            var baselinePath = Path.Combine(root, CorpusRelativePath, CorpusFileNames[baseline.Title]);
            await NavigateAfterCircuitConnectAsync(page, $"{webAddress}/documents");
            await ConfirmCircuitDispatchAsync(page, proxy);
            await SelectAndWaitForServerAsync(page, baselinePath);
            await FillExpectedValuesAsync(page, baseline with { Title = baseline.Title + " altered" });
            var alteredDom = await ReadDomValuesAsync(page);
            var rejectedRecordIndex = capture.Records.Length;
            var rejectedAttemptIndex = matcher.Attempts.Length;
            await page.Locator("button.btn-primary").ClickAsync();
            await page.Locator(".alert-danger").WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 30_000
            });
            var rejectedWire = Assert.Single(capture.Records.Skip(rejectedRecordIndex));
            var rejectedAttempt = Assert.Single(matcher.Attempts.Skip(rejectedAttemptIndex));
            Assert.Equal(baseline.Title + " altered", alteredDom.Title);
            Assert.False(rejectedAttempt.Authorized);
            Assert.Contains("title", rejectedAttempt.FailedPredicates);
            Assert.Equal(CorpusRejection, await CaptureUploadErrorAsync(page));
            Assert.Equal(baseline.Jurisdiction, rejectedWire.Jurisdiction);

            byte[] mutatedBytes = [.. await File.ReadAllBytesAsync(baselinePath), (byte)'!'];
            await NavigateAfterCircuitConnectAsync(page, $"{webAddress}/documents");
            await ConfirmCircuitDispatchAsync(page, proxy);
            await SelectAndWaitForServerAsync(page, new FilePayload
            {
                Name = CorpusFileNames[baseline.Title],
                MimeType = "text/plain",
                Buffer = mutatedBytes
            });
            await FillExpectedValuesAsync(page, baseline);
            var mutatedDom = await ReadDomValuesAsync(page);
            var mutatedRecordIndex = capture.Records.Length;
            var mutatedAttemptIndex = matcher.Attempts.Length;
            await page.Locator("button.btn-primary").ClickAsync();
            await page.Locator(".alert-danger").WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 30_000
            });
            var mutatedWire = Assert.Single(capture.Records.Skip(mutatedRecordIndex));
            var mutatedAttempt = Assert.Single(matcher.Attempts.Skip(mutatedAttemptIndex));
            var mutatedHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(mutatedBytes))
                .ToLowerInvariant();
            Assert.Equal(baseline.Title, mutatedDom.Title);
            Assert.Equal(mutatedBytes.Length, mutatedWire.FileLength);
            Assert.Equal(mutatedHash, mutatedWire.RawFileSha256);
            Assert.False(mutatedAttempt.Authorized);
            Assert.Contains("contentSha256", mutatedAttempt.FailedPredicates);
            Assert.Equal(CorpusRejection, await CaptureUploadErrorAsync(page));
        }
        catch (Exception exception)
        {
            var output = string.Join(Environment.NewLine, processOutput);
            throw new XunitException($"Rendered C197 browser regression failed. Web host output:{Environment.NewLine}{output}{Environment.NewLine}{exception}");
        }
        finally
        {
            if (!webProcess.HasExited)
            {
                webProcess.Kill(entireProcessTree: true);
                await webProcess.WaitForExitAsync();
            }
            webProcess.Dispose();
        }
    }

    private static async Task NavigateAfterCircuitConnectAsync(IPage page, string url)
    {
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<IWebSocket> onWebSocket = (_, socket) =>
        {
            if (socket.Url.Contains("/_blazor", StringComparison.OrdinalIgnoreCase))
                connected.TrySetResult();
        };
        page.WebSocket += onWebSocket;
        try
        {
            await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
            await connected.Task.WaitAsync(TimeSpan.FromSeconds(20));
        }
        finally
        {
            page.WebSocket -= onWebSocket;
        }
    }

    private static async Task ConfirmCircuitDispatchAsync(IPage page, ApiProxyHost proxy)
    {
        var priorRequests = proxy.RequestCount;
        await page.Locator("button.btn-outline-primary").ClickAsync();
        await proxy.WaitForRequestCountAsync(priorRequests + 1);
    }

    private static async Task SelectAndWaitForServerAsync(IPage page, string path)
    {
        var title = Path.GetFileNameWithoutExtension(path).Replace('-', ' ');
        await page.Locator("#policy-file").SetInputFilesAsync(path);
        await page.WaitForFunctionAsync(
            "expected => document.querySelector('#title')?.value === expected", title);
    }

    private static async Task SelectAndWaitForServerAsync(IPage page, FilePayload payload)
    {
        var title = Path.GetFileNameWithoutExtension(payload.Name).Replace('-', ' ');
        await page.Locator("#policy-file").SetInputFilesAsync([payload]);
        await page.WaitForFunctionAsync(
            "expected => document.querySelector('#title')?.value === expected", title);
    }

    private static async Task FillExpectedValuesAsync(IPage page, C191ApprovedDocument expected)
    {
        await FillAndCommitAsync(page.Locator("#title"), expected.Title);
        await FillAndCommitAsync(page.Locator("#jurisdiction"), expected.Jurisdiction);
        await FillAndCommitAsync(page.Locator("#plan"), expected.PlanType);
        await FillAndCommitAsync(page.Locator("#effective"), expected.EffectiveDate!.Value
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        await FillAndCommitAsync(page.Locator("#expiration"), expected.ExpirationDate?.ToString(
            "yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty);
        await page.Locator("#synthetic-policy").CheckAsync();
        await page.Locator("button.btn-primary").FocusAsync();
    }

    private static async Task FillAndCommitAsync(ILocator input, string value)
    {
        await input.FillAsync(value);
        await input.PressAsync("Tab");
    }

    private static async Task<BrowserFormValues> ReadDomValuesAsync(IPage page) => new(
        await page.Locator("#title").InputValueAsync(),
        await page.Locator("#jurisdiction").InputValueAsync(),
        await page.Locator("#plan").InputValueAsync(),
        await page.Locator("#effective").InputValueAsync(),
        await page.Locator("#expiration").InputValueAsync());

    private static async Task<string?> CaptureUploadErrorAsync(IPage page) =>
        (await page.Locator(".alert-danger").TextContentAsync())?.Trim();

    private static async Task<ApiProxyHost> StartApiProxyAsync(string root, HttpClient apiClient)
    {
        var port = ReserveLoopbackPort();
        var requests = new ConcurrentQueue<string>();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = root,
            EnvironmentName = "Development"
        });
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        var proxy = builder.Build();
        proxy.Run(async context =>
        {
            var pathAndQuery = context.Request.PathBase.Add(context.Request.Path).ToUriComponent() +
                               context.Request.QueryString.ToUriComponent();
            using var outgoing = new HttpRequestMessage(new HttpMethod(context.Request.Method),
                new Uri($"http://localhost{pathAndQuery}"));
            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
            {
                outgoing.Content = new StreamContent(context.Request.Body);
                if (context.Request.ContentLength is not null)
                    outgoing.Content.Headers.ContentLength = context.Request.ContentLength;
            }

            foreach (var header in context.Request.Headers)
            {
                if (header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase) ||
                    header.Key.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!outgoing.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()))
                    outgoing.Content?.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
            }

            using var response = await apiClient.SendAsync(outgoing,
                HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
            context.Response.StatusCode = (int)response.StatusCode;
            foreach (var header in response.Headers)
                context.Response.Headers[header.Key] = header.Value.ToArray();
            foreach (var header in response.Content.Headers)
                context.Response.Headers[header.Key] = header.Value.ToArray();
            context.Response.Headers.Remove("transfer-encoding");
            await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
            requests.Enqueue($"{context.Request.Method} {context.Request.Path}");
        });
        await proxy.StartAsync();
        var server = proxy.Services.GetRequiredService<IServer>();
        var address = server.Features.Get<IServerAddressesFeature>()?.Addresses.Single()
            ?? throw new InvalidOperationException("The isolated API proxy did not publish its loopback address.");
        return new ApiProxyHost(proxy, address, requests);
    }

    private static Process StartWebApplication(string root, string address, string apiAddress)
    {
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent?.Name ?? "Release";
        var webProject = Path.Combine(root, "src", "PolicyCopilot.Web");
        var assembly = Path.Combine(webProject, "bin", configuration, "net8.0", "PolicyCopilot.Web.dll");
        if (!File.Exists(assembly))
            throw new FileNotFoundException("The Web application must be built before the C197 browser test.", assembly);

        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = webProject,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(assembly);
        startInfo.ArgumentList.Add("--urls");
        startInfo.ArgumentList.Add(address);
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        startInfo.Environment["DOTNET_ENVIRONMENT"] = "Development";
        startInfo.Environment["PolicyCopilotApi__BaseUrl"] = apiAddress;
        startInfo.Environment["DOTNET_NOLOGO"] = "true";

        return Process.Start(startInfo)
            ?? throw new InvalidOperationException("The isolated Web application process could not be started.");
    }

    private static async Task WaitForWebAsync(Process webProcess, string address,
        ConcurrentQueue<string> processOutput)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (webProcess.HasExited)
                throw new InvalidOperationException($"The isolated Web process exited with {webProcess.ExitCode}: {string.Join(" | ", processOutput)}");
            try
            {
                using var response = await http.GetAsync($"{address}/documents");
                if (response.StatusCode == HttpStatusCode.OK)
                    return;
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) { }
            await Task.Delay(200);
        }

        throw new TimeoutException($"The isolated Web application did not become ready: {string.Join(" | ", processOutput)}");
    }

    private static string FindBrowserExecutable()
    {
        var candidates = new[]
        {
            Environment.GetEnvironmentVariable("C197_BROWSER_PATH"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Microsoft", "Edge", "Application", "msedge.exe")
        };
        return candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
               ?? throw new FileNotFoundException("Install Playwright Chromium or set C197_BROWSER_PATH to a local Chrome/Edge executable.");
    }

    private static int ReserveLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "HealthcarePolicyCopilot.sln")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Could not locate the HealthcarePolicyCopilot repository root.");
    }

    private sealed record BrowserFormValues(
        string Title,
        string Jurisdiction,
        string PlanType,
        string EffectiveDate,
        string ExpirationDate);

    private sealed class ApiProxyHost(WebApplication application, string address,
        ConcurrentQueue<string> requests) : IAsyncDisposable
    {
        public string Address { get; } = address;
        public int RequestCount => requests.Count;

        public async Task WaitForRequestCountAsync(int count)
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            while (requests.Count < count && DateTimeOffset.UtcNow < deadline)
                await Task.Delay(25);
            if (requests.Count < count)
                throw new TimeoutException("The rendered Web circuit did not complete the expected API call.");
        }

        public async ValueTask DisposeAsync()
        {
            await application.StopAsync();
            await application.DisposeAsync();
        }
    }
}

public sealed class C197BrowserFactAttribute : FactAttribute
{
    public C197BrowserFactAttribute()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("C197_RUN_BROWSER_TESTS"), "1",
                StringComparison.Ordinal))
            Skip = "Set C197_RUN_BROWSER_TESTS=1 to run the isolated Chromium regression.";
    }
}
