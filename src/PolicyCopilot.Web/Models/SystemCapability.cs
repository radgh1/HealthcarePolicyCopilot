namespace PolicyCopilot.Web.Models;

public enum CapabilityStatus
{
    Operational,
    LocalSimulation,
    InProgress,
    Planned
}

public sealed record CapabilityLink(string Label, string Route);

public sealed record SystemCapability(
    string Id,
    string JobRequirement,
    string ProjectCapability,
    string Description,
    CapabilityStatus Status,
    IReadOnlyList<CapabilityLink> Links,
    IReadOnlyList<string> Technologies,
    IReadOnlyList<string> Evidence);

public sealed record ArchitectureDecision(string Title, string Description);

public sealed record DemonstrationStep(int Number, string Description, CapabilityLink? Link, bool Implemented);
