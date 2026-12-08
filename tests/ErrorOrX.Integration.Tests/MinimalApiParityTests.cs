using System.Net;
using Microsoft.AspNetCore.Mvc;

namespace ErrorOrX.Integration.Tests;

public sealed class MinimalApiParityTests : IntegrationTestBase
{
    public MinimalApiParityTests(IntegrationTestAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Missing_Required_Query_Returns_400()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await Client.GetAsync("/parity/query-required", ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(ct);
        problem.Should().NotBeNull();
        problem.Status.Should().Be(400);
    }

    [Fact]
    public async Task Route_Mismatch_Returns_404()
    {
        var response = await Client.GetAsync("/parity/non-existent-route", TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Query_Parse_Failure_Returns_400()
    {
        var response = await Client.GetAsync("/parity/query-int?id=bad", TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Optional_Query_And_Header_Defaults_Apply_When_Omitted()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await Client.GetAsync("/parity/query-defaults", ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<string>(ct);
        body.Should().Be("fail=False,page=1,sort=asc,limit=50,headerPage=7");
    }

    [Fact]
    public async Task Optional_Query_And_Header_Defaults_Can_Be_Overridden()
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/parity/query-defaults?fail=true&page=3&sort=desc&limit=10");
        request.Headers.Add("X-Page", "9");

        var response = await Client.SendAsync(request, ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<string>(ct);
        body.Should().Be("fail=True,page=3,sort=desc,limit=10,headerPage=9");
    }

    [Fact]
    public async Task Optional_Query_With_Default_Still_Returns_400_On_Invalid_Format()
    {
        var response = await Client.GetAsync("/parity/query-defaults?fail=notabool", TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Body_Wrong_ContentType_Returns_415()
    {
        using StringContent content = new("not-json", Encoding.UTF8, "text/plain");
        var response = await Client.PostAsync("/parity/body-json", content, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Form_Wrong_ContentType_Returns_415()
    {
        using StringContent content = new("not-form", Encoding.UTF8, "application/json");
        var response = await Client.PostAsync("/parity/form", content, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Returning_T_From_GET_Returns_200()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await Client.GetAsync("/parity/return-t", ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = await response.Content.ReadAsStringAsync(ct);
        content.Should().Be("\"success\"");
    }

    [Fact]
    public async Task Returning_T_From_POST_Returns_200()
    {
        var response = await Client.PostAsync("/parity/return-t-post", content: null, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Explicit_Created_TypedResult_Returns_201()
    {
        var response = await Client.PostAsync("/parity/created", content: null, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Cookie_Auth_Known_API_Endpoint_Returns_401_No_Redirect()
    {
        var response = await Client.GetAsync("/parity/auth/protected", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.RequestMessage!.RequestUri!.AbsolutePath.Should().Be("/parity/auth/protected");
    }

    [Fact]
    public async Task Sse_Endpoint_Streams_SseItems_With_EventStream_ContentType()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await Client.GetAsync("/parity/sse", ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("text/event-stream");

        var body = await response.Content.ReadAsStringAsync(ct);
        body.Should().Contain("event: greeting");
        body.Should().Contain("data: hello");
        body.Should().Contain("data: world");
    }

    [Fact]
    public async Task Sse_Endpoint_Error_Returns_ProblemDetails()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await Client.GetAsync("/parity/sse?fail=true", ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(ct);
        problem.Should().NotBeNull();
        problem.Status.Should().Be(404);
    }

    [Fact]
    public async Task Sse_Plain_AsyncEnumerable_Streams_Json_Data_Frames()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await Client.GetAsync("/parity/sse-dto", ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("text/event-stream");

        var body = await response.Content.ReadAsStringAsync(ct);
        body.Should().Contain("\"one\"");
        body.Should().Contain("\"two\"");
    }
}
