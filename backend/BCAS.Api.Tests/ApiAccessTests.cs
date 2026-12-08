using System.Reflection;
using BCAS.Api.Controllers;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace BCAS.Api.Tests;

/// <summary>Who may reach the API, checked over every controller so a new one cannot slip through unnoticed.</summary>
public class ApiAccessTests
{
    private static IEnumerable<(Type Controller, MethodInfo Action)> Actions() =>
        from controller in typeof(AuthController).Assembly.GetTypes()
        where typeof(ControllerBase).IsAssignableFrom(controller) && !controller.IsAbstract
        from action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        where action.GetCustomAttributes<HttpMethodAttribute>(true).Any()
        select (controller, action);

    [Fact]
    public void Only_these_actions_are_open_without_signing_in()
    {
        var open = Actions()
            .Where(a => a.Action.GetCustomAttribute<AllowAnonymousAttribute>() is not null || a.Controller.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
            .Select(a => $"{a.Controller.Name}.{a.Action.Name}")
            .OrderBy(name => name, StringComparer.Ordinal);

        Assert.Equal(
            new[]
            {
                "AcademicCatalogController.Get",
                "AuthController.ForgotPassword",
                "AuthController.Login",
                "AuthController.Logout",
                "AuthController.Register",
                "AuthController.ResetPassword",
                "AuthController.VerifySignInCode",
            },
            open);
    }

    [Fact]
    public void Every_other_action_states_who_may_use_it()
    {
        var silent = Actions()
            .Where(a => a.Action.GetCustomAttribute<AllowAnonymousAttribute>() is null && a.Controller.GetCustomAttribute<AllowAnonymousAttribute>() is null)
            .Where(a => !a.Controller.GetCustomAttributes<AuthorizeAttribute>(true).Any() && !a.Action.GetCustomAttributes<AuthorizeAttribute>(true).Any())
            .Select(a => $"{a.Controller.Name}.{a.Action.Name}");

        Assert.Empty(silent);
    }

    [Fact]
    public void Only_the_Admin_sets_an_application_status_by_hand()
    {
        var action = typeof(AdminApplicationsController).GetMethod(nameof(AdminApplicationsController.UpdateStatus))!;

        Assert.Equal("Admin", action.GetCustomAttribute<AuthorizeAttribute>()?.Roles);
    }

    [Theory]
    [InlineData("https://bcas.example", "bcas.example", true)]
    [InlineData("http://bcas.example", "bcas.example", true)]
    [InlineData("https://neighbour.example", "bcas.example", false)]
    [InlineData("https://bcas.example.attacker.test", "bcas.example", false)]
    [InlineData("null", "bcas.example", false)]
    [InlineData("https://portal.school.test", "api.school.test", true)]
    [InlineData("http://localhost:5173", "localhost:7100", false)]
    public void A_change_is_accepted_only_from_this_site_or_a_trusted_one(string origin, string host, bool allowed) =>
        Assert.Equal(allowed, SameOriginMiddleware.IsAllowed(origin, host, new[] { "https://portal.school.test", "" }, isDevelopment: false));

    [Fact]
    public void A_developer_machine_may_use_another_local_port() =>
        Assert.True(SameOriginMiddleware.IsAllowed("http://localhost:5173", "localhost:7100", Array.Empty<string>(), isDevelopment: true));
}
