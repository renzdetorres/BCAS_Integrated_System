using System.Text.RegularExpressions;
using BCAS.Api.Data;
using BCAS.Api.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCAS.Api.Tests;

public class MigrationAndSetupTests
{
    [Fact]
    public void Migrations_are_numbered_uniquely_and_not_empty()
    {
        var migrations = MigrationRunner.Load();

        Assert.NotEmpty(migrations);
        Assert.All(migrations, m => Assert.Matches(@"^\d{4}_[a-z0-9_]+\.sql$", m.Name));
        Assert.Equal(migrations.Count, migrations.Select(m => m.Name[..4]).Distinct().Count());
        Assert.All(migrations, m => Assert.NotEmpty(MigrationRunner.Batches(m.Sql)));
    }

    [Fact]
    public void A_script_is_split_at_GO_lines_only()
    {
        var batches = MigrationRunner.Batches("SELECT 'GO ahead';\nGO\nSELECT 2;\n  go  \n");

        Assert.Equal(2, batches.Count);
        Assert.Contains("GO ahead", batches[0]);
    }

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    [Fact]
    public void Missing_settings_are_named_without_their_values()
    {
        var problems = ConfigurationCheck.Problems(Config(("Jwt:SigningKey", "too-short-secret")), isDevelopment: false);

        Assert.Contains(problems, p => p.Contains("ConnectionStrings__BcasDb"));
        Assert.Contains(problems, p => p.Contains("Jwt__SigningKey"));
        Assert.Contains(problems, p => p.Contains("Frontend__BaseUrl"));
        Assert.DoesNotContain(problems, p => p.Contains("too-short-secret"));
    }

    [Fact]
    public void A_complete_configuration_reports_nothing()
    {
        var problems = ConfigurationCheck.Problems(Config(
            ("ConnectionStrings:BcasDb", "Server=x;Database=y"),
            ("Jwt:SigningKey", new string('k', 40)),
            ("Frontend:BaseUrl", "https://example.edu"),
            ("Smtp:Host", "smtp.example.edu"),
            ("Smtp:Username", "mailer@example.edu"),
            ("Smtp:Password", "app-password"),
            ("Smtp:FromAddress", "mailer@school.test")), isDevelopment: false);

        Assert.Empty(problems);
    }
}
