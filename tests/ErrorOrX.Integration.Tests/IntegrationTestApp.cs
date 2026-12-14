using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using ErrorOr.Generated;

namespace ErrorOrX.Integration.Tests;

public sealed class IntegrationTestApp
{
    public static void Configure(WebApplication app)
    {
        app.MapErrorOrEndpoints();
        app.MapOpenApi();
        app.UseAuthentication();
        app.UseAuthorization();
    }

    public static void ConfigureServices(IServiceCollection services)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(static o =>
            {
                o.LoginPath = "/login";
                o.AccessDeniedPath = "/denied";
                o.Events.OnRedirectToLogin = static context =>
                {
                    if (context.Request.Path.StartsWithSegments("/parity", StringComparison.Ordinal))
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return Task.CompletedTask;
                    }

                    context.Response.Redirect(context.RedirectUri);
                    return Task.CompletedTask;
                };
            });
        services.AddAuthorization();
        services.AddEndpointsApiExplorer();
        services.AddKeyedSingleton<IKeyedTestService>(ServiceTier.Primary, new KeyedTestService("primary"));
        services.AddSingleton<ICustomErrorService, CustomErrorService>();
        services.AddSingleton<IDeclaredErrorService, DeclaredErrorService>();

        services.AddErrorOrEndpoints();
        services.AddErrorOrOpenApi();
    }
}

public static class TestEndpoints
{
    [Get("/parity/query-required")]
    public static ErrorOr<string> QueryRequired(string q)
    {
        return q;
    }

    [Post("/parity/body-json")]
    public static ErrorOr<string> BodyJson(TestDto dto)
    {
        return dto.Name;
    }

    [Post("/parity/body-json-optional")]
    public static ErrorOr<string> BodyJsonOptional(TestDto? dto)
    {
        return dto?.Name ?? "empty";
    }

    [Post("/parity/body-struct")]
    public static ErrorOr<string> BodyStruct([FromBody] PointStruct point)
    {
        return $"{point.X},{point.Y}";
    }

    [Post("/parity/body-struct-nullable")]
    public static ErrorOr<string> BodyStructNullable([FromBody] PointStruct? point)
    {
        return point is { } p ? $"{p.X},{p.Y}" : "null";
    }

