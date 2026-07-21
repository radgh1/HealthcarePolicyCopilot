namespace PolicyCopilot.Application.Interfaces;

public interface ITelemetryRedactor
{
    string Redact(string input);
}
