using System.Text.Json;

namespace PolicyCopilot.Infrastructure.SemanticKernel;

internal static class GroundedAnswerProposalJsonSchema
{
    private const string Json = """
        {
          "type": "object",
          "properties": {
            "schemaVersion": { "type": "string", "enum": ["hcp-grounded-answer-proposal-v1"] },
            "disposition": { "type": "string", "enum": ["ProposeAnswer", "Abstain"] },
            "proposedAnswer": { "type": "string" },
            "claims": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "claimId": { "type": "string" },
                  "text": { "type": "string" },
                  "evidenceReferences": {
                    "type": "array",
                    "items": {
                      "type": "object",
                      "properties": {
                        "chunkId": { "type": "string" },
                        "supportingQuotation": { "type": "string" }
                      },
                      "required": ["chunkId", "supportingQuotation"],
                      "additionalProperties": false
                    }
                  },
                  "applicablePolicyConditions": { "type": "array", "items": { "type": "string" } }
                },
                "required": ["claimId", "text", "evidenceReferences", "applicablePolicyConditions"],
                "additionalProperties": false
              }
            },
            "missingInformation": { "type": "array", "items": { "type": "string" } },
            "conflictObservations": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "observationId": { "type": "string" },
                  "classification": { "type": "string", "enum": ["PotentialConflict", "UnresolvedPrecedence", "ExplicitPrecedence", "Compatible"] },
                  "evidenceChunkIds": { "type": "array", "items": { "type": "string" } },
                  "summary": { "type": "string" }
                },
                "required": ["observationId", "classification", "evidenceChunkIds", "summary"],
                "additionalProperties": false
              }
            }
          },
          "required": ["schemaVersion", "disposition", "proposedAnswer", "claims", "missingInformation", "conflictObservations"],
          "additionalProperties": false
        }
        """;

    internal static JsonElement Value { get; } = JsonDocument.Parse(Json).RootElement.Clone();
}
