using System.Text.RegularExpressions;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.UseCases;

public static class PolicyEvidenceRelationshipResolver
{
    private static readonly Regex Words = new(@"\b[\p{L}\p{N}-]+\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SentenceBoundaries = new(@"(?<=[.!?])\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Modification = new(
        @"\b(?<verb>supersedes?|overrides?|replaces?|modifies?|changes?|amends?)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ExplicitBaseReference = new(
        @"\bbase\s+(?:policy|rule|standard|requirement)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ConditionalRiderMention = new(
        @"\bunless\s+(?:a\s+|the\s+|this\s+|any\s+)?rider\b[^.!?]*\b(?:changes?|modifies?|replaces?|supersedes?)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ExceptionMarker = new(
        @"\b(?:exception|except|waiver|unless)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ExceptionEffect = new(
        @"\b(?:may be considered|prevents?|not required|does not apply|waiv(?:e|es|ed)|alternative)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ExclusionEffect = new(
        @"\b(?:(?:(?:is|are|was|were|remain|remains|be|been|being|will\s+be|shall\s+be|must\s+be|may\s+be|would\s+be)\s+(?:not\s+(?:eligible|covered|authorized|approved|payable|available)|ineligible|uncovered|non[- ]covered|excluded|denied|unavailable|prohibited|forbidden))|(?:does|do|did)\s+not\s+(?:qualify|meet|satisfy|support|permit|authorize)|(?:must|shall|may|will|can)\s+not\s+(?:be\s+)?(?:eligible|covered|authorized|authorize|approved|payable)|(?:coverage|authorization)\s+(?:is\s+)?(?:not\s+available|unavailable|denied)|(?:not\s+eligible|not\s+covered|not\s+authorized|not\s+approved|not\s+payable|ineligible|uncovered|non[- ]covered|excluded\s+from\s+(?:coverage|eligibility|authorization)))\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex EnrollmentScope = new(
        @"\bmembers?\b[^.!?;]{0,120}\benrolled\s+in\s+(?<option>[^.!?;]+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex EnrollmentTerm = new(
        @"\b(?:enrolled|enrollment)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ExplicitEnrollment = new(
        @"\b(?:is|are)\s+(?:currently\s+)?enrolled\s+in\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ExplicitNonEnrollment = new(
        @"\b(?:is|are)\s+(?:currently\s+)?(?:not|never)\s+enrolled\s+in\b|\b(?:isn't|aren't)\s+(?:currently\s+)?enrolled\s+in\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex UncertainEnrollment = new(
        @"\b(?:if|whether|might|may|could|possibly|potentially|uncertain|assume|assuming|hypothetical|hypothetically|would)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex EnrollmentQuestion = new(
        @"\b(?:is|are|was|were|has|have|does|do|can|could|would)\b[^.!?]{0,60}\b(?:member|patient|person)\b[^.!?]{0,60}\b(?:enrolled|enrollment)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex MemberSubject = new(
        @"\b(?:member|patient|person)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex RiderApplicabilityQuestion = new(
        @"\b(?:enrolled|enrollment|rider|applicable|applies|deadline)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex DocumentationMarker = new(
        @"\b(?:documentation|records?|submission|clinical file|materials?)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex DocumentationRequirement = new(
        @"\b(?:must|should|shall|needs? to|required to|include|submit|contain|record)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SupplementMarker = new(
        @"\b(?:in addition to|also|additional|supplements?|supplemental|furthermore)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AppliesOnly = new(
        @"\b(?:applies only to|only applies to|limited to|only when|only if)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Preservation = new(
        @"\b(?:all other|every other|remaining|other base)\b[^.!?;]*\b(?:remain|continues?|continue|unchanged|in effect)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex MemberDecision = new(
        @"\b(?:eligible|eligibility|covered|coverage|qualify|qualified|authorization|authorized|approve|deny)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> QueryNoise = new(StringComparer.Ordinal)
    {
        "a", "about", "after", "along", "also", "and", "are", "as", "at", "be", "between", "both", "by",
        "can", "compare", "compared", "comparison", "could", "describe", "difference", "differences", "differ",
        "do", "does", "for", "from", "how", "in", "is", "it", "of", "on", "or", "policy", "policies",
        "provision", "provisions", "rule", "rules", "section", "sections", "summarize", "the", "these",
        "this", "those", "through", "to", "under", "what", "when", "which", "with"
    };

    private static readonly HashSet<string> RelationshipAspects = new(StringComparer.Ordinal)
    {
        "base", "coverage", "criteria", "documentation", "eligibility", "exception", "exclusion", "policy",
        "provision", "requirement", "rider", "rule", "scope", "section", "standard"
    };

    private static readonly HashSet<string> SharedTermNoise = new(StringComparer.Ordinal)
    {
        "a", "after", "all", "also", "an", "and", "are", "as", "at", "base", "be", "by", "can", "could",
        "document", "documents", "each", "every", "for", "from", "has", "have", "in", "is", "it", "member",
        "members", "may", "medical", "must", "of", "on", "or", "other", "policy", "policies", "require", "required",
        "requirement", "requirements", "same", "service", "services", "should", "standard", "that", "the",
        "therapy", "functional", "function", "goal", "goals", "criterion", "criteria", "coverage", "clinical",
        "documentation", "record", "records",
        "their", "these", "this", "those", "to", "under", "was", "were", "which", "with"
    };

    public static bool RequestsMultiplePolicyAspects(string question)
    {
        if (Regex.IsMatch(question,
                @"\b(?:between|compare|contrast|differ|difference|differences|both|together|combined|related|as well as)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return true;

        if (!Regex.IsMatch(question, @"\band\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return false;

        return Words.Matches(question)
            .Select(match => Normalize(match.Value))
            .Where(RelationshipAspects.Contains)
            .Distinct(StringComparer.Ordinal)
            .Take(2)
            .Count() >= 2;
    }

    public static bool HasSpecificQuestionAnchors(string question) =>
        QuestionAnchors(question).Any(anchor => !RelationshipAspects.Contains(anchor));

    public static IReadOnlyList<PolicyEvidenceRelationship> FindRelationships(
        string question,
        IReadOnlyList<PolicySearchResult> candidates,
        DateOnly asOf)
    {
        var evidence = candidates
            .Where(hit => IsActive(hit.Chunk, asOf))
            .Select(CreateEvidence)
            .ToArray();
        var anchors = QuestionAnchors(question);
        if (anchors.Count == 0)
            return [];

        var relationships = new List<PolicyEvidenceRelationship>();
        for (var first = 0; first < evidence.Length; first++)
        for (var second = first + 1; second < evidence.Length; second++)
        {
            var left = evidence[first];
            var right = evidence[second];
            if (left.Hit.Chunk.PolicyDocumentId == right.Hit.Chunk.PolicyDocumentId ||
                !HaveCompatibleScope(left.Hit.Chunk, right.Hit.Chunk, asOf) ||
                !QuestionGrounded(anchors, left, right))
                continue;

            AddContradiction(left, right, asOf, relationships);
            AddDirectionalRelationships(left, right, asOf, relationships);
            AddDirectionalRelationships(right, left, asOf, relationships);
        }

        return relationships
            .DistinctBy(relationship => (
                relationship.SourceEvidenceId,
                relationship.TargetEvidenceId,
                relationship.Type,
                relationship.SourcePassageReference,
                relationship.TargetPassageReference))
            .ToArray();
    }

    public static PolicyEvidenceRelationshipSelection? SelectForQuestion(
        string question,
        IReadOnlyList<PolicySearchResult> candidates,
        DateOnly asOf,
        IReadOnlyList<PolicyEvidenceRelationship>? resolvedRelationships = null)
    {
        var asksForMemberApplicability = MemberSubject.IsMatch(question) &&
            (MemberDecision.IsMatch(question) || RiderApplicabilityQuestion.IsMatch(question));
        if (!RequestsMultiplePolicyAspects(question) && !asksForMemberApplicability)
            return null;

        var allRelationships = (resolvedRelationships ?? FindRelationships(question, candidates, asOf))
            .Where(relationship => relationship.Type != PolicyEvidenceRelationshipType.Contradicts)
            .ToArray();
        var asksForExceptions = Regex.IsMatch(question,
            @"\b(?:exception|exceptions|exclusion|exclusions|waiver|waivers)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var asksForDocumentation = Regex.IsMatch(question,
            @"\b(?:documentation|records?|supporting materials?)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var relationships = allRelationships
            .Where(relationship => relationship.Type != PolicyEvidenceRelationshipType.DefinesException || asksForExceptions)
            .Where(relationship => relationship.Type != PolicyEvidenceRelationshipType.RequiresDocumentation || asksForDocumentation)
            .ToArray();
        if (relationships.Length == 0)
            return null;

        var byId = candidates
            .Where(hit => IsActive(hit.Chunk, asOf))
            .GroupBy(hit => hit.Chunk.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var components = ConnectedComponents(relationships);
        var selected = components
            .OrderByDescending(component => CountQuestionAnchors(question, component.EvidenceIds, byId))
            .ThenByDescending(component => component.EvidenceIds.Count)
            .ThenByDescending(component => component.EvidenceIds
                .Where(byId.ContainsKey)
                .Sum(id => byId[id].Score))
            .ThenBy(component => string.Join("|", component.EvidenceIds.Order(StringComparer.Ordinal)), StringComparer.Ordinal)
            .FirstOrDefault();
        if (selected is not null && !asksForDocumentation)
        {
            var supportingDocumentation = allRelationships
                .Where(relationship => relationship.Type == PolicyEvidenceRelationshipType.RequiresDocumentation &&
                    selected.EvidenceIds.Contains(relationship.SourceEvidenceId) &&
                    selected.EvidenceIds.Contains(relationship.TargetEvidenceId));
            selected = selected with
            {
                Relationships = selected.Relationships.Concat(supportingDocumentation)
                    .DistinctBy(relationship => (
                        relationship.SourceEvidenceId,
                        relationship.TargetEvidenceId,
                        relationship.Type,
                        relationship.SourcePassageReference,
                        relationship.TargetPassageReference))
                    .OrderBy(RelationshipOrder)
                    .ThenBy(relationship => relationship.SourcePassageReference, StringComparer.Ordinal)
                    .ToArray()
            };
        }
        if (selected is null || selected.EvidenceIds.Count < 2)
            return null;

        var selectedEvidence = OrderEvidence(selected, byId);
        if (selectedEvidence.Count < 2)
            return null;

        var enrollment = AssessMemberEnrollment(question, selected.Relationships);
        var answer = ComposeAnswer(selected.Relationships, byId,
            memberNotEnrolled: enrollment == MemberEnrollmentStatus.NotEnrolled);
        if (answer.Length == 0)
            return null;

        IReadOnlyList<string> missingInformation = enrollment == MemberEnrollmentStatus.Unknown
            ? [$"The member's enrollment in {EnrollmentOptionLabel(selected.Relationships)} is not established, so rider-specific applicability cannot be determined."]
            : [];

        return new PolicyEvidenceRelationshipSelection(selectedEvidence, selected.Relationships, answer,
            missingInformation, missingInformation.Count == 0);
    }

    private static void AddContradiction(
        Evidence left,
        Evidence right,
        DateOnly asOf,
        ICollection<PolicyEvidenceRelationship> relationships)
    {
        var pair = new[]
        {
            new PolicyEvidence(left.Hit.Chunk.PolicyDocumentId.ToString(), left.Hit.Chunk.DocumentTitle, left.Text),
            new PolicyEvidence(right.Hit.Chunk.PolicyDocumentId.ToString(), right.Hit.Chunk.DocumentTitle, right.Text)
        };
        if (PolicyEvidence.FindUnresolvedConflict(pair) is null)
            return;

        relationships.Add(CreateRelationship(left, right, PolicyEvidenceRelationshipType.Contradicts,
            left.Text,
            right.Text,
            0, 0, asOf, []));
    }

    private static void AddDirectionalRelationships(
        Evidence source,
        Evidence target,
        DateOnly asOf,
        ICollection<PolicyEvidenceRelationship> relationships)
    {
        foreach (var sourcePassage in source.Passages)
        {
            var modification = Modification.Match(sourcePassage.Text);
            if (modification.Success && !ConditionalRiderMention.IsMatch(sourcePassage.Text) &&
                ReferencesTargetInContent(sourcePassage.Text, target.Text, target.Hit.Chunk.DocumentTitle))
            {
                var relatedTarget = ClosestPassage(sourcePassage.Text, target.Passages);
                if (relatedTarget is not null && SharedMeaningfulTerms(sourcePassage.Text, relatedTarget.Text).Count >= 2)
                {
                    var type = modification.Groups["verb"].Value.StartsWith("supersed", StringComparison.OrdinalIgnoreCase) ||
                               modification.Groups["verb"].Value.StartsWith("override", StringComparison.OrdinalIgnoreCase)
                        ? PolicyEvidenceRelationshipType.Supersedes
                        : PolicyEvidenceRelationshipType.Modifies;
                    var relatedSource = ModificationSupport(source, sourcePassage);
                    relationships.Add(CreateRelationship(source, target, type, relatedSource.Text,
                        relatedTarget.Text, relatedSource.Index, relatedTarget.Index, asOf,
                        [.. source.Passages.Where(passage => AppliesOnly.IsMatch(passage.Text)).Select(passage => passage.Text)]));
                }
            }

            if (ExceptionMarker.IsMatch(sourcePassage.Text) && ExceptionEffect.IsMatch(sourcePassage.Text))
            {
                var relatedTarget = ClosestPassage(sourcePassage.Text, target.Passages);
                if (relatedTarget is not null && SharedMeaningfulTerms(sourcePassage.Text, relatedTarget.Text).Count >= 2)
                {
                    var exceptionSupport = source.Passages
                        .Where(passage => passage.Index == sourcePassage.Index ||
                                          IsRelatedExclusion(passage, sourcePassage, target.Passages))
                        .OrderBy(passage => passage.Index)
                        .ToArray();
                    relationships.Add(CreateRelationship(source, target, PolicyEvidenceRelationshipType.DefinesException,
                        string.Join(" ", exceptionSupport.Select(passage => passage.Text)), relatedTarget.Text,
                        sourcePassage.Index, relatedTarget.Index, asOf,
                        exceptionSupport.Select(passage => passage.Text)));
                }
            }

            if (DocumentationMarker.IsMatch(sourcePassage.Text) && DocumentationRequirement.IsMatch(sourcePassage.Text))
            {
                var relatedTarget = ClosestPassage(sourcePassage.Text, target.Passages);
                if (relatedTarget is not null && SharedMeaningfulTerms(sourcePassage.Text, relatedTarget.Text).Count >= 2)
                {
                    relationships.Add(CreateRelationship(source, target, PolicyEvidenceRelationshipType.RequiresDocumentation,
                        sourcePassage.Text, relatedTarget.Text, sourcePassage.Index, relatedTarget.Index, asOf,
                        [sourcePassage.Text]));
                }
            }

            if (SupplementMarker.IsMatch(sourcePassage.Text))
            {
                var relatedTarget = ClosestPassage(sourcePassage.Text, target.Passages);
                if (relatedTarget is not null && SharedMeaningfulTerms(sourcePassage.Text, relatedTarget.Text).Count >= 2 &&
                    (ReferencesTargetInContent(sourcePassage.Text, target.Text, target.Hit.Chunk.DocumentTitle) ||
                     SharedServiceScope(source.Text, target.Text)))
                {
                    relationships.Add(CreateRelationship(source, target, PolicyEvidenceRelationshipType.Supplements,
                        sourcePassage.Text, relatedTarget.Text, sourcePassage.Index, relatedTarget.Index, asOf,
                        [sourcePassage.Text]));
                }
            }
        }
    }

    private static (string Text, int Index) ModificationSupport(Evidence source, Passage modification)
    {
        var support = source.Passages
            .Where(passage => passage.Index == modification.Index ||
                              AppliesOnly.IsMatch(passage.Text) ||
                              Preservation.IsMatch(passage.Text))
            .DistinctBy(passage => passage.Index)
            .OrderBy(passage => passage.Index)
            .ToArray();
        return (string.Join(" ", support.Select(passage => passage.Text)), modification.Index);
    }

    private static bool ReferencesTargetInContent(string sourcePassage, string targetText, string targetTitle)
    {
        if (NormalizeForMatch(sourcePassage).Contains(NormalizeForMatch(targetTitle), StringComparison.Ordinal))
            return true;

        var sourceNamesBase = ExplicitBaseReference.IsMatch(sourcePassage);
        var targetDescribesBase = ExplicitBaseReference.IsMatch(targetText) ||
                                  Regex.IsMatch(targetText, @"\bbase\s+(?:requirement|provision)\b",
                                      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return sourceNamesBase && targetDescribesBase;
    }

    private static Passage? ClosestPassage(string source, IReadOnlyList<Passage> targets) =>
        targets.Select(target => new { Passage = target, Shared = SharedMeaningfulTerms(source, target.Text).Count })
            .OrderByDescending(item => item.Shared)
            .ThenBy(item => item.Passage.Index)
            .Where(item => item.Shared > 0)
            .Select(item => item.Passage)
            .FirstOrDefault();

    private static PolicyEvidenceRelationship CreateRelationship(
        Evidence source,
        Evidence target,
        PolicyEvidenceRelationshipType type,
        string sourceText,
        string targetText,
        int sourcePassageIndex,
        int targetPassageIndex,
        DateOnly asOf,
        IEnumerable<string> sourceConditions)
    {
        var effectiveFrom = LaterDate(source.Hit.Chunk.EffectiveDate, target.Hit.Chunk.EffectiveDate);
        var effectiveThrough = EarlierDate(source.Hit.Chunk.ExpirationDate, target.Hit.Chunk.ExpirationDate);
        var conditions = new List<string>
        {
            $"Jurisdiction: {source.Hit.Chunk.Jurisdiction}",
            $"Plan type: {source.Hit.Chunk.PlanType}",
            $"Both documents are active on {asOf:yyyy-MM-dd}."
        };
        if (effectiveFrom is not null)
            conditions.Add($"Relationship is effective on or after {effectiveFrom:yyyy-MM-dd}.");
        if (effectiveThrough is not null)
            conditions.Add($"Relationship expires on {effectiveThrough:yyyy-MM-dd}.");
        conditions.AddRange(sourceConditions.Where(condition => !string.IsNullOrWhiteSpace(condition)));

        return new PolicyEvidenceRelationship(
            source.Hit.Chunk.Id,
            target.Hit.Chunk.Id,
            type,
            source.Hit.Chunk.Jurisdiction,
            source.Hit.Chunk.PlanType,
            effectiveFrom,
            effectiveThrough,
            conditions.Distinct(StringComparer.Ordinal).ToArray(),
            $"{source.Hit.Chunk.Id}:sentence-{sourcePassageIndex + 1}",
            sourceText,
            $"{target.Hit.Chunk.Id}:sentence-{targetPassageIndex + 1}",
            targetText);
    }

    private static IReadOnlyList<Component> ConnectedComponents(
        IReadOnlyList<PolicyEvidenceRelationship> relationships)
    {
        var adjacency = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var relation in relationships)
        {
            AddEdge(relation.SourceEvidenceId, relation.TargetEvidenceId);
            AddEdge(relation.TargetEvidenceId, relation.SourceEvidenceId);
        }

        var remaining = new HashSet<string>(adjacency.Keys, StringComparer.Ordinal);
        var components = new List<Component>();
        while (remaining.Count > 0)
        {
            var first = remaining.Order(StringComparer.Ordinal).First();
            var evidenceIds = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>();
            pending.Push(first);
            while (pending.TryPop(out var current))
            {
                if (!evidenceIds.Add(current))
                    continue;
                remaining.Remove(current);
                foreach (var next in adjacency[current])
                    if (!evidenceIds.Contains(next))
                        pending.Push(next);
            }

            var componentRelationships = relationships
                .Where(relation => evidenceIds.Contains(relation.SourceEvidenceId) &&
                                   evidenceIds.Contains(relation.TargetEvidenceId))
                .OrderBy(RelationshipOrder)
                .ThenBy(relation => relation.SourcePassageReference, StringComparer.Ordinal)
                .ToArray();
            if (evidenceIds.Count >= 2 && componentRelationships.Length > 0)
                components.Add(new(evidenceIds, componentRelationships));
        }

        return components;

        void AddEdge(string source, string target)
        {
            if (!adjacency.TryGetValue(source, out var targets))
            {
                targets = new HashSet<string>(StringComparer.Ordinal);
                adjacency.Add(source, targets);
            }
            targets.Add(target);
        }
    }

    private static IReadOnlyList<PolicySearchResult> OrderEvidence(
        Component component,
        IReadOnlyDictionary<string, PolicySearchResult> byId)
    {
        var orderedIds = new List<string>();
        foreach (var relation in component.Relationships)
        {
            Add(relation.TargetEvidenceId);
            Add(relation.SourceEvidenceId);
        }
        foreach (var hit in byId.Values.Where(hit => component.EvidenceIds.Contains(hit.Chunk.Id))
                     .OrderByDescending(hit => hit.Score)
                     .ThenBy(hit => hit.Chunk.ChunkIndex))
            Add(hit.Chunk.Id);

        return orderedIds.Where(byId.ContainsKey).Select(id => byId[id]).ToArray();

        void Add(string id)
        {
            if (component.EvidenceIds.Contains(id) && !orderedIds.Contains(id, StringComparer.Ordinal))
                orderedIds.Add(id);
        }
    }

    private static string ComposeAnswer(
        IReadOnlyList<PolicyEvidenceRelationship> relationships,
        IReadOnlyDictionary<string, PolicySearchResult> byId,
        bool memberNotEnrolled = false)
    {
        var parts = new List<string>();
        var emitted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var relation in relationships.OrderBy(RelationshipOrder))
        {
            if (!byId.TryGetValue(relation.TargetEvidenceId, out var target) ||
                !byId.TryGetValue(relation.SourceEvidenceId, out var source))
                continue;

            AddStatement(target.Chunk.Id, target.Chunk.DocumentTitle, relation.TargetSupportingText);
            if (memberNotEnrolled && HasEnrollmentCondition(relation))
            {
                AddStatement(source.Chunk.Id, source.Chunk.DocumentTitle, relation.SourceSupportingText);
                parts.Add($"The question states that the member is not enrolled in {EnrollmentOptionLabel([relation])}, " +
                    "so the rider-specific change does not apply; the base provision remains the applicable policy term.");
                continue;
            }

            var sourceText = relation.Type switch
            {
                PolicyEvidenceRelationshipType.Supersedes =>
                    $"{source.Chunk.DocumentTitle} supersedes the related base provision within its stated applicability: {relation.SourceSupportingText}",
                PolicyEvidenceRelationshipType.Modifies =>
                    $"{source.Chunk.DocumentTitle} modifies the related base provision within its stated applicability: {relation.SourceSupportingText}",
                PolicyEvidenceRelationshipType.DefinesException =>
                    $"{source.Chunk.DocumentTitle} defines a related exception: {relation.SourceSupportingText}",
                PolicyEvidenceRelationshipType.RequiresDocumentation =>
                    $"{source.Chunk.DocumentTitle} states the supporting documentation requirement: {relation.SourceSupportingText}",
                PolicyEvidenceRelationshipType.Supplements =>
                    $"{source.Chunk.DocumentTitle} supplements {target.Chunk.DocumentTitle}: {relation.SourceSupportingText}",
                _ => string.Empty
            };
            AddStatement(source.Chunk.Id, source.Chunk.DocumentTitle, sourceText);
        }

        return string.Join(" ", parts);

        void AddStatement(string evidenceId, string title, string text)
        {
            var normalized = NormalizeForMatch(text);
            var key = evidenceId + "|" + normalized;
            if (text.Length == 0 || !emitted.Add(key))
                return;
            parts.Add(text.StartsWith(title, StringComparison.Ordinal)
                ? text
                : $"{title} states: {text}");
        }
    }

    private static MemberEnrollmentStatus AssessMemberEnrollment(
        string question,
        IReadOnlyList<PolicyEvidenceRelationship> relationships)
    {
        var enrollmentRelationships = relationships.Where(HasEnrollmentCondition).ToArray();
        if (enrollmentRelationships.Length == 0 || !MemberSubject.IsMatch(question) ||
            (!MemberDecision.IsMatch(question) && !RiderApplicabilityQuestion.IsMatch(question)))
            return MemberEnrollmentStatus.NotRequested;

        var applicableOptionTerms = enrollmentRelationships
            .SelectMany(EnrollmentOptionTerms)
            .ToHashSet(StringComparer.Ordinal);
        if (applicableOptionTerms.Count == 0)
            return MemberEnrollmentStatus.Unknown;

        var enrollmentStatements = Sentences(question)
            .Where(sentence => MemberSubject.IsMatch(sentence) && EnrollmentTerm.IsMatch(sentence) &&
                               ContainsAllTerms(sentence, applicableOptionTerms))
            .ToArray();
        if (enrollmentStatements.Length == 0)
            return MemberEnrollmentStatus.Unknown;

        var statuses = new List<MemberEnrollmentStatus>();
        foreach (var statement in enrollmentStatements)
        {
            if (statement.TrimEnd().EndsWith('?') ||
                EnrollmentQuestion.IsMatch(statement) || UncertainEnrollment.IsMatch(statement))
                return MemberEnrollmentStatus.Unknown;

            if (ExplicitNonEnrollment.IsMatch(statement))
                statuses.Add(MemberEnrollmentStatus.NotEnrolled);
            else if (ExplicitEnrollment.IsMatch(statement))
                statuses.Add(MemberEnrollmentStatus.Enrolled);
            else
                return MemberEnrollmentStatus.Unknown;
        }

        return statuses.Distinct().Count() == 1 ? statuses[0] : MemberEnrollmentStatus.Unknown;
    }

    private static bool HasEnrollmentCondition(PolicyEvidenceRelationship relationship) =>
        relationship.ApplicabilityConstraints.Any(condition => EnrollmentScope.IsMatch(condition));

    private static IEnumerable<string> EnrollmentOptionTerms(PolicyEvidenceRelationship relationship) =>
        relationship.ApplicabilityConstraints
            .Select(condition => EnrollmentScope.Match(condition))
            .Where(match => match.Success)
            .SelectMany(match => Words.Matches(match.Groups["option"].Value)
                .Select(word => Normalize(word.Value))
                .Where(word => word.Length > 2 && word is not ("the" or "this" or "that" or "option" or "rider" or "plan")));

    private static bool ContainsAllTerms(string text, IReadOnlySet<string> terms)
    {
        var words = Words.Matches(text).Select(match => Normalize(match.Value)).ToHashSet(StringComparer.Ordinal);
        return terms.All(words.Contains);
    }

    private static string EnrollmentOptionLabel(IReadOnlyList<PolicyEvidenceRelationship> relationships)
    {
        var option = relationships.SelectMany(relationship => relationship.ApplicabilityConstraints)
            .Select(condition => EnrollmentScope.Match(condition))
            .FirstOrDefault(match => match.Success)?.Groups["option"].Value.Trim().TrimEnd('.', ',', ';');
        if (string.IsNullOrWhiteSpace(option))
            return "the applicable rider option";

        option = Regex.Replace(option, @"^(?:a|an|the|this)\s+", string.Empty,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return $"the {option}";
    }

    private static bool IsRelatedExclusion(Passage candidate, Passage exception, IReadOnlyList<Passage> applicableCriteria) =>
        ExclusionEffect.IsMatch(candidate.Text) &&
        (SharedExclusionScopeTerms(candidate.Text, exception.Text).Count >= 2 ||
         applicableCriteria.Any(criteria => SharedExclusionScopeTerms(candidate.Text, criteria.Text).Count >= 2));

    private static HashSet<string> SharedExclusionScopeTerms(string first, string second)
    {
        var left = ExclusionScopeTerms(first);
        left.IntersectWith(ExclusionScopeTerms(second));
        return left;
    }

    private static HashSet<string> ExclusionScopeTerms(string text) => Words.Matches(text)
        .Select(match => Normalize(match.Value))
        .Where(word => word.Length >= 4 &&
                       ((!SharedTermNoise.Contains(word) && word is not ("when" or "without")) ||
                        word is "functional" or "function" or "goal"))
        .ToHashSet(StringComparer.Ordinal);

    private enum MemberEnrollmentStatus
    {
        NotRequested,
        Enrolled,
        NotEnrolled,
        Unknown
    }

    private static int CountQuestionAnchors(
        string question,
        IReadOnlyCollection<string> evidenceIds,
        IReadOnlyDictionary<string, PolicySearchResult> byId)
    {
        var anchors = QuestionAnchors(question);
        var content = string.Join(" ", evidenceIds.Where(byId.ContainsKey)
            .Select(id => EvidenceText(byId[id].Chunk)));
        return anchors.Count(anchor => ContainsConcept(content, anchor));
    }

    private static HashSet<string> QuestionAnchors(string question) => Words.Matches(question)
        .Select(match => Normalize(match.Value))
        .Where(word => word.Length > 2 && !QueryNoise.Contains(word))
        .ToHashSet(StringComparer.Ordinal);

    private static bool QuestionGrounded(HashSet<string> anchors, Evidence first, Evidence second)
    {
        var domainAnchors = anchors.Where(anchor => !RelationshipAspects.Contains(anchor)).ToArray();
        var minimumAnchors = Regex.IsMatch(string.Join(' ', anchors),
                @"\brider\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            ? 1
            : 2;
        return domainAnchors.Length >= minimumAnchors &&
               EvidenceAnchorCount(first, domainAnchors) >= minimumAnchors &&
               EvidenceAnchorCount(second, domainAnchors) >= minimumAnchors;

        static int EvidenceAnchorCount(Evidence evidence, IReadOnlyList<string> domainAnchors) =>
            domainAnchors.Count(anchor => ContainsConcept(evidence.Text, anchor) ||
                                          ContainsConcept(evidence.Hit.Chunk.DocumentTitle, anchor));
    }

    private static bool ContainsConcept(string text, string concept) =>
        Words.Matches(text).Select(match => Normalize(match.Value))
            .Any(word => word == concept ||
                         (word.Length >= 4 && concept.Length >= 4 &&
                          (word.StartsWith(concept, StringComparison.Ordinal) ||
                           concept.StartsWith(word, StringComparison.Ordinal))));

    private static HashSet<string> SharedMeaningfulTerms(string first, string second)
    {
        var left = MeaningfulTerms(first);
        var right = MeaningfulTerms(second);
        left.IntersectWith(right);
        return left;
    }

    private static HashSet<string> MeaningfulTerms(string text) => Words.Matches(text)
        .Select(match => Normalize(match.Value))
        .Where(word => word.Length >= 4 && !SharedTermNoise.Contains(word))
        .ToHashSet(StringComparer.Ordinal);

    private static bool SharedServiceScope(string first, string second) =>
        SharedMeaningfulTerms(first, second).Count >= 2;

    private static string[] Sentences(string text) => SentenceBoundaries.Split(text)
        .Select(sentence => sentence.Trim())
        .Where(sentence => sentence.Length > 0)
        .ToArray();

    private static Evidence CreateEvidence(PolicySearchResult hit)
    {
        var text = EvidenceText(hit.Chunk);
        var passages = Sentences(text)
            .Select((sentence, index) => new Passage(sentence, index))
            .ToArray();
        return new(hit, text, passages);
    }

    private static string EvidenceText(PolicyChunk chunk) => string.Join(" ",
        chunk.Content.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(line =>
                !string.Equals(line, chunk.DocumentTitle, StringComparison.OrdinalIgnoreCase) &&
                !Regex.IsMatch(line, @"^(?:Effective Date|Expiration Date|Jurisdiction|Plan Type):",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
        .Replace('\r', ' ').Trim();

    private static bool IsActive(PolicyChunk chunk, DateOnly asOf) =>
        (chunk.EffectiveDate is null || chunk.EffectiveDate <= asOf) &&
        (chunk.ExpirationDate is null || chunk.ExpirationDate >= asOf);

    private static bool HaveCompatibleScope(PolicyChunk first, PolicyChunk second, DateOnly asOf) =>
        !string.IsNullOrWhiteSpace(first.Jurisdiction) &&
        !string.IsNullOrWhiteSpace(first.PlanType) &&
        string.Equals(first.Jurisdiction, second.Jurisdiction, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(first.PlanType, second.PlanType, StringComparison.OrdinalIgnoreCase) &&
        IsActive(first, asOf) && IsActive(second, asOf);

    private static DateOnly? LaterDate(DateOnly? first, DateOnly? second) =>
        first is null ? second : second is null ? first : first > second ? first : second;

    private static DateOnly? EarlierDate(DateOnly? first, DateOnly? second) =>
        first is null ? second : second is null ? first : first < second ? first : second;

    private static string Normalize(string word)
    {
        var normalized = word.Trim().ToLowerInvariant();
        if (normalized.Length > 5 && normalized.EndsWith("ies", StringComparison.Ordinal))
            return normalized[..^3] + "y";
        if (normalized.Length > 4 && normalized.EndsWith('s'))
            return normalized[..^1];
        return normalized;
    }

    private static string NormalizeForMatch(string text) =>
        string.Join(' ', Words.Matches(text).Select(match => Normalize(match.Value)));

    private static int RelationshipOrder(PolicyEvidenceRelationship relationship) => relationship.Type switch
    {
        PolicyEvidenceRelationshipType.Modifies => 0,
        PolicyEvidenceRelationshipType.Supersedes => 1,
        PolicyEvidenceRelationshipType.DefinesException => 2,
        PolicyEvidenceRelationshipType.RequiresDocumentation => 3,
        PolicyEvidenceRelationshipType.Supplements => 4,
        _ => 5
    };

    private sealed record Evidence(PolicySearchResult Hit, string Text, IReadOnlyList<Passage> Passages);
    private sealed record Passage(string Text, int Index);
    private sealed record Component(
        HashSet<string> EvidenceIds,
        IReadOnlyList<PolicyEvidenceRelationship> Relationships);
}
