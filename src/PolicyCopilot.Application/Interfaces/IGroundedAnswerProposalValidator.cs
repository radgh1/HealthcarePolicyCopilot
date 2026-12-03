using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IGroundedAnswerProposalValidator
{
    GroundedAnswerProposalValidationResult Validate(
        GroundedAnswerProposal proposal,
        GroundedAnswerValidationContext context);
}
