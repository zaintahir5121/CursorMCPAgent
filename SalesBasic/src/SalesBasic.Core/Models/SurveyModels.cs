namespace SalesBasic.Core.Models;

public sealed class SurveyQuestion
{
    public string Id { get; set; } = string.Empty;
    public string Prompt { get; set; } = string.Empty;
    public List<string> Options { get; set; } = [];
}

public sealed class SurveyDefinition
{
    public string Id { get; set; } = "new-customer";
    public string Title { get; set; } = "New customer";
    public string Audience { get; set; } = "new-customer";
    public string Intro { get; set; } = "A few answers help me recommend the right fit.";
    public List<SurveyQuestion> Questions { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SurveyResponseRecord
{
    public string SessionId { get; set; } = string.Empty;
    public string SurveyId { get; set; } = "new-customer";
    public string? Company { get; set; }
    public string? Email { get; set; }
    public Dictionary<string, string> Answers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Answers for every survey in this chat, keyed by survey id.</summary>
    public Dictionary<string, Dictionary<string, string>> Sheets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Dictionary<string, string> Sheet(string surveyId)
    {
        if (!Sheets.TryGetValue(surveyId, out var sheet) || sheet is null)
        {
            sheet = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Sheets[surveyId] = sheet;
        }

        return sheet;
    }
}

public sealed class SurveyQuestionView
{
    public string Id { get; set; } = string.Empty;
    public string Prompt { get; set; } = string.Empty;
    public IReadOnlyList<string> Options { get; set; } = [];
    public string? Answer { get; set; }
}

public sealed class SurveyView
{
    public string Id { get; set; } = "new-customer";
    public string Title { get; set; } = string.Empty;
    public string Intro { get; set; } = string.Empty;
    public bool Editing { get; set; }
    public bool Complete { get; set; }
    public bool Last { get; set; }
    public int Step { get; set; }
    public int Answered { get; set; }
    public int Total { get; set; }
    public SurveyQuestionView? Current { get; set; }
    public IReadOnlyList<SurveyQuestionView> Questions { get; set; } = [];
}
