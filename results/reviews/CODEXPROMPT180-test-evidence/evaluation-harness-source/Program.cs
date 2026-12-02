using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

internal static class CaptureEvaluation
{
    private static readonly string[] CandidatePaths =
    [
        "src/PolicyCopilot.Application/Models/PolicyEvidenceRelationship.cs",
        "src/PolicyCopilot.Application/UseCases/PolicyEvidenceRelationshipResolver.cs",
        "src/PolicyCopilot.Application/UseCases/PolicyQuestionService.cs",
        "src/PolicyCopilot.Infrastructure/InMemory/DeterministicGroundedLanguageModelService.cs"
    ];

    public static async Task Main()
    {
        var root = Directory.GetCurrentDirectory();
        var outputDirectory = Path.Combine(root, "results", "reviews");
        Directory.CreateDirectory(outputDirectory);
        var sourceHashes = CandidatePaths.ToDictionary(path => path, path =>
        {
            var fullPath = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fullPath))).ToLowerInvariant();
        });
        var sourceBaseCommit = Git(root, "rev-parse", "HEAD");
        using var factory = new WebApplicationFactory<global::Program>()
            .WithWebHostBuilder(builder => builder.UseContentRoot(Path.Combine(root, "src", "PolicyCopilot.Api")).UseEnvironment("Development"));
        using var client = factory.CreateClient();
        await CaptureAsync(client, outputDirectory, sourceBaseCommit, sourceHashes, null, "CODEXPROMPT180-evaluation-v1.json");
        await CaptureAsync(client, outputDirectory, sourceBaseCommit, sourceHashes, "v2", "CODEXPROMPT180-evaluation-v2.json");
    }

    private static async Task CaptureAsync(HttpClient client, string outputDirectory, string sourceBaseCommit,
        IReadOnlyDictionary<string, string> sourceHashes, string? version, string filename)
    {
        var endpoint = version is null ? "/api/evaluations/run" : $"/api/evaluations/run?version={version}";
        using var response = await client.PostAsync(endpoint, content: null);
        var body = await response.Content.ReadAsStringAsync();
        var envelope = new JsonObject
        {
            ["schema"] = "healthcarepolicycopilot.actual-evaluation-response.v1",
            ["capturedAtUtc"] = DateTimeOffset.UtcNow.ToString("O"),
            ["candidateBaseCommit"] = sourceBaseCommit,
            ["candidateSourceSha256"] = JsonSerializer.SerializeToNode(sourceHashes),
            ["pipeline"] = version ?? "v1-default",
            ["endpoint"] = endpoint,
            ["httpStatus"] = (int)response.StatusCode,
            ["response"] = JsonNode.Parse(body)
        };
        var output = Path.Combine(outputDirectory, filename);
        await File.WriteAllTextAsync(output, envelope.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Evaluation endpoint {endpoint} returned {(int)response.StatusCode}; response retained at {output}.");
        Console.WriteLine($"pipeline={version ?? "v1-default"} status={(int)response.StatusCode} response_bytes={System.Text.Encoding.UTF8.GetByteCount(body)} output={output}");
    }

    private static string Git(string root, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start git.");
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException("git rev-parse failed.");
        return output.Trim();
    }
}
