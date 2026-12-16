using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>New-customer survey: the default questions, chat edits, and the text RAG should see.</summary>
public static class CustomerSurvey
{
    public const string Id = "new-customer";

    public static SurveyDefinition Default() => new()
    {
        Id = Id,
        Title = "New customer",
        Audience = Id,
        Intro = "A few answers help me recommend the right fit.",
        UpdatedAt = DateTimeOffset.UtcNow,
        Questions =
        [
            new SurveyQuestion
            {
                Id = "focus",
                Prompt = "What are you looking at?",
                Options = ["Salesforce", "Planview", "Both", "Not sure yet"]
            },
            new SurveyQuestion
            {
                Id = "pain",
                Prompt = "What hurts most right now?",
                Options = ["Pipeline and forecasting", "Project delivery", "Both revenue and delivery", "Just exploring"]
            },
            new SurveyQuestion
            {
                Id = "timing",
                Prompt = "When do you need this?",
                Options = ["This quarter", "Next quarter", "Later"]
            },
            new SurveyQuestion
            {
                Id = "size",
                Prompt = "About how many people would use it?",
                Options = ["Under 50", "50 to 200", "More than 200"]
            }
        ]
    };

    public static bool IsOpen(string message) =>
        Normalized(message) is "a few questions" or "quick questions" or "start the survey" or "start survey" or "change my answers";

    public static bool IsSkip(string message) =>
        Normalized(message) is "skip survey" or "skip the survey" or "not now";

    public static bool IsCloseEditor(string message) =>
        Normalized(message) is "done editing" or "close survey editor" or "finish editing";

    public static bool IsEditCommand(string message)
    {
        var lower = Normalized(message);
        return lower is "edit survey" or "edit the survey" or "edit questions" or "change the survey"
               || lower.StartsWith("add question:", StringComparison.Ordinal)
               || lower.StartsWith("add survey question:", StringComparison.Ordinal)
               || lower.StartsWith("change question", StringComparison.Ordinal)
               || lower.StartsWith("remove question", StringComparison.Ordinal);
    }

    public static bool TryParseAnswer(string message, out string questionId, out string answer)
    {
        questionId = "";
        answer = "";
        const string prefix = "survey:";
        if (!message.Trim().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = message.Trim()[prefix.Length..];
        var split = rest.IndexOf(':');
        if (split <= 0 || split >= rest.Length - 1)
        {
            return false;
        }

        questionId = rest[..split].Trim();
        answer = rest[(split + 1)..].Trim();
        return questionId.Length > 0 && answer.Length > 0 && answer.Length <= 240;
    }

    /// <summary>Applies an edit command to the definition. Returns an error sentence, or null when it saved.</summary>
    public static string? ApplyEdit(SurveyDefinition definition, string message)
    {
        var lower = message.Trim();
        var normalized = lower.ToLowerInvariant();
        if (normalized is "edit survey" or "edit the survey" or "edit questions" or "change the survey")
        {
            return null;
        }

        if (normalized.StartsWith("add question:", StringComparison.Ordinal) || normalized.StartsWith("add survey question:", StringComparison.Ordinal))
        {
            var body = lower[(lower.IndexOf(':') + 1)..].Trim();
            var parts = SplitParts(body);
            if (parts.Count == 0 || string.IsNullOrWhiteSpace(parts[0]))
            {
                return "Add a question like: add question: Which region? | Americas | Europe";
            }

            definition.Questions.Add(new SurveyQuestion
            {
                Id = NewId(definition),
                Prompt = parts[0],
                Options = parts.Skip(1).ToList()
            });
            return null;
        }

        if (normalized.StartsWith("change question", StringComparison.Ordinal))
        {
            if (!TryIndex(normalized, out var index, out var colon))
            {
                return "Change a question like: change question 2: How big is the team? | Under 50 | 50 to 200";
            }

            if (index < 0 || index >= definition.Questions.Count)
            {
                return $"There is no question {index + 1}. The survey has {definition.Questions.Count}.";
            }

            var parts = SplitParts(lower[(colon + 1)..]);
            if (parts.Count == 0)
            {
                return "Include the new prompt after the colon.";
            }

            definition.Questions[index].Prompt = parts[0];
            definition.Questions[index].Options = parts.Skip(1).ToList();
            return null;
        }

        if (normalized.StartsWith("remove question", StringComparison.Ordinal))
        {
            if (!TryIndex(normalized, out var index, out _))
            {
                return "Remove a question like: remove question 3";
            }

            if (index < 0 || index >= definition.Questions.Count)
            {
                return $"There is no question {index + 1}. The survey has {definition.Questions.Count}.";
            }

            definition.Questions.RemoveAt(index);
            return null;
        }

        return "Say edit survey, add question, change question, or remove question.";
    }

    public static string Context(SurveyDefinition definition, SurveyResponseRecord response)
    {
        var lines = new List<string>();
        foreach (var question in definition.Questions)
        {
            if (response.Answers.TryGetValue(question.Id, out var answer) && !string.IsNullOrWhiteSpace(answer))
            {
                lines.Add($"{question.Prompt.Trim().TrimEnd('?')}: {answer.Trim()}");
            }
        }

        return string.Join("\n", lines);
    }

    public static string Weave(string answer, string? context)
    {
        if (string.IsNullOrWhiteSpace(context) || string.IsNullOrWhiteSpace(answer))
        {
            return answer;
        }

        var values = context
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line =>
            {
                var colon = line.IndexOf(':');
                return colon >= 0 ? line[(colon + 1)..].Trim() : line;
            })
            .Where(value => value.Length > 1)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(4)
            .ToList();
        if (values.Count == 0 || values.Any(value => answer.Contains(value, StringComparison.OrdinalIgnoreCase)))
        {
            return answer;
        }

        return $"{answer.Trim()} I'll keep in mind what you told me: {string.Join(", ", values)}.";
    }

