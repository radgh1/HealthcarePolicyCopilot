using PolicyCopilot.Application.Interfaces;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
