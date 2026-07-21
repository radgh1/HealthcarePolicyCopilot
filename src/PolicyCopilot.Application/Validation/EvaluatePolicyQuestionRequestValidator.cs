using FluentValidation;
using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Application.Validation;

public sealed class EvaluatePolicyQuestionRequestValidator : AbstractValidator<EvaluatePolicyQuestionRequest>
{
    public EvaluatePolicyQuestionRequestValidator()
    {
        RuleFor(x => x.Question)
            .NotEmpty()
            .MaximumLength(2000);

        RuleFor(x => x.UserId)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(x => x.CorrelationId)
            .NotEmpty()
            .MaximumLength(100);
    }
}
