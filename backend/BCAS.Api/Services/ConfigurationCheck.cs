using BCAS.Api.Models;

namespace BCAS.Api.Services;

/// <summary>
/// The host settings that break something when they are missing. Reports names and what stops working, never values.
/// </summary>
public static class ConfigurationCheck
{
    public static IReadOnlyList<string> Problems(IConfiguration configuration, bool isDevelopment)
    {
        var problems = new List<string>();

        if (Missing(configuration.GetConnectionString("BcasDb")))
        {
            problems.Add("The database connection (ConnectionStrings__BcasDb) isn't set: nothing can be loaded or saved.");
        }

        var key = configuration["Jwt:SigningKey"];
        if (Missing(key) || key!.Length < 32)
        {
            problems.Add("The sign-in key (Jwt__SigningKey) is missing or shorter than 32 characters: the site cannot keep people signed in safely.");
        }

        if (!isDevelopment && Missing(configuration["Frontend:BaseUrl"]))
        {
            problems.Add("The site address (Frontend__BaseUrl) isn't set: password reset emails are not sent.");
        }

        var smtp = new SmtpOptions();
        configuration.GetSection(SmtpOptions.SectionName).Bind(smtp);
        if (smtp.Problems().Count > 0)
        {
            problems.Add("Email isn't set up (" + string.Join(" ", smtp.Problems()) + ") Sign-in codes, reminders and reset links will not arrive.");
        }

        if (!TwoStepSignInService.CodeEnforced(configuration))
        {
            problems.Add("The emailed sign-in code is switched off (Security__SignInCode=false). Remove that setting once email works.");
        }

        return problems;
    }

    private static bool Missing(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.StartsWith("REPLACE_WITH", StringComparison.OrdinalIgnoreCase);
}
