using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace PolicyCopilot.Api.Swagger;

public sealed class RequestExamplesOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (operation.RequestBody is null) return;
        var path = context.ApiDescription.RelativePath?.TrimEnd('/');
        var content = operation.RequestBody.Content.Values.FirstOrDefault();
        if (content is null) return;

        if (path == "api/documents")
        {
            content.Schema = DocumentUploadSchema();
            content.Example = null;
            return;
        }

        content.Example = path switch
        {
            "api/questions" => new OpenApiObject
            {
                ["question"] = new OpenApiString("Does this policy require conservative treatment before an MRI can be authorized?"),
                ["userId"] = new OpenApiString("demo-user"),
                ["correlationId"] = new OpenApiNull(),
                ["jurisdiction"] = new OpenApiString("GA"),
                ["planType"] = new OpenApiString("Commercial")
            },
            var value when value?.EndsWith("/approve", StringComparison.Ordinal) == true => ReviewExample("Approved after manual policy review."),
            var value when value?.EndsWith("/reject", StringComparison.Ordinal) == true => ReviewExample("Rejected after manual policy review."),
            _ => null
        };
    }

    private static OpenApiSchema DocumentUploadSchema() => new()
    {
        Type = "object",
        Required = new HashSet<string> { "file", "title" },
        Properties = new Dictionary<string, OpenApiSchema>
        {
            ["file"] = new() { Type = "string", Format = "binary", Description = "A non-empty plain-text (.txt) policy file." },
            ["title"] = new() { Type = "string", Example = new OpenApiString("MRI Medical Necessity Policy") },
            ["jurisdiction"] = new() { Type = "string", Example = new OpenApiString("GA") },
            ["planType"] = new() { Type = "string", Example = new OpenApiString("Commercial") },
            ["effectiveDate"] = new() { Type = "string", Format = "date", Nullable = true, Example = new OpenApiString("2026-01-01") },
            ["expirationDate"] = new() { Type = "string", Format = "date", Nullable = true, Example = new OpenApiString("2027-12-31") }
        }
    };

    private static OpenApiObject ReviewExample(string comments) => new()
    {
        ["reviewerId"] = new OpenApiString("reviewer-123"),
        ["reviewerRole"] = new OpenApiString("Reviewer"),
        ["comments"] = new OpenApiString(comments),
        ["correlationId"] = new OpenApiString("demo-correlation-id")
    };
}
