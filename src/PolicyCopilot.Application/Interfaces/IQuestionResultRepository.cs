using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IQuestionResultRepository
{
    Task SaveAsync(EvaluatePolicyQuestionResult result, CancellationToken cancellationToken);

    Task<EvaluatePolicyQuestionResult?> GetByQuestionIdAsync(Guid questionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<EvaluatePolicyQuestionResult>> ListAsync(CancellationToken cancellationToken);
}
