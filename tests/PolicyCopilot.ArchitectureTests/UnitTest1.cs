using FluentAssertions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.ArchitectureTests;

public sealed class DependencyDirectionTests
{
    [Fact]
    public void DomainAndApplication_DoNotReferenceInfrastructureOrApi()
    {
        var forbidden = new[] { "PolicyCopilot.Infrastructure", "PolicyCopilot.Api" };
        typeof(PolicyDocument).Assembly.GetReferencedAssemblies().Select(x => x.Name).Should().NotIntersectWith(forbidden);
        typeof(IPolicySearchService).Assembly.GetReferencedAssemblies().Select(x => x.Name).Should().NotIntersectWith(forbidden);
        typeof(InMemoryPolicySearchService).Assembly.GetReferencedAssemblies().Select(x => x.Name)
            .Should().Contain("PolicyCopilot.Application");
    }
}
