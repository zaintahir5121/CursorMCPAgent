using System.Text.Json.Serialization;

namespace SalesBasic.Core.Models;

/// <summary>Piper-style primary goals the AI SDR can pursue in-chat.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SdrGoal
{
    Engage,
    Qualify,
    Recommend,
    BookMeeting,
    LiveHandoff,
    Nurture,
    Deflect,
    ClosedWonPath
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum QualificationStatus
{
    Unknown,
    Gathering,
    Qualified,
    Nurture,
    Disqualified
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VisitorSegment
{
    Unknown,
    EnterpriseBuyer,
    MidMarketBuyer,
    PmoBuyer,
    ExistingCustomer,
    StudentOrResearch,
    JobSeeker,
    Partner,
    TargetAccountVip
}

public sealed class IcpRubric
{
    public int MinFitScore { get; set; } = 60;
    public IReadOnlyList<string> AllowedCompanySizes { get; set; } = ["Mid-market", "Enterprise"];
    public IReadOnlyList<string> DisqualifyKeywords { get; set; } =
        ["student", "homework", "internship", "job opening", "looking for a job", "resume", "career page"];
    public IReadOnlyList<string> NurtureKeywords { get; set; } =
        ["just browsing", "researching", "maybe later", "next year", "curious"];
    public IReadOnlyList<string> BuyerRoles { get; set; } =
        ["cio", "vp", "director", "head of", "pmo", "sales ops", "revops", "it manager", "procurement"];
}

public sealed class QualificationResult
{
    public QualificationStatus Status { get; set; } = QualificationStatus.Unknown;
    public VisitorSegment Segment { get; set; } = VisitorSegment.Unknown;
    public int Score { get; set; }
    public string Reason { get; set; } = string.Empty;
    public IReadOnlyList<string> MatchedCriteria { get; set; } = [];
    public SdrGoal RecommendedGoal { get; set; } = SdrGoal.Engage;
}

public sealed class AccountGuide
{
    public string Id { get; set; } = string.Empty;
    public string Segment { get; set; } = string.Empty;
    public string Greeting { get; set; } = string.Empty;
    public string ValueProp { get; set; } = string.Empty;
    public IReadOnlyList<string> TalkingPoints { get; set; } = [];
    public IReadOnlyList<string> Objections { get; set; } = [];
    public string Cta { get; set; } = "Book a meeting";
}

public sealed class TargetAccount
{
    public string Company { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string Tier { get; set; } = "Named";
    public string Owner { get; set; } = "AE Team";
    public string SlackChannel { get; set; } = "#sales-inbound";
    public string GuideId { get; set; } = "enterprise-buyer";
}

public sealed class MeetingSlot
{
    public string Id { get; set; } = string.Empty;
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public string Label { get; set; } = string.Empty;
    public string Owner { get; set; } = "Sales Team";
}

public sealed class BookedMeeting
{
    public string MeetingId { get; set; } = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
    public string SlotId { get; set; } = string.Empty;
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public string Owner { get; set; } = "Sales Team";
    public string CalendarUrl { get; set; } = string.Empty;
    public string Status { get; set; } = "Booked";
}

public sealed class SlackBriefing
{
    public string Channel { get; set; } = "#sales-inbound";
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool VipAlert { get; set; }
}