    [Post("/parity/body-allow-empty")]
    public static ErrorOr<string> BodyAllowEmpty(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] TestDto dto)
    {
        return dto?.Name ?? "allowed-empty";
    }

    [Post("/parity/as-params-body/{id}")]
    public static ErrorOr<string> AsParamsWithBody([AsParameters] AsParamsBodyRequest req)
    {
        return $"{req.Id}:{req.Body.Name}";
    }

    [Post("/parity/as-params-form")]
    public static ErrorOr<string> AsParamsWithForm([AsParameters] AsParamsFormRequest req)
    {
        return $"{req.Label}:{req.Count}";
    }

    [Get("/parity/enum-query")]
    public static ErrorOr<string> EnumQuery(
        SortOrder order = SortOrder.Asc,
        SortOrder? fallback = null,
        SortOrder[]? filters = null)
    {
        var joined = filters is { Length: > 0 } ? string.Join(",", filters) : "none";
        return $"{order}|{fallback?.ToString() ?? "null"}|{joined}";
    }

    [Get("/parity/enum-route/{order}")]
    public static ErrorOr<string> EnumRoute(SortOrder order)
    {
        return order.ToString();
    }

    [Get("/parity/enum-header")]
    public static ErrorOr<string> EnumHeader([FromHeader(Name = "X-Order")] SortOrder order = SortOrder.Asc)
    {
        return order.ToString();
    }

    [Get("/parity/route-optional/{id:int?}")]
    public static ErrorOr<string> RouteOptional(int? id)
    {
        return id?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none";
    }

    [Get("/parity/route-default/{page:int?}/{slug?}")]
    public static ErrorOr<string> RouteDefault(int page = 1, string slug = "home")
    {
        return $"{page}:{slug}";
    }

    [Get("/parity/nullable-services")]
    public static ErrorOr<string> NullableServices(
        IOptionalTestService? optional,
        [FromKeyedServices(ServiceTier.Primary)] IKeyedTestService primary,
        [FromKeyedServices(ServiceTier.Secondary)] IKeyedTestService? missingKeyed)
    {
        return $"{(optional is null ? "null" : "present")}|{primary.Tag}|{(missingKeyed is null ? "null" : missingKeyed.Tag)}";
    }

    [Post("/parity/custom-binding")]
    public static ErrorOr<string> CustomBinding(
        [FromHeader(Name = "X-Code")] CustomCode headerCode,
        [FromForm] CustomCode formCode,
        CustomCode? optionalCode = null,
        HashSet<int>? setIds = null)
    {
        var sortedIds = setIds is { Count: > 0 }
            ? string.Join(",", setIds.OrderBy(static x => x))
            : "none";
        return $"{headerCode.Value}|{formCode.Value}|{optionalCode?.Value ?? "none"}|{sortedIds}";
    }

    [Post("/parity/enum-form")]
    public static ErrorOr<string> EnumForm([FromForm] SortOrder order = SortOrder.Asc)
    {
        return order.ToString();
    }

    [Get("/parity/custom-error")]
    [ProducesError(422, "Unprocessable")]
    public static ErrorOr<string> CustomError(ICustomErrorService service, bool fail = false)
    {
        return service.Process(fail);
    }

    [Get("/parity/cross-file/{id:int}")]
    public static ErrorOr<string> CrossFileLookup(int id)
    {
        return CrossFileErrorHelpers.Lookup(id);
    }

    [Get("/parity/handler-returns-error")]
    [ReturnsError(ErrorType.NotFound, "Declared.NotFound")]
    public static ErrorOr<string> HandlerReturnsError(IDeclaredErrorService service, bool fail = false)
    {
        return service.GetNotFound(fail);
    }

    [Get("/parity/produces-error-400")]
    [ProducesError(400, "BadRequest")]
    public static ErrorOr<string> ProducesError400(IDeclaredErrorService service, bool fail = false)
    {
        return service.GetValidation(fail);
    }

    [Get("/parity/query-int")]
    public static ErrorOr<int> QueryInt(int id)
    {
        return id;
    }

    [Get("/parity/query-defaults")]
    public static ErrorOr<string> QueryDefaults(
        bool fail = false,
        int page = 1,
        string sort = "asc",
        int? limit = 50,
        [FromHeader(Name = "X-Page")] int headerPage = 7)
    {
        return $"fail={fail},page={page},sort={sort},limit={limit},headerPage={headerPage}";
    }

    [Post("/parity/form")]
    public static ErrorOr<string> FormValue([FromForm] string name)
    {
        return name;
    }

    [Get("/parity/return-t")]
    public static ErrorOr<string> ReturnT()
    {
        return "success";
    }

    [Post("/parity/return-t-post")]
    public static ErrorOr<string> ReturnTPost()
    {
        return "success";
    }

    [Post("/parity/created")]
    public static ErrorOr<Created> ReturnCreated()
    {
        return Result.Created;
    }

    [Get("/parity/auth/protected")]
    [Authorize]
    public static ErrorOr<string> Protected()
    {
        return "secure";
    }

    [Get("/parity/openapi/folders/{folderId}/documents")]
    public static ErrorOr<string> OpenApiDocuments([AsParameters] OpenApiPageQuery page)
    {
        return $"{page.FolderId}:{page.PageSize}:{page.Cursor}:{page.Tenant}";
    }

    [Post("/parity/openapi/upload")]
    public static ErrorOr<string> OpenApiUpload(IFormFile file)
    {
        return file.FileName;
    }

    [Get("/parity/sse")]
    public static ErrorOr<IAsyncEnumerable<SseItem<string>>> StreamEvents(bool? fail = null, CancellationToken ct = default)
    {
        if (fail is true)
            return Error.NotFound("Stream.NotFound", "Stream not found");

        return Stream(ct).ToErrorOr();

        static async IAsyncEnumerable<SseItem<string>> Stream([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return new SseItem<string>("hello", eventType: "greeting");
            yield return new SseItem<string>("world", eventType: "greeting");
        }
    }

    [Get("/parity/sse-dto")]
    public static ErrorOr<IAsyncEnumerable<TestDto>> StreamDtos(CancellationToken ct = default)
    {
        return Stream(ct).ToErrorOr();

        static async IAsyncEnumerable<TestDto> Stream([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return new TestDto("one");
            yield return new TestDto("two");
        }
    }
}

public record TestDto(string Name);

public readonly record struct PointStruct(int X, int Y);

public sealed record AsParamsBodyRequest(string Id, [FromBody] TestDto Body);

public sealed record OpenApiPageQuery(int FolderId, int PageSize = 20, string? Cursor = null)
{
    [FromHeader(Name = "X-Tenant")]
    public string Tenant { get; init; } = "";
}

public sealed record AsParamsFormRequest([FromForm] string Label, [FromForm] int Count = 1);

public enum SortOrder
{
    Asc,
    Desc
}

public enum ServiceTier
{
    Primary,
    Secondary
}

public interface IOptionalTestService
{
    string Name { get; }
}

public interface IKeyedTestService
{
    string Tag { get; }
}

public sealed class KeyedTestService(string tag) : IKeyedTestService
{
    public string Tag { get; } = tag;
}

public interface ICustomErrorService
{
    ErrorOr<string> Process(bool fail);
}

public sealed class CustomErrorService : ICustomErrorService
{
    public ErrorOr<string> Process(bool fail) =>
        fail ? Error.Custom(422, "Order.Unprocessable", "Order cannot be processed") : "ok";
}

public interface IDeclaredErrorService
{
    ErrorOr<string> GetNotFound(bool fail);
    ErrorOr<string> GetValidation(bool fail);
}

public sealed class DeclaredErrorService : IDeclaredErrorService
{
    public ErrorOr<string> GetNotFound(bool fail) =>
        fail ? Error.NotFound("Declared.NotFound", "Declared missing") : "ok";

    public ErrorOr<string> GetValidation(bool fail) =>
        fail ? Error.Validation("Field.Invalid", "Field is invalid") : "ok";
}

public readonly record struct CustomCode(string Value)
{
    public static bool TryParse(string? input, out CustomCode result)
    {
        if (input is not null && input.StartsWith("C-", StringComparison.Ordinal) && input.Length > 2)
        {
            result = new CustomCode(input);
            return true;
        }

        result = default;
        return false;
    }
}
