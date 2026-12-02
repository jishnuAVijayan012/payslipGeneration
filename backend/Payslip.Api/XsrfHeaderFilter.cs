using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Payslip.Api;

/// <summary>Adds the optional X-XSRF-TOKEN header to every non-GET operation so "Try it out" can pass the double-submit check.</summary>
public sealed class XsrfHeaderFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var method = context.ApiDescription.HttpMethod;
        if (string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase) || string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase)) return;
        operation.Parameters ??= new List<IOpenApiParameter>();
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "X-XSRF-TOKEN",
            In = ParameterLocation.Header,
            Required = false,
            Description = "Value returned by GET /api/auth/csrf (must equal the XSRF-TOKEN cookie).",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String }
        });
    }
}
