using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MimeKit;

namespace BCAS.Api.Services;

/// <summary>
/// Dresses a plain-text message in the school's email layout: logo, heading, the text, and a button for the
/// system's own links. Callers keep writing plain text, which is still sent for clients that show no HTML.
/// Email clients ignore most stylesheets, so the layout is tables with inline styles.
/// </summary>
public static partial class EmailLayout
{
    private const string LogoContentId = "bcas-logo@bcas";
    private const string Green = "#1b4332";
    private const string Gold = "#d9a441";
    private const string Ink = "#16211b";
    private const string Muted = "#56635b";
    private const string Line = "#e3e6e0";
    private const string Background = "#f2f4f1";
    private const string Fonts = "Arial,Helvetica,sans-serif";

    private static readonly byte[] Logo = ReadLogo();

    /// <summary>The message body: the plain text as written, and the laid-out version with the logo inside it.</summary>
    public static MimeEntity Build(string subject, string body, string? siteUrl)
    {
        var builder = new BodyBuilder { TextBody = body, HtmlBody = Html(subject, body, siteUrl) };
        var logo = builder.LinkedResources.Add("bcas-logo.png", Logo, new ContentType("image", "png"));
        logo.ContentId = LogoContentId;
        return builder.ToMessageBody();
    }

    /// <summary>
    /// Everything taken from the message is encoded, since names and announcements are typed by people.
    /// Only a link to <paramref name="siteUrl"/> standing on its own becomes a button.
    /// </summary>
    public static string Html(string subject, string body, string? siteUrl)
    {
        var content = new StringBuilder();
        foreach (var paragraph in body.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var text = paragraph.Trim();
            if (IsOwnLink(text, siteUrl))
            {
                AppendButton(content, text);
                continue;
            }

            content.Append($"<p style=\"margin:0 0 16px;font-size:16px;line-height:1.6\">{Encode(text).Replace("\n", "<br>")}</p>");

            var code = CodeSentence().Match(text);
            if (code.Success)
            {
                content.Append($"<div style=\"margin:0 0 20px;padding:14px;border:1px solid {Line};border-radius:8px;background-color:{Background};text-align:center;font-size:30px;font-weight:bold;color:{Green};letter-spacing:8px\">{code.Groups[1].Value}</div>");
            }
        }

        return $"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="color-scheme" content="light">
            <title>{Encode(subject)}</title>
            </head>
            <body style="margin:0;padding:0;background-color:{Background}">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color:{Background}">
            <tr><td align="center" style="padding:24px 12px">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width:560px;background-color:#ffffff;border:1px solid {Line};border-radius:12px;font-family:{Fonts};color:{Ink};text-align:left">
            <tr><td bgcolor="{Green}" style="background-color:{Green};border-bottom:4px solid {Gold};border-radius:11px 11px 0 0;padding:20px 24px">
            <table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr>
            <td width="56" valign="middle"><img src="cid:{LogoContentId}" width="56" height="56" alt="BCAS logo" style="display:block;border:0;border-radius:50%;background-color:#ffffff"></td>
            <td valign="middle" style="padding-left:14px;font-family:{Fonts}">
            <div style="font-size:24px;font-weight:bold;color:#ffffff;line-height:1.2">BCAS<span style="color:{Gold}">.</span></div>
            <div style="font-size:13px;color:#dbe5de;line-height:1.4">Batangas College of Arts and Sciences</div>
            </td>
            </tr></table>
            </td></tr>
            <tr><td style="padding:28px 24px 12px;overflow-wrap:break-word;word-break:break-word">
            <h1 style="margin:0 0 18px;font-size:22px;line-height:1.3;color:{Green}">{Encode(subject)}</h1>
            {content}
            </td></tr>
            <tr><td style="padding:16px 24px 20px;border-top:1px solid {Line};font-size:12px;line-height:1.5;color:{Muted}">
            This message was sent automatically by the BCAS Admission and Scholarship System.
            </td></tr>
            </table>
            </td></tr>
            </table>
            </body>
            </html>
            """;
    }

    private static bool IsOwnLink(string text, string? siteUrl) =>
        !string.IsNullOrWhiteSpace(siteUrl)
        && !text.Any(char.IsWhiteSpace)
        && text.StartsWith(siteUrl.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);

    private static void AppendButton(StringBuilder content, string link)
    {
        var href = Encode(link);
        var label = link.Contains("/reset-password", StringComparison.OrdinalIgnoreCase) ? "Choose a new password" : "Open BCAS";

        content.Append($"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:4px 0 16px\"><tr><td bgcolor=\"{Green}\" style=\"background-color:{Green};border-radius:8px\">");
        content.Append($"<a href=\"{href}\" style=\"display:inline-block;padding:14px 28px;font-family:{Fonts};font-size:16px;font-weight:bold;color:#ffffff;text-decoration:none\">{label}</a>");
        content.Append("</td></tr></table>");
        content.Append($"<p style=\"margin:0 0 16px;font-size:13px;line-height:1.5;color:{Muted}\">If the button does not work, copy this link into your browser:<br><a href=\"{href}\" style=\"color:{Green};word-break:break-all\">{href}</a></p>");
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static byte[] ReadLogo()
    {
        using var stream = typeof(EmailLayout).Assembly.GetManifestResourceStream("email-logo.png")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    [GeneratedRegex(@"\bcode is ([0-9]{4,8})\b")]
    private static partial Regex CodeSentence();
}
