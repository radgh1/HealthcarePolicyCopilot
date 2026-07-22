using System.Collections.Concurrent;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class InMemoryQuestionResultRepository : IQuestionResultRepository
{
    private readonly ConcurrentDictionary<Guid, EvaluatePolicyQuestionResult> _results = new();

    public Task SaveAsync(EvaluatePolicyQuestionResult result, CancellationToken cancellationToken)
    {
        _results[result.Question.Id] = result;
        return Task.CompletedTask;
    }

    public Task<EvaluatePolicyQuestionResult?> GetByQuestionIdAsync(Guid questionId, CancellationToken cancellationToken)
    {
        _results.TryGetValue(questionId, out var result);
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<EvaluatePolicyQuestionResult>> ListAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<EvaluatePolicyQuestionResult> results = _results.Values
            .OrderByDescending(x => x.Question.SubmittedAt).ToList();
        return Task.FromResult(results);
    }
}
