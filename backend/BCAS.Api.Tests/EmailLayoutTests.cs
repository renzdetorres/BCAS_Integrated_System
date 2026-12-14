using BCAS.Api.Services;
using MimeKit;

namespace BCAS.Api.Tests;

public class EmailLayoutTests
{
    private const string Site = "https://bcas.example.edu";
    private const string ResetLink = Site + "/reset-password?token=ABC123";

    private static string ResetBody(string name, string link) =>
        $"Hi {name},\n\nClick the link below to choose a new one:\n\n{link}\n\nThis link expires in 30 minutes.";

    [Fact]
    public void Text_from_people_cannot_add_its_own_markup()
    {
        var html = EmailLayout.Html("Reset", ResetBody("<img src=x>", ResetLink), Site);

        Assert.DoesNotContain("<img src=x>", html);
        Assert.Contains("&lt;img src=x&gt;", html);
    }

    [Fact]
    public void The_reset_link_becomes_a_button_and_stays_readable_under_it()
    {
        var html = EmailLayout.Html("Reset", ResetBody("Ana", ResetLink), Site);

        Assert.Contains(">Choose a new password</a>", html);
        Assert.Contains($">{ResetLink}</a>", html);
    }

    [Theory]
    [InlineData("https://evil.example.com/reset-password?token=x")]
    [InlineData("https://bcas.example.edu.evil.com/reset-password?token=x")]
    public void A_link_to_another_site_gets_no_button(string link)
    {
        var html = EmailLayout.Html("Reset", ResetBody("Ana", link), Site);

        Assert.DoesNotContain("<a ", html);
        Assert.Contains("evil", html);
    }

    [Theory]
    [InlineData("Your sign-in code is 481207. It works for 10 minutes.")]
    [InlineData("Your confirmation code is 481207. It works for 10 minutes.")]
    public void A_code_is_also_shown_large(string sentence)
    {
        var html = EmailLayout.Html("Code", $"Hi Ana,\n\n{sentence}", Site);

        Assert.Contains("letter-spacing:8px\">481207</div>", html);
    }

    [Fact]
    public void The_message_carries_the_plain_text_and_the_logo_the_layout_points_to()
    {
        var body = ResetBody("Ana", ResetLink);

        var message = new MimeMessage { Body = EmailLayout.Build("Reset", body, Site) };

        Assert.Equal(body, message.TextBody.ReplaceLineEndings("\n"));
        var logo = Assert.Single(message.BodyParts.OfType<MimePart>(), part => part.ContentType.MediaType == "image");
        Assert.Contains($"src=\"cid:{logo.ContentId}\"", message.HtmlBody);
    }
}
