namespace PolicyCopilot.Application.Interfaces;

public interface IUsageCostCalculator
{
    decimal EstimateCost(string modelName, int inputTokens, int outputTokens);
}
