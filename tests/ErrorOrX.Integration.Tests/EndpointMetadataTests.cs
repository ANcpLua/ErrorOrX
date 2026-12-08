using System.Net.ServerSentEvents;
using System.Reflection;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace ErrorOrX.Integration.Tests;

/// <summary>
///     The generated endpoints are mapped as <see cref="RequestDelegate" />s so that Native AOT never reaches
///     <c>RequestDelegateFactory</c>. These tests pin what that design depends on: the endpoint runs the generated
///     method itself, it carries that method as metadata so ApiExplorer (and so the OpenAPI document) lists it, and its
///     explicit response metadata is complete, because no factory adds response types from the <c>Results&lt;...&gt;</c>
///     union any more.
/// </summary>
public sealed class EndpointMetadataTests : IClassFixture<IntegrationTestAppFactory>
{
    private readonly IntegrationTestAppFactory _factory;

    public EndpointMetadataTests(IntegrationTestAppFactory factory)
    {
        _factory = factory;
    }

    private IReadOnlyList<RouteEndpoint> GeneratedEndpoints()
    {
        _ = _factory.Server; // starts the host
        return
        [
            .. _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
                .OfType<RouteEndpoint>()
                .Where(static e => e.Metadata.GetMetadata<MethodInfo>()?.DeclaringType == typeof(ErrorOrEndpointMappings))
        ];
    }

    [Fact]
    public void Every_Generated_Endpoint_Runs_The_Generated_RequestDelegate()
    {
        var endpoints = GeneratedEndpoints();

        endpoints.Should().HaveCount(29);
        foreach (var endpoint in endpoints)
        {
            // A Delegate handler would be wrapped by RequestDelegateFactory; the RequestDelegate overloads keep it.
            endpoint.RequestDelegate.Should().NotBeNull();
            endpoint.RequestDelegate!.Method.Should().BeSameAs(endpoint.Metadata.GetMetadata<MethodInfo>(),
                endpoint.DisplayName);
        }
    }

    [Fact]
    public void Every_Generated_Endpoint_Is_Listed_By_ApiExplorer()
    {
        var endpoints = GeneratedEndpoints();
        var descriptions = _factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items.SelectMany(static g => g.Items)
            .ToList();

        foreach (var endpoint in endpoints)
        {
            var method = endpoint.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods.Single();
            var path = endpoint.RoutePattern.RawText!.TrimStart('/');
            descriptions.Should().ContainSingle(d => d.HttpMethod == method && d.RelativePath == path,
                $"{method} /{path} must be in the OpenAPI document");
        }
    }

    [Fact]
    public void Every_Response_Metadata_Entry_Has_A_Type()
    {
        // ApiExplorer drops an IProducesResponseTypeMetadata whose Type is null, so a body-less response is typed void.
        foreach (var endpoint in GeneratedEndpoints())
        foreach (var produces in endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>())
            produces.Type.Should().NotBeNull($"{endpoint.DisplayName} declares {produces.StatusCode}");
    }

    [Fact]
    public void Response_Types_Match_The_Results_Union()
    {
        var descriptions = _factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items.SelectMany(static g => g.Items)
            .ToList();

        var created = descriptions.Single(static d => d.RelativePath == "parity/created");
        created.SupportedResponseTypes.Should().Contain(static r => r.StatusCode == 201 && r.Type == typeof(void));

        // No validation is possible on this endpoint, so a binding failure is BadRequest<ProblemDetails>.
        var query = descriptions.Single(static d => d.RelativePath == "parity/query-required");
        query.SupportedResponseTypes.Should().Contain(static r => r.StatusCode == 400 && r.Type == typeof(ProblemDetails));

        // [AsParameters] containing [FromBody] propagates AcceptsMetadata with the unwrapped body type.
        var asParamsBody = GeneratedEndpoints().Single(static e => e.RoutePattern.RawText == "/parity/as-params-body/{id}");
        var acceptsBody = asParamsBody.Metadata.GetMetadata<IAcceptsMetadata>();
        acceptsBody.Should().NotBeNull();
        acceptsBody!.RequestType.Should().Be(typeof(TestDto));
        acceptsBody.ContentTypes.Should().Contain("application/json");

        // Plain [FromForm] endpoints accept both multipart/form-data and application/x-www-form-urlencoded.
        var formEndpoint = GeneratedEndpoints().Single(static e => e.RoutePattern.RawText == "/parity/form");
        var acceptsForm = formEndpoint.Metadata.GetMetadata<IAcceptsMetadata>();
        acceptsForm.Should().NotBeNull();
        acceptsForm!.ContentTypes.Should().Contain("multipart/form-data");
        acceptsForm.ContentTypes.Should().Contain("application/x-www-form-urlencoded");

        // [ProducesError(422, ...)] exposes 422 and 500 in OpenAPI fallback metadata.
        var customErr = descriptions.Single(static d => d.RelativePath == "parity/custom-error");
        customErr.SupportedResponseTypes.Should().Contain(static r => r.StatusCode == 422 && r.Type == typeof(ProblemDetails));
        customErr.SupportedResponseTypes.Should().Contain(static r => r.StatusCode == 500 && r.Type == typeof(ProblemDetails));

        // Cross-file error inference and handler-level [ReturnsError] expose 404 in OpenAPI metadata.
        var crossFile = descriptions.Single(static d => d.RelativePath == "parity/cross-file/{id:int}");
        crossFile.SupportedResponseTypes.Should().Contain(static r => r.StatusCode == 404 && r.Type == typeof(ProblemDetails));

        var handlerDeclared = descriptions.Single(static d => d.RelativePath == "parity/handler-returns-error");
        handlerDeclared.SupportedResponseTypes.Should().Contain(static r => r.StatusCode == 404 && r.Type == typeof(ProblemDetails));
    }

    [Fact]
    public void Sse_Endpoints_Declare_SseItem_Metadata_With_Event_Stream_Content_Type()
    {
        var endpoints = GeneratedEndpoints();
        var descriptions = _factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items.SelectMany(static g => g.Items)
            .ToList();

        AssertSseMetadata("parity/sse", typeof(SseItem<string>));
        AssertSseMetadata("parity/sse-dto", typeof(SseItem<TestDto>));

        // SSE endpoints also declare error ProblemDetails responses (e.g. 404/400/500).
        var sseDescription = descriptions.Single(static d => d.RelativePath == "parity/sse");
        sseDescription.SupportedResponseTypes.Should().Contain(static r => r.StatusCode == 404 && r.Type == typeof(ProblemDetails));
        sseDescription.SupportedResponseTypes.Should().Contain(static r => r.StatusCode == 400 && r.Type == typeof(ProblemDetails));
        sseDescription.SupportedResponseTypes.Should().Contain(static r => r.StatusCode == 500 && r.Type == typeof(ProblemDetails));

        void AssertSseMetadata(string relativePath, Type expectedType)
        {
            var route = endpoints.Single(e => e.RoutePattern.RawText!.TrimStart('/') == relativePath);
            var produces = route.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>();
            produces.Should().ContainSingle(p =>
                p.StatusCode == 200 &&
                p.Type == expectedType &&
                p.ContentTypes.Contains("text/event-stream"));

            var description = descriptions.Single(d => d.RelativePath == relativePath);
            description.SupportedResponseTypes.Should().ContainSingle(r =>
                r.StatusCode == 200 &&
                r.Type == expectedType &&
                r.ApiResponseFormats.Any(static f => f.MediaType == "text/event-stream"));
        }
    }
}
