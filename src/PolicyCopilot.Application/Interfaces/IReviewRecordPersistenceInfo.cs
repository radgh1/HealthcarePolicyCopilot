namespace PolicyCopilot.Application.Interfaces;

/// <summary>Describes whether created review records survive an application process restart.</summary>
public interface IReviewRecordPersistenceInfo
{
    string PersistenceDescription { get; }
}
