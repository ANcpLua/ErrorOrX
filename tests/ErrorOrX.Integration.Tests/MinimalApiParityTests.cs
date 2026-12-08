using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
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
    public async Task Body_PostAsJsonAsync_Chunked_Binds_Required_Dto()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await Client.PostAsJsonAsync("/parity/body-json", new TestDto("chunked"), ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<string>(ct);
        body.Should().Be("chunked");
    }

    [Fact]
    public async Task Body_UnknownContentLength_StreamingJson_Binds_Required_And_Optional()
    {
        var ct = TestContext.Current.CancellationToken;

        // Custom HttpContent with Transfer-Encoding: chunked so TestServer sees ContentLength == null
        // while IHttpRequestBodyDetectionFeature.CanHaveBody is true.
        using var requiredReq = new HttpRequestMessage(HttpMethod.Post, "/parity/body-json")
        {
            Content = new UnknownLengthJsonContent(new TestDto("streamed-req"))
        };
        requiredReq.Headers.TransferEncodingChunked = true;
        var requiredResp = await Client.SendAsync(requiredReq, ct);
        requiredResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await requiredResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("streamed-req");

        using var optionalReq = new HttpRequestMessage(HttpMethod.Post, "/parity/body-json-optional")
        {
            Content = new UnknownLengthJsonContent(new TestDto("streamed-opt"))
        };
        optionalReq.Headers.TransferEncodingChunked = true;
        var optionalResp = await Client.SendAsync(optionalReq, ct);
        optionalResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await optionalResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("streamed-opt");
    }

    [Fact]
    public async Task Body_Empty_Returns_400_For_Required_And_200_For_Nullable_And_AllowEmpty()
    {
        var ct = TestContext.Current.CancellationToken;

        var requiredResp = await Client.PostAsync("/parity/body-json", content: null, ct);
        requiredResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var optionalEmpty = await Client.PostAsync("/parity/body-json-optional", content: null, ct);
        optionalEmpty.StatusCode.Should().Be(HttpStatusCode.OK);
        (await optionalEmpty.Content.ReadFromJsonAsync<string>(ct)).Should().Be("empty");

        var allowEmpty = await Client.PostAsync("/parity/body-allow-empty", content: null, ct);
        allowEmpty.StatusCode.Should().Be(HttpStatusCode.OK);
        (await allowEmpty.Content.ReadFromJsonAsync<string>(ct)).Should().Be("allowed-empty");
    }

    [Fact]
    public async Task Body_ValueType_Struct_And_NullableStruct_JsonNull_Bind_Correctly()
    {
        var ct = TestContext.Current.CancellationToken;
        using var content = new UnknownLengthJsonContent(new PointStruct(3, 7));
        var response = await Client.PostAsync("/parity/body-struct", content, ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<string>(ct)).Should().Be("3,7");

        using var jsonNull = new StringContent("null", Encoding.UTF8, "application/json");
        var nullResp = await Client.PostAsync("/parity/body-struct-nullable", jsonNull, ct);
        nullResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await nullResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("null");
    }

    [Fact]
    public async Task AsParameters_With_Body_And_Form_Binds_Correctly()
    {
        var ct = TestContext.Current.CancellationToken;

        using var bodyContent = new UnknownLengthJsonContent(new TestDto("nested"));
        var bodyResp = await Client.PostAsync("/parity/as-params-body/ord-1", bodyContent, ct);
        bodyResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await bodyResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("ord-1:nested");

        using var formContent = new FormUrlEncodedContent([new KeyValuePair<string, string>("Label", "urgent")]);
        var formResp = await Client.PostAsync("/parity/as-params-form", formContent, ct);
        formResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await formResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("urgent:1");
    }

    [Fact]
    public async Task Form_Accepts_UrlEncoded_And_Multipart_And_Rejects_Json_With_415()
    {
        var ct = TestContext.Current.CancellationToken;

        using StringContent jsonContent = new("not-form", Encoding.UTF8, "application/json");
        var badResponse = await Client.PostAsync("/parity/form", jsonContent, ct);
        badResponse.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);

        using var urlEncoded = new FormUrlEncodedContent([new KeyValuePair<string, string>("name", "alice")]);
        var urlResp = await Client.PostAsync("/parity/form", urlEncoded, ct);
        urlResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await urlResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("alice");

        using var multipart = new MultipartFormDataContent();
        using var namePart = new StringContent("bob");
        multipart.Add(namePart, "name");
        var multiResp = await Client.PostAsync("/parity/form", multipart, ct);
        multiResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await multiResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("bob");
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

    [Fact]
    public async Task Enum_Query_Route_And_Header_Bind_CaseInsensitively_And_Reject_Invalid()
    {
        var ct = TestContext.Current.CancellationToken;

        var defaultResp = await Client.GetAsync("/parity/enum-query", ct);
        defaultResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await defaultResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("Asc|null|none");

        var parsedResp = await Client.GetAsync("/parity/enum-query?order=desc&fallback=ASC&filters=asc&filters=DESC", ct);
        parsedResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await parsedResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("Desc|Asc|Asc,Desc");

        var invalidQuery = await Client.GetAsync("/parity/enum-query?order=notanenum", ct);
        invalidQuery.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var routeOk = await Client.GetAsync("/parity/enum-route/desc", ct);
        routeOk.StatusCode.Should().Be(HttpStatusCode.OK);
        (await routeOk.Content.ReadFromJsonAsync<string>(ct)).Should().Be("Desc");

        var routeBad = await Client.GetAsync("/parity/enum-route/bogus", ct);
        routeBad.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var headerReq = new HttpRequestMessage(HttpMethod.Get, "/parity/enum-header");
        headerReq.Headers.Add("X-Order", "desc");
        var headerResp = await Client.SendAsync(headerReq, ct);
        headerResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await headerResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("Desc");
    }

    [Fact]
    public async Task Optional_And_Defaulted_Route_Parameters_Bind_When_Present_Or_Omitted()
    {
        var ct = TestContext.Current.CancellationToken;

        var omittedNullable = await Client.GetAsync("/parity/route-optional", ct);
        omittedNullable.StatusCode.Should().Be(HttpStatusCode.OK);
        (await omittedNullable.Content.ReadFromJsonAsync<string>(ct)).Should().Be("none");

        var presentNullable = await Client.GetAsync("/parity/route-optional/42", ct);
        presentNullable.StatusCode.Should().Be(HttpStatusCode.OK);
        (await presentNullable.Content.ReadFromJsonAsync<string>(ct)).Should().Be("42");

        var bothDefault = await Client.GetAsync("/parity/route-default", ct);
        bothDefault.StatusCode.Should().Be(HttpStatusCode.OK);
        (await bothDefault.Content.ReadFromJsonAsync<string>(ct)).Should().Be("1:home");

        var oneProvided = await Client.GetAsync("/parity/route-default/3", ct);
        oneProvided.StatusCode.Should().Be(HttpStatusCode.OK);
        (await oneProvided.Content.ReadFromJsonAsync<string>(ct)).Should().Be("3:home");

        var bothProvided = await Client.GetAsync("/parity/route-default/3/about", ct);
        bothProvided.StatusCode.Should().Be(HttpStatusCode.OK);
        (await bothProvided.Content.ReadFromJsonAsync<string>(ct)).Should().Be("3:about");
    }

    [Fact]
    public async Task Nullable_Services_And_Enum_Keyed_Services_Resolve_Without_Throwing()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await Client.GetAsync("/parity/nullable-services", ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<string>(ct)).Should().Be("null|primary|null");
    }

    [Fact]
    public async Task Custom_TryParse_Header_Form_NullableStruct_And_HashSet_Bind_Correctly()
    {
        var ct = TestContext.Current.CancellationToken;

        using var req = new HttpRequestMessage(
            HttpMethod.Post,
            "/parity/custom-binding?optionalCode=C-99&setIds=5&setIds=2&setIds=5")
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("formCode", "C-20")])
        };
        req.Headers.Add("X-Code", "C-10");

        var response = await Client.SendAsync(req, ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<string>(ct)).Should().Be("C-10|C-20|C-99|2,5");

        using var enumForm = new FormUrlEncodedContent([new KeyValuePair<string, string>("order", "desc")]);
        var enumFormResp = await Client.PostAsync("/parity/enum-form", enumForm, ct);
        enumFormResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await enumFormResp.Content.ReadFromJsonAsync<string>(ct)).Should().Be("Desc");

        using var badHeaderReq = new HttpRequestMessage(HttpMethod.Post, "/parity/custom-binding")
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("formCode", "C-20")])
        };
        badHeaderReq.Headers.Add("X-Code", "invalid");

        var badResp = await Client.SendAsync(badHeaderReq, ct);
        badResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Custom_Error_422_Returns_UnprocessableEntity_ProblemDetails()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await Client.GetAsync("/parity/custom-error?fail=true", ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(ct);
        problem.Should().NotBeNull();
        problem.Status.Should().Be(422);
        problem.Title.Should().Be("Order.Unprocessable");
    }

    [Fact]
    public async Task CrossFile_Inference_HandlerReturnsError_And_ProducesError400_Work_At_Runtime()
    {
        var ct = TestContext.Current.CancellationToken;

        var crossMissing = await Client.GetAsync("/parity/cross-file/0", ct);
        crossMissing.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var crossOk = await Client.GetAsync("/parity/cross-file/7", ct);
        crossOk.StatusCode.Should().Be(HttpStatusCode.OK);
        (await crossOk.Content.ReadFromJsonAsync<string>(ct)).Should().Be("found-7");

        var handlerDeclared = await Client.GetAsync("/parity/handler-returns-error?fail=true", ct);
        handlerDeclared.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var produces400 = await Client.GetAsync("/parity/produces-error-400?fail=true", ct);
        produces400.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed class UnknownLengthJsonContent : HttpContent
    {
        private readonly byte[] _bytes;

        public UnknownLengthJsonContent(object payload)
        {
            _bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
            Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            return stream.WriteAsync(_bytes, 0, _bytes.Length);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }
}
