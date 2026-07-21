using PolicyCopilot.Application.Interfaces;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class FakeUsageCostCalculator : IUsageCostCalculator
{
    public decimal EstimateCost(string modelName, int inputTokens, int outputTokens)
    {
        const decimal inputRatePerThousand = 0.001m;
        const decimal outputRatePerThousand = 0.002m;

        var inputCost = (inputTokens / 1000m) * inputRatePerThousand;
        var outputCost = (outputTokens / 1000m) * outputRatePerThousand;
        return decimal.Round(inputCost + outputCost, 6, MidpointRounding.AwayFromZero);
    }
}
