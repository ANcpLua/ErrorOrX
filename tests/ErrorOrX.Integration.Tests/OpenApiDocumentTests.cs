using System.Text.Json;

namespace ErrorOrX.Integration.Tests;

/// <summary>
///     ApiExplorer sees no parameters on a generated endpoint, because it is a <see cref="RequestDelegate" />; the
///     operation transformer that <c>AddErrorOrOpenApi()</c> registers describes them from the handler's binding. These
///     tests read the document the app serves: the members of an <c>[AsParameters]</c> type are parameters as ASP.NET
///     Core's minimal APIs describe them, and an <see cref="IFormFile" /> is a binary property of the multipart schema.
/// </summary>
public sealed class OpenApiDocumentTests : IntegrationTestBase
{
    public OpenApiDocumentTests(IntegrationTestAppFactory factory)
        : base(factory)
    {
    }

    private async Task<JsonElement> GetOperationAsync(string path, string method)
    {
        var json = await Client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("paths").GetProperty(path).GetProperty(method).Clone();
    }

    [Fact]
    public async Task AsParameters_Members_Are_Operation_Parameters()
    {
        var operation = await GetOperationAsync("/parity/openapi/folders/{folderId}/documents", "get");

        var parameters = operation.GetProperty("parameters").EnumerateArray()
            .Select(static p => (
                Name: p.GetProperty("name").GetString(),
                In: p.GetProperty("in").GetString(),
                Required: p.TryGetProperty("required", out var required) && required.GetBoolean(),
                Type: p.GetProperty("schema").GetProperty("type").GetString(),
                Format: p.GetProperty("schema").TryGetProperty("format", out var format) ? format.GetString() : null))
            .ToList();

        // Constructor parameters, then the settable property; the property's initializer is no default.
        parameters.Should().Equal(
            ("folderId", "path", true, "integer", "int32"),
            ("PageSize", "query", false, "integer", "int32"),
            ("Cursor", "query", false, "string", null),
            ("X-Tenant", "header", true, "string", null));
    }

    [Fact]
    public async Task FormFile_Is_A_Required_Binary_Property_Of_The_Multipart_Schema()
    {
        var operation = await GetOperationAsync("/parity/openapi/upload", "post");

        var requestBody = operation.GetProperty("requestBody");
        requestBody.GetProperty("required").GetBoolean().Should().BeTrue();

        var content = requestBody.GetProperty("content");
        content.EnumerateObject().Select(static c => c.Name).Should().Equal("multipart/form-data");

        var schema = content.GetProperty("multipart/form-data").GetProperty("schema");
        schema.GetProperty("type").GetString().Should().Be("object");
        schema.GetProperty("required").EnumerateArray().Select(static r => r.GetString()).Should().Equal("file");

        var properties = schema.GetProperty("properties");
        properties.EnumerateObject().Select(static p => p.Name).Should().Equal("file");
        properties.GetProperty("file").GetProperty("type").GetString().Should().Be("string");
        properties.GetProperty("file").GetProperty("format").GetString().Should().Be("binary");
    }
}
