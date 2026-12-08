using BCAS.Api.Constants;
using BCAS.Api.Data;
using Xunit;

namespace BCAS.Api.Tests;

public class HighlightsTests
{
    [Theory]
    [InlineData("Admin")]
    [InlineData("Evaluator")]
    [InlineData("SupportStaff")]
    [InlineData("Accounting")]
    [InlineData("AcademicHead")]
    public void Every_figure_leads_to_a_page_that_role_has(string role)
    {
        var figures = HighlightsRepository.For(role);

        Assert.NotEmpty(figures);
        Assert.All(figures, figure => Assert.True(FeatureCatalog.IsKnown(role, figure.Link), figure.Link));
    }

    [Fact]
    public void An_applicant_has_no_staff_figures() => Assert.Empty(HighlightsRepository.For("Applicant"));
}
