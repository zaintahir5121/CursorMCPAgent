using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Core.Sales;
using SalesBasic.Infrastructure.Knowledge;

namespace SalesBasic.Infrastructure.Sdr;

public sealed class FileIcpQualifier : IIcpQualifier
{
    private readonly IcpRubric _rubric;

    public FileIcpQualifier(IOptions<SalesBasicOptions> options, ILogger<FileIcpQualifier> logger)
    {
        var root = FileKnowledgeSearch.ResolveDataRoot(options.Value.DataPath);
        var path = Path.Combine(root, "sdr", "icp.json");
        _rubric = File.Exists(path)
            ? JsonSerializer.Deserialize<IcpRubric>(File.ReadAllText(path), JsonOpts) ?? new IcpRubric()
            : new IcpRubric();
        logger.LogInformation("ICP rubric loaded (min score {Min})", _rubric.MinFitScore);
    }

    public QualificationResult Evaluate(ProspectProfile prospect, string latestMessage)
    {
        var text = $"{latestMessage} {prospect.PainPoint} {prospect.Role}".ToLowerInvariant();
        var matched = new List<string>();

        if (_rubric.DisqualifyKeywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase)))
        {
            var seg = text.Contains("job") || text.Contains("hiring") || text.Contains("resume") || text.Contains("career")
                ? VisitorSegment.JobSeeker
                : VisitorSegment.StudentOrResearch;
            return new QualificationResult
            {
                Status = QualificationStatus.Disqualified,
                Segment = seg,
                Score = Math.Min(prospect.FitScore, 25),
                Reason = "Non-ICP visitor detected (student / job seeker / research-only).",
                MatchedCriteria = ["deflection"],
                RecommendedGoal = SdrGoal.Deflect
            };
        }

        if (prospect.IsVipTargetAccount)
        {
            matched.Add("named-account");
            return new QualificationResult
            {
                Status = QualificationStatus.Qualified,
                Segment = VisitorSegment.TargetAccountVip,
                Score = Math.Max(prospect.FitScore, 90),
                Reason = "VIP target account matched — prioritize meeting + Slack AE alert.",
                MatchedCriteria = matched,
                RecommendedGoal = SdrGoal.BookMeeting
            };
        }

        if (prospect.EmployeeCount is >= QualifyLead.MinimumEmployees && !string.IsNullOrWhiteSpace(prospect.Company))
        {
            matched.Add("company-size-500");
            return new QualificationResult
            {
                Status = QualificationStatus.Qualified,
                Segment = InferBuyerSegment(prospect),
                Score = Math.Max(prospect.FitScore, 80),
                Reason = $"Qualified lead: {prospect.Company} has {prospect.EmployeeCount} people, which meets the 500 minimum.",
                MatchedCriteria = matched,
                RecommendedGoal = SdrGoal.LiveHandoff
            };
        }

        if (prospect.IsExistingCustomer || prospect.IsTrialUser)
        {
            matched.Add(prospect.IsTrialUser ? "plg-trial" : "existing-customer");
            return new QualificationResult
            {
                Status = QualificationStatus.Qualified,
                Segment = VisitorSegment.ExistingCustomer,
                Score = Math.Max(prospect.FitScore, 75),
                Reason = prospect.IsTrialUser
                    ? "PLG / trial visitor — guide onboarding and surface PQL to sales."
                    : "Existing customer — route expansion / upsell to account manager.",
                MatchedCriteria = matched,
                RecommendedGoal = SdrGoal.LiveHandoff
            };
        }

        if (_rubric.NurtureKeywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase)) ||
            string.Equals(prospect.Timeline, "Next year", StringComparison.OrdinalIgnoreCase))
        {
            return new QualificationResult
            {
                Status = QualificationStatus.Nurture,
                Segment = InferBuyerSegment(prospect),
                Score = Math.Max(prospect.FitScore, 40),
                Reason = "Interest is early — nurture with content instead of burning calendar.",
                MatchedCriteria = ["nurture-intent"],
                RecommendedGoal = SdrGoal.Nurture
            };
        }

        var score = prospect.FitScore;
        if (prospect.Interest != VendorFocus.Unknown) { score += 5; matched.Add("product-interest"); }
        if (!string.IsNullOrWhiteSpace(prospect.Company)) { score += 5; matched.Add("company"); }
        if (!string.IsNullOrWhiteSpace(prospect.Email) && !prospect.Email.Contains("@gmail.", StringComparison.OrdinalIgnoreCase)
            && !prospect.Email.Contains("@yahoo.", StringComparison.OrdinalIgnoreCase))
        {
            score += 10;
            matched.Add("work-email");
        }

        if (!string.IsNullOrWhiteSpace(prospect.CompanySize) &&
            _rubric.AllowedCompanySizes.Any(s => s.Equals(prospect.CompanySize, StringComparison.OrdinalIgnoreCase)))
        {
            score += 10;
            matched.Add("company-size");
        }

        if (!string.IsNullOrWhiteSpace(prospect.Role) &&
            _rubric.BuyerRoles.Any(r => prospect.Role.Contains(r, StringComparison.OrdinalIgnoreCase)))
        {
            score += 10;
            matched.Add("buyer-role");
        }

        score = Math.Min(score, 100);
        var segment = InferBuyerSegment(prospect);
        if (score >= _rubric.MinFitScore && !string.IsNullOrWhiteSpace(prospect.Email) && !string.IsNullOrWhiteSpace(prospect.Company))
        {
            return new QualificationResult
            {
                Status = QualificationStatus.Qualified,
                Segment = segment,
                Score = score,
                Reason = "Matches ICP — ready to book a meeting or hand off to sales.",
                MatchedCriteria = matched,
                RecommendedGoal = SdrGoal.BookMeeting
            };
        }

        if (score >= 40)
        {
            return new QualificationResult
            {
                Status = QualificationStatus.Gathering,
                Segment = segment,
                Score = score,
                Reason = "Partial fit — continue discovery before booking.",
                MatchedCriteria = matched,
                RecommendedGoal = SdrGoal.Qualify
            };
        }

        return new QualificationResult
        {
            Status = QualificationStatus.Gathering,
            Segment = segment,
            Score = score,
            Reason = "Still gathering ICP signals.",
            MatchedCriteria = matched,
            RecommendedGoal = SdrGoal.Engage
        };
    }

    private static VisitorSegment InferBuyerSegment(ProspectProfile p)
    {
        var role = (p.Role ?? p.PainPoint ?? string.Empty).ToLowerInvariant();
        if (role.Contains("pmo") || role.Contains("adaptivework") || role.Contains("ppm"))
        {
            return VisitorSegment.PmoBuyer;
        }

        if (string.Equals(p.CompanySize, "Enterprise", StringComparison.OrdinalIgnoreCase))
        {
            return VisitorSegment.EnterpriseBuyer;
        }

        if (string.Equals(p.CompanySize, "Mid-market", StringComparison.OrdinalIgnoreCase))
        {
            return VisitorSegment.MidMarketBuyer;
        }

        return VisitorSegment.Unknown;
    }

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
}

