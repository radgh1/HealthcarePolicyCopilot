using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using Microsoft.Extensions.Options;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class FakeUsageCostCalculator : IUsageCostCalculator
{
    private readonly LocalRagOptions _options;
    public FakeUsageCostCalculator(IOptions<LocalRagOptions> options) => _options = options.Value;
    public decimal EstimateCost(string modelName, int inputTokens, int outputTokens)
    {
        var inputCost = (inputTokens / 1000m) * _options.InputCostPerThousandTokens;
        var outputCost = (outputTokens / 1000m) * _options.OutputCostPerThousandTokens;
        return decimal.Round(inputCost + outputCost, 6, MidpointRounding.AwayFromZero);
    }
}
