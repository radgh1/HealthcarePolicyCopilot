using System.Text.RegularExpressions;
using PolicyCopilot.Application.Interfaces;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed partial class DefaultTelemetryRedactor : ITelemetryRedactor
{
    public string Redact(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        return SensitivePattern().Replace(input, "[REDACTED]");
    }

    [GeneratedRegex("\\b\\d{3}[- ]?\\d{2}[- ]?\\d{4}\\b|\\b[A-Z]{2}\\d{6,}\\b", RegexOptions.Compiled)]
    private static partial Regex SensitivePattern();
}
