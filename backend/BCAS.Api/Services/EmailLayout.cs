using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MimeKit;

namespace BCAS.Api.Services;

/// <summary>
/// Dresses a plain-text message in the school's email layout: the school's name, a heading, the text, and a button for the
/// system's own links. Callers keep writing plain text, which is still sent for clients that show no HTML.
/// Email clients ignore most stylesheets, so the layout is tables with inline styles.
/// </summary>
public static partial class EmailLayout
{
    private const string Green = "#1b4332";
    private const string Gold = "#d9a441";
    private const string Ink = "#16211b";
    private const string Muted = "#56635b";
    private const string Line = "#e3e6e0";
    private const string Background = "#f4f5f3";
    private const string Fonts = "Arial,Helvetica,sans-serif";

    /// <summary>The message body: the plain text as written, and the laid-out version.</summary>
    public static MimeEntity Build(string subject, string body, string? siteUrl)
    {
        var builder = new BodyBuilder { TextBody = body, HtmlBody = Html(subject, body, siteUrl) };
        return builder.ToMessageBody();
    }

    /// <summary>
    /// Everything taken from the message is encoded, since names and announcements are typed by people.
    /// Only a link to <paramref name="siteUrl"/> standing on its own becomes a button.
    /// </summary>
    public static string Html(string subject, string body, string? siteUrl)
    {
        var content = new StringBuilder();
        var backupLinks = new StringBuilder();
        var preview = string.Empty;
        foreach (var paragraph in body.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var text = paragraph.Trim();
            if (IsOwnLink(text, siteUrl))
            {
                AppendButton(content, text);
                AppendBackupLink(backupLinks, text);
                continue;
            }

            // What the inbox shows beside the subject: the first thing said, past the greeting.
            if (preview.Length == 0 && !text.StartsWith("Hi ", StringComparison.Ordinal))
            {
                preview = text;
            }

            content.Append($"<p style=\"margin:0 0 14px;font-size:14px;line-height:1.6\">{Encode(text).Replace("\n", "<br>")}</p>");

            var code = CodeSentence().Match(text);
            if (code.Success)
            {
                content.Append($"<div style=\"margin:4px 0 18px;padding:12px;border-radius:6px;background-color:{Background};text-align:center;font-size:24px;font-weight:bold;color:{Green};letter-spacing:8px\">{code.Groups[1].Value}</div>");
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
            <div style="display:none;max-height:0;overflow:hidden;opacity:0">{Encode(preview)}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color:{Background}">
            <tr><td align="center" style="padding:24px 12px">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width:460px;background-color:#ffffff;border:1px solid {Line};border-top:4px solid {Green};border-radius:8px;font-family:{Fonts};color:{Ink};text-align:left">
            <tr><td style="padding:18px 24px 14px;border-bottom:1px solid {Line}">
            <div style="font-size:18px;font-weight:bold;color:{Green};line-height:1.2">BCAS<span style="color:{Gold}">.</span></div>
            <div style="font-size:12px;color:{Muted};line-height:1.5">Batangas College of Arts and Sciences</div>
            </td></tr>
            <tr><td style="padding:22px 24px 8px;overflow-wrap:break-word;word-break:break-word">
            <h1 style="margin:0 0 14px;font-size:18px;line-height:1.35;color:{Ink}">{Encode(subject)}</h1>
            {content}
            </td></tr>
            {BackupRow(backupLinks)}
            </table>
            <div style="max-width:460px;padding:14px 12px 0;font-family:{Fonts};font-size:12px;line-height:1.5;color:{Muted};text-align:center">Sent automatically by the BCAS Admission and Scholarship System.</div>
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
        var label = link.Contains("/reset-password", StringComparison.OrdinalIgnoreCase) ? "Choose a new password" : "Open BCAS";

        content.Append($"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:6px 0 20px\"><tr><td bgcolor=\"{Green}\" style=\"background-color:{Green};border-radius:6px\">");
        content.Append($"<a href=\"{Encode(link)}\" style=\"display:inline-block;padding:12px 24px;font-family:{Fonts};font-size:14px;font-weight:bold;color:#ffffff;text-decoration:none\">{label}</a>");
        content.Append("</td></tr></table>");
    }

    /// <summary>The link written out, for a mail app that will not open the button. It sits under the message.</summary>
    private static void AppendBackupLink(StringBuilder links, string link)
    {
        var href = Encode(link);
        links.Append($"<p style=\"margin:0;font-size:12px;line-height:1.5;color:{Muted}\">Button not working? Copy this link into your browser:<br><a href=\"{href}\" style=\"color:{Green};word-break:break-all\">{href}</a></p>");
    }

    private static string BackupRow(StringBuilder links) =>
        links.Length == 0 ? string.Empty : $"<tr><td style=\"padding:14px 24px 18px;border-top:1px solid {Line}\">{links}</td></tr>";

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    [GeneratedRegex(@"\bcode is ([0-9]{4,8})\b")]
    private static partial Regex CodeSentence();
}