public sealed class FileAccountGuideService : IAccountGuideService
{
    private readonly IReadOnlyList<AccountGuide> _guides;

    public FileAccountGuideService(IOptions<SalesBasicOptions> options, ILogger<FileAccountGuideService> logger)
    {
        var root = FileKnowledgeSearch.ResolveDataRoot(options.Value.DataPath);
        var path = Path.Combine(root, "sdr", "account-guides.json");
        _guides = File.Exists(path)
            ? JsonSerializer.Deserialize<List<AccountGuide>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? []
            : [];
        logger.LogInformation("Loaded {Count} account guides", _guides.Count);
    }

    public AccountGuide? GetById(string guideId) =>
        _guides.FirstOrDefault(g => g.Id.Equals(guideId, StringComparison.OrdinalIgnoreCase));

    public AccountGuide? GetForSegment(VisitorSegment segment) =>
        _guides.FirstOrDefault(g => g.Segment.Equals(segment.ToString(), StringComparison.OrdinalIgnoreCase))
        ?? _guides.FirstOrDefault(g => g.Id == "mid-market-buyer");
}

public sealed class FileTargetAccountDirectory : ITargetAccountDirectory
{
    private readonly IReadOnlyList<TargetAccount> _accounts;

    public FileTargetAccountDirectory(IOptions<SalesBasicOptions> options, ILogger<FileTargetAccountDirectory> logger)
    {
        var root = FileKnowledgeSearch.ResolveDataRoot(options.Value.DataPath);
        var path = Path.Combine(root, "sdr", "target-accounts.json");
        _accounts = File.Exists(path)
            ? JsonSerializer.Deserialize<List<TargetAccount>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? []
            : [];
        logger.LogInformation("Loaded {Count} target accounts", _accounts.Count);
    }

