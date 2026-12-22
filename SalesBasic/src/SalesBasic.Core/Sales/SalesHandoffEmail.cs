using System.Net;
using System.Text;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Builds the sales-agent email after a buyer shares details and picks a calendar time.
/// </summary>
public static class SalesHandoffEmail
{
    public const string DefaultInbox = "zain.abbas@aventragroup.com";

    public static string Inbox(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? DefaultInbox : configured.Trim();

    public static string Subject(ConversationSession session)
    {
        var company = string.IsNullOrWhiteSpace(session.Prospect.Company) ? "a new buyer" : session.Prospect.Company;
        var when = session.Meeting is null
            ? "meeting request"
            : session.Meeting.StartUtc.ToLocalTime().ToString("ddd d MMM, h:mm tt");
        return $"Sales Basic meeting request — {company} — {when}";
    }

    public static string Text(ConversationSession session, string transcript)
    {
        var meeting = MeetingLine(session);
        return $"""
            A buyer asked Sales Basic to connect them with the sales team.

            Name: {session.Prospect.FullName}
            Work email: {session.Prospect.Email}
            Company: {session.Prospect.Company}
            Phone: {session.Prospect.Phone ?? "not shared"}
            What they need: {session.Prospect.PainPoint ?? "not shared"}
            Chosen time: {meeting}

            Transcript:
            {transcript}
            """;
    }

    public static string Html(ConversationSession session, string transcript)
    {
        var name = Enc(session.Prospect.FullName);
        var email = Enc(session.Prospect.Email);
        var company = Enc(session.Prospect.Company);
        var phone = Enc(session.Prospect.Phone ?? "Not shared");
        var need = Enc(session.Prospect.PainPoint ?? "Not shared");
        var meeting = Enc(MeetingLine(session));
        var notes = Enc(transcript).Replace("\n", "<br>", StringComparison.Ordinal);

        var html = new StringBuilder();
        html.Append("""
            <div style="margin:0;padding:24px;background:#f4f6fb;font-family:Segoe UI,Arial,sans-serif;color:#14213d;">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:640px;margin:0 auto;background:#ffffff;border-radius:16px;overflow:hidden;border:1px solid #e4e8f4;">
                <tr>
                  <td style="padding:22px 28px;background:#1f50af;color:#ffffff;">
                    <div style="font-size:12px;letter-spacing:0.08em;text-transform:uppercase;opacity:0.86;">Aventra Group</div>
                    <div style="font-size:22px;font-weight:700;margin-top:4px;">Sales Basic meeting request</div>
                  </td>
                </tr>
                <tr>
                  <td style="padding:24px 28px 8px;font-size:15px;line-height:1.5;">
                    A buyer asked to speak with the sales team. Their details and chosen time are below.
                  </td>
                </tr>
                <tr>
                  <td style="padding:8px 28px 20px;">
                    <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="border-collapse:collapse;font-size:14px;">
            """);
        Row(html, "Name", name);
        Row(html, "Work email", email);
        Row(html, "Company", company);
        Row(html, "Phone", phone);
        Row(html, "What they need", need);
        Row(html, "Chosen time", meeting);
        html.Append("""
                    </table>
                  </td>
                </tr>
                <tr>
                  <td style="padding:0 28px 24px;">
                    <div style="font-size:12px;letter-spacing:0.06em;text-transform:uppercase;color:#5b6785;margin-bottom:8px;">Conversation</div>
                    <div style="background:#f7f8fc;border-radius:12px;padding:14px 16px;font-size:13px;line-height:1.5;color:#24324f;">
            """);
        html.Append(notes);
        html.Append("""
                    </div>
                  </td>
                </tr>
                <tr>
                  <td style="padding:14px 28px;background:#eef1fb;font-size:12px;color:#5b6785;">
                    Sent by Sales Basic for the Aventra sales team.
                  </td>
                </tr>
              </table>
            </div>
            """);
        return html.ToString();
    }

    private static void Row(StringBuilder html, string label, string value)
    {
        html.Append("<tr><td style=\"padding:8px 0;border-bottom:1px solid #eef1fb;width:140px;color:#5b6785;\">");
        html.Append(Enc(label));
        html.Append("</td><td style=\"padding:8px 0;border-bottom:1px solid #eef1fb;font-weight:600;\">");
        html.Append(value);
        html.Append("</td></tr>");
    }

    private static string MeetingLine(ConversationSession session) =>
        session.Meeting is null
            ? "Not chosen"
            : $"{session.Meeting.StartUtc.ToLocalTime():dddd d MMMM yyyy, h:mm tt} with {session.Meeting.Owner}";

    private static string Enc(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
