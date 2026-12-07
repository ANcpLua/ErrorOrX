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
}

public record TestDto(string Name);