    public static SurveyView ToView(SurveyDefinition definition, SurveyResponseRecord response, bool editing)
    {
        var questions = definition.Questions.Select(q => new SurveyQuestionView
        {
            Id = q.Id,
            Prompt = q.Prompt,
            Options = q.Options,
            Answer = response.Answers.TryGetValue(q.Id, out var answer) ? answer : null
        }).ToList();
        var answered = questions.Count(q => !string.IsNullOrWhiteSpace(q.Answer));
        return new SurveyView
        {
            Id = definition.Id,
            Title = definition.Title,
            Intro = definition.Intro,
            Editing = editing,
            Complete = questions.Count > 0 && answered >= questions.Count,
            Answered = answered,
            Total = questions.Count,
            Questions = questions
        };
    }

    public static void ApplyToProspect(ProspectProfile prospect, string questionId, string answer)
    {
        var value = answer.Trim();
        var lower = value.ToLowerInvariant();
        if (questionId.Equals("focus", StringComparison.OrdinalIgnoreCase))
        {
            prospect.Interest = lower switch
            {
                "salesforce" => VendorFocus.Salesforce,
                "planview" => VendorFocus.Planview,
                "both" => VendorFocus.Both,
                _ => prospect.Interest
            };
        }

        if (questionId.Equals("timing", StringComparison.OrdinalIgnoreCase))
        {
            prospect.Timeline = value;
        }

        if (questionId.Equals("size", StringComparison.OrdinalIgnoreCase))
        {
            prospect.CompanySize = lower.Contains("under")
                ? "Small"
                : lower.Contains("more than")
                    ? "Enterprise"
                    : "Mid-market";
        }

        if (questionId.Equals("pain", StringComparison.OrdinalIgnoreCase))
        {
            prospect.PainPoint ??= value;
        }
    }

    private static string Normalized(string message) => message.Trim().ToLowerInvariant();

    private static List<string> SplitParts(string body) =>
        body.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    private static bool TryIndex(string normalized, out int index, out int colon)
    {
        index = -1;
        colon = normalized.IndexOf(':');
        var digits = new string(normalized.Where(char.IsDigit).ToArray());
        if (!int.TryParse(digits, out var human) || human < 1)
        {
            return false;
        }

        index = human - 1;
        if (colon < 0)
        {
            colon = normalized.Length - 1;
        }

        return true;
    }

    private static string NewId(SurveyDefinition definition)
    {
        var n = definition.Questions.Count + 1;
        var id = "q" + n;
        while (definition.Questions.Any(q => q.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
        {
            n++;
            id = "q" + n;
        }

        return id;
    }
}
