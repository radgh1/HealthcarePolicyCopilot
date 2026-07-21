namespace PolicyCopilot.Application.Interfaces;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
