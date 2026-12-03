# ADR-001: Semantic Kernel provider foundation

**Status:** Accepted for supervised implementation; live inference remains disabled.

## Decision

The application continues to depend on `ILanguageModelService`. Infrastructure selects either the default deterministic implementation or a Semantic Kernel adapter. Application and domain contracts contain only provider/model attribution and token-usage provenance; no Semantic Kernel types cross that boundary.

The infrastructure project references the stable `Microsoft.SemanticKernel.Abstractions` 1.22.0 package. NuGet lists `net8.0` and `netstandard2.0` targets and an MIT license. The package is used only for `IChatCompletionService`, `ChatHistory`, `ChatMessageContent`, and generic execution settings. The selected net8.0 graph resolves `Microsoft.Bcl.AsyncInterfaces` 8.0.0, `Microsoft.Bcl.HashCode` 1.1.1, `Microsoft.Extensions.DependencyInjection.Abstractions` 8.0.1, `Microsoft.Extensions.Logging.Abstractions` 8.0.1, and `System.Diagnostics.DiagnosticSource` 8.0.1. `Microsoft.SemanticKernel.Abstractions` and these transitive packages are MIT licensed. `System.Text.Json` is pinned directly to 8.0.5 because the abstraction package requests 8.0.4; 8.0.5 is the published fix for CVE-2024-43485. The measured expanded global NuGet-cache footprint for these seven package versions is 18,719,308 bytes; the direct Semantic Kernel package accounts for 1,971,644 bytes.

The OpenAI connector package is intentionally omitted. The initial 1.82.0 trial caused .NET 8 assembly-version conflicts with Microsoft.Extensions 10 dependencies. Older stable connector graphs inspected during package selection pulled pre-release dependencies. The connector implementations therefore remain future work rather than adding preview dependencies or claiming a usable live provider. No Semantic Kernel meta-package, plugin, agent, vector-store, or execution package is added. The official Semantic Kernel chat-completion contract documents `IChatCompletionService`; the selected abstraction is exercised with an offline deterministic test double.

The final `dotnet list HealthcarePolicyCopilot.sln package --vulnerable --include-transitive` audit reported no vulnerable packages in the API or Infrastructure projects. It reported unrelated test-only transitive advisories for `System.Net.Http` 4.3.0 (GHSA-7jgj-8wvc-jh57), `System.Text.RegularExpressions` 4.3.0 (GHSA-cmhx-cq75-c4mj), and `AngleSharp` 1.2.0 (GHSA-pgww-w46g-26qg); these are outside the selected Semantic Kernel dependency graph. The initial transitive `System.Text.Json` 8.0.4 was upgraded to the published fix, 8.0.5.

## Configuration and credential handling

`LanguageModel` is validated as strongly typed infrastructure configuration. The default provider is `Deterministic`; the Semantic Kernel branch requires a connector type, HTTPS endpoint, model or deployment identifier, request and context limits, output-token limit, and a credential-source reference. Credential values are not read, loaded, logged, or stored. The host does not create an OpenAI or Azure OpenAI connector.

## Evaluation isolation

V1 and V2 evaluation providers are constructed with an explicit deterministic implementation. The configured application provider is recorded separately from the provider that executes each evaluation. Explicit test overrides remain supported and are captured separately from the production provider registration.

## Live-inference boundary

`LiveInferenceEnabled` must remain false; startup options validation rejects attempts to set it true. A normal API question with Semantic Kernel selected fails with a sanitized unavailable result because no chat-completion service is registered. Offline adapter tests inject a deterministic `IChatCompletionService` double, exercise Semantic Kernel request construction and cancellation behavior, and discard all generated text. Tests do not make network inference calls.

## Remaining work

Before actual grounded LLM responses are possible, a separately authorized change must choose a stable connector whose dependency graph is compatible with the .NET 8 host, wire an approved credential mechanism, enable live inference explicitly, map the provider-specific output-token setting, define structured answer and citation validation, define provider token-usage extraction against real connector metadata, and independently review the unchanged applicability, abstention, conflict, citation, and human-review safeguards. No final care or authorization decision may be automated.

## Package references

- NuGet package and framework metadata: <https://www.nuget.org/packages/Microsoft.SemanticKernel.Abstractions/1.22.0>
- Semantic Kernel chat-completion documentation: <https://learn.microsoft.com/en-us/semantic-kernel/concepts/ai-services/chat-completion/>
- System.Text.Json advisory and fixed version: <https://github.com/advisories/GHSA-8g4q-xg66-9fp4>
