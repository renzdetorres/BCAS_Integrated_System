using BCAS.Api.Constants;
using BCAS.Api.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace BCAS.Api.Tests;

public class StaffAnnouncementsTests
{
    [Theory]
    [InlineData("Applicant")]
    [InlineData("Evaluator")]
    [InlineData("SupportStaff")]
    [InlineData("Accounting")]
    public void The_role_can_read_announcements(string role)
    {
        var attribute = (AuthorizeAttribute)typeof(AnnouncementsController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Single();

        Assert.Contains(role, attribute.Roles!.Split(','));
        Assert.Equal("/announcements", FeatureCatalog.FindByApiPath(role, new PathString("/api/announcements"))?.Key);
    }
}
