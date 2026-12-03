using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.SemanticKernel;

internal sealed class StructuredGroundedAnswerProposalParser
{
    internal const int MaximumResponseBytes = 65_536;
    private const int MaximumClaims = 32;
    private const int MaximumEvidenceReferencesPerClaim = 16;
    private const int MaximumEvidenceIdCharacters = 128;
    private const int MaximumConditionsPerClaim = 16;
    private const int MaximumMissingInformationItems = 32;
    private const int MaximumConflictObservations = 16;
    private const int MaximumConflictEvidenceIds = 8;
    private const int MaximumAnswerCharacters = 8_000;
    private const int MaximumClaimCharacters = 4_000;
    private const int MaximumConditionCharacters = 1_000;
    private const int MaximumMissingInformationCharacters = 1_000;
    private const int MaximumQuotationCharacters = 1_000;
    private const int MaximumConflictSummaryCharacters = 1_000;

    private static readonly Regex StableIdentifier = new("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);
    private static readonly Regex Whitespace = new("\\s+", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> ConflictClassifications = new(StringComparer.Ordinal)
    {
        "PotentialConflict", "UnresolvedPrecedence", "ExplicitPrecedence", "Compatible"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16
    };

    internal GroundedAnswerProposal Parse(string responseJson, IReadOnlyList<PolicySearchResult> currentRequestEvidence)
    {
        if (string.IsNullOrWhiteSpace(responseJson) || Encoding.UTF8.GetByteCount(responseJson) > MaximumResponseBytes)
            throw Reject("The structured proposal is empty or exceeds the response-size limit.");

        GroundedAnswerProposal? proposal;
        try
        {
            using var document = JsonDocument.Parse(responseJson, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 16
            });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw Reject("The structured proposal root must be one JSON object.");

            RejectDuplicateOrAmbiguousProperties(document.RootElement);
            proposal = JsonSerializer.Deserialize<GroundedAnswerProposal>(document.RootElement.GetRawText(), JsonOptions);
        }
        catch (StructuredAnswerProposalRejectedException)
        {
            throw;
        }
        catch (JsonException)
        {
            throw Reject("The structured proposal is not valid JSON matching the supported contract.");
        }
        catch (NotSupportedException)
        {
            throw Reject("The structured proposal contains unsupported JSON values.");
        }

        Validate(proposal, currentRequestEvidence);
        return proposal!;
    }

    private static void RejectDuplicateOrAmbiguousProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw Reject("The structured proposal contains duplicate or ambiguous property names.");
                RejectDuplicateOrAmbiguousProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                RejectDuplicateOrAmbiguousProperties(item);
        }
    }

    private static void Validate(GroundedAnswerProposal? proposal,
        IReadOnlyList<PolicySearchResult> currentRequestEvidence)
    {
        if (proposal is null || proposal.SchemaVersion != "hcp-grounded-answer-proposal-v1")
            throw Reject("The structured proposal uses a missing or unsupported schema version.");
        if (proposal.Disposition is not ("ProposeAnswer" or "Abstain"))
            throw Reject("The structured proposal disposition is missing or unsupported.");
        if (proposal.ProposedAnswer is null || proposal.ProposedAnswer.Length > MaximumAnswerCharacters ||
            proposal.Claims is null || proposal.Claims.Count > MaximumClaims ||
            proposal.MissingInformation is null || proposal.MissingInformation.Count > MaximumMissingInformationItems ||
            proposal.ConflictObservations is null || proposal.ConflictObservations.Count > MaximumConflictObservations)
            throw Reject("The structured proposal is missing required collections or exceeds a structural limit.");

        var evidenceById = new Dictionary<string, PolicyChunk>(StringComparer.Ordinal);
        foreach (var hit in currentRequestEvidence)
        {
            if (hit is null || hit.Chunk is null || string.IsNullOrWhiteSpace(hit.Chunk.Id) ||
                hit.Chunk.Id.Length > MaximumEvidenceIdCharacters ||
                string.IsNullOrWhiteSpace(hit.Chunk.Content) || !evidenceById.TryAdd(hit.Chunk.Id, hit.Chunk))
                throw Reject("The current request evidence set is invalid or contains ambiguous chunk identifiers.");
        }

        if (proposal.Disposition == "ProposeAnswer")
        {
            if (string.IsNullOrWhiteSpace(proposal.ProposedAnswer) || proposal.Claims.Count == 0)
                throw Reject("A proposed answer must contain answer text and at least one supported factual claim.");
        }
        else if (proposal.ProposedAnswer.Length != 0 || proposal.Claims.Count != 0 || proposal.MissingInformation.Count == 0)
        {
            throw Reject("An abstention must have an empty answer, no claims, and at least one missing-information item.");
        }

        ValidateStringList(proposal.MissingInformation, MaximumMissingInformationItems,
            MaximumMissingInformationCharacters, "missing information");

        var claimIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var claim in proposal.Claims)
        {
            if (claim is null || !IsStableIdentifier(claim.ClaimId) || !claimIds.Add(claim.ClaimId) ||
                string.IsNullOrWhiteSpace(claim.Text) || claim.Text.Length > MaximumClaimCharacters ||
                claim.EvidenceReferences is null || claim.EvidenceReferences.Count is < 1 or > MaximumEvidenceReferencesPerClaim ||
                claim.ApplicablePolicyConditions is null || claim.ApplicablePolicyConditions.Count > MaximumConditionsPerClaim)
                throw Reject("A claim is missing a stable identifier, text, bounded conditions, or evidence references.");

            ValidateStringList(claim.ApplicablePolicyConditions, MaximumConditionsPerClaim,
                MaximumConditionCharacters, "applicable policy conditions");

            var referenceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var reference in claim.EvidenceReferences)
            {
                if (reference is null || string.IsNullOrWhiteSpace(reference.ChunkId) ||
                    reference.ChunkId.Length > MaximumEvidenceIdCharacters ||
                    !referenceIds.Add(reference.ChunkId) ||
                    string.IsNullOrWhiteSpace(reference.SupportingQuotation) ||
                    reference.SupportingQuotation.Length > MaximumQuotationCharacters ||
                    !evidenceById.TryGetValue(reference.ChunkId, out var chunk) ||
                    !ContainsExactQuotation(chunk.Content, reference.SupportingQuotation))
                    throw Reject("A claim references missing, out-of-scope, duplicated, or unsupported evidence.");
            }
        }

        var observationIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var observation in proposal.ConflictObservations)
        {
            if (observation is null || !IsStableIdentifier(observation.ObservationId) ||
                !observationIds.Add(observation.ObservationId) ||
                !ConflictClassifications.Contains(observation.Classification) ||
                string.IsNullOrWhiteSpace(observation.Summary) ||
                observation.Summary.Length > MaximumConflictSummaryCharacters ||
                observation.EvidenceChunkIds is null || observation.EvidenceChunkIds.Count is < 2 or > MaximumConflictEvidenceIds ||
                observation.EvidenceChunkIds.Distinct(StringComparer.Ordinal).Count() != observation.EvidenceChunkIds.Count ||
                observation.EvidenceChunkIds.Any(id => !evidenceById.ContainsKey(id)))
                throw Reject("A conflict observation is malformed or references evidence outside the current request.");
        }
    }

    private static void ValidateStringList(IReadOnlyList<string> values, int maximumCount,
        int maximumCharacters, string label)
    {
        if (values.Count > maximumCount || values.Any(value =>
                string.IsNullOrWhiteSpace(value) || value.Length > maximumCharacters))
            throw Reject($"The structured proposal contains invalid or oversized {label}.");
    }

    private static bool ContainsExactQuotation(string passage, string quotation)
    {
        var normalizedPassage = Whitespace.Replace(passage, " ").Trim();
        var normalizedQuotation = Whitespace.Replace(quotation, " ").Trim();
        return normalizedQuotation.Length > 0 &&
               normalizedPassage.Contains(normalizedQuotation, StringComparison.Ordinal);
    }

    private static bool IsStableIdentifier(string? identifier) =>
        !string.IsNullOrWhiteSpace(identifier) && StableIdentifier.IsMatch(identifier);

    private static StructuredAnswerProposalRejectedException Reject(string message) => new(message);
}

internal sealed class StructuredAnswerProposalRejectedException(string message) : Exception(message);