    public TargetAccount? Find(string? company, string? email, string? domainHint)
    {
        var domain = domainHint;
        if (string.IsNullOrWhiteSpace(domain) && !string.IsNullOrWhiteSpace(email) && email.Contains('@'))
        {
            domain = email.Split('@')[^1];
        }

        return _accounts.FirstOrDefault(a =>
                   (!string.IsNullOrWhiteSpace(company) &&
                    a.Company.Equals(company, StringComparison.OrdinalIgnoreCase))
                   || (!string.IsNullOrWhiteSpace(domain) &&
                       a.Domain.Equals(domain, StringComparison.OrdinalIgnoreCase)));
    }
}

public sealed class InMemoryMeetingScheduler : IMeetingScheduler
{
    public Task<IReadOnlyList<MeetingSlot>> OfferSlotsAsync(ProspectProfile prospect, int count = 3, CancellationToken ct = default)
    {
        var owner = prospect.TargetAccountOwner ?? (prospect.IsVipTargetAccount ? "Named AE" : "Inbound SDR");
        var start = DateTimeOffset.UtcNow.Date.AddDays(1).AddHours(15); // ~10:00 ET-ish demo slots
        var slots = new List<MeetingSlot>();
        for (var i = 0; i < count; i++)
        {
            var s = start.AddDays(i).AddHours(i % 2 == 0 ? 0 : 3);
            slots.Add(new MeetingSlot
            {
                Id = $"slot-{i + 1}-{s:MMddHHmm}",
                StartUtc = s,
                EndUtc = s.AddMinutes(30),
                Owner = owner,
                Label = $"{s.ToLocalTime():ddd d MMM, h:mm tt} · {owner}"
            });
        }

        return Task.FromResult<IReadOnlyList<MeetingSlot>>(slots);
    }

    public Task<BookedMeeting?> BookAsync(string slotId, ProspectProfile prospect, IReadOnlyList<MeetingSlot> offered, CancellationToken ct = default)
    {
        var slot = offered.FirstOrDefault(s => s.Id.Equals(slotId, StringComparison.OrdinalIgnoreCase))
                   ?? offered.FirstOrDefault(s => slotId.Contains(s.Id, StringComparison.OrdinalIgnoreCase));
        if (slot is null && int.TryParse(new string(slotId.Where(char.IsDigit).Take(1).ToArray()), out var idx)
            && idx >= 1 && idx <= offered.Count)
        {
            slot = offered[idx - 1];
        }

        // Match by label chip text
        slot ??= offered.FirstOrDefault(s =>
            slotId.Contains(s.Label.Split('·')[0].Trim(), StringComparison.OrdinalIgnoreCase)
            || s.Label.Equals(slotId, StringComparison.OrdinalIgnoreCase));

        if (slot is null)
        {
            return Task.FromResult<BookedMeeting?>(null);
        }

        return Task.FromResult<BookedMeeting?>(new BookedMeeting
        {
            SlotId = slot.Id,
            StartUtc = slot.StartUtc,
            EndUtc = slot.EndUtc,
            Owner = slot.Owner,
            CalendarUrl = $"https://calendar.example.com/book/{slot.Id}?company={Uri.EscapeDataString(prospect.Company ?? "prospect")}",
            Status = "Booked"
        });
    }

    public async Task<IReadOnlyList<MeetingSlot>> RecoverAbandonedAsync(ProspectProfile prospect, CancellationToken ct = default)
    {
        var slots = await OfferSlotsAsync(prospect, 2, ct);
        return slots
            .Select(s =>
            {
                s.Label = $"(Recovered) {s.Label}";
                return s;
            })
            .ToList();
    }
}
