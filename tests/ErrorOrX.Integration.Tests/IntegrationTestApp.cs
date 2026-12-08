using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ErrorOrX.Integration.Tests;

public sealed class IntegrationTestApp
{
    public static void Configure(WebApplication app)
    {
        app.MapErrorOrEndpoints();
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

        services.AddErrorOrEndpoints();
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
