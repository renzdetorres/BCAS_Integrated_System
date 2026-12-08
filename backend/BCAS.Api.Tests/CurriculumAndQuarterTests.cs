using BCAS.Api.Constants;
using BCAS.Api.Exceptions;
using Xunit;

namespace BCAS.Api.Tests;

public class CurriculumAndQuarterTests
{
    [Fact]
    public void A_High_School_applicant_picks_a_curriculum_from_the_list()
    {
        Assert.Equal("Science-Math", AcademicStructure.ValidateCurriculum("High School", "science-math"));
        Assert.Throws<InvalidEntranceFormException>(() => AcademicStructure.ValidateCurriculum("High School", ""));
        Assert.Throws<InvalidEntranceFormException>(() => AcademicStructure.ValidateCurriculum("High School", "Arts"));
    }

    [Theory]
    [InlineData("Elementary")]
    [InlineData("Senior High School")]
    [InlineData("College")]
    public void Other_levels_have_no_curriculum(string category) =>
        Assert.Null(AcademicStructure.ValidateCurriculum(category, "Science-Math"));

    [Fact]
    public void A_scholarship_average_comes_from_the_first_two_quarters_or_the_final_rating() =>
        Assert.Equal(new[] { "1st Quarter", "2nd Quarter", "Final rating" }, GradePeriods.Allowed);
}
