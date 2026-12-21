using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Requirement-specific surveys. A survey opens after a matching question, one step at a time.
/// </summary>
public static class CustomerSurvey
{
    public const string Salesforce = "salesforce";
    public const string Planview = "planview";
    public const string Buying = "buying";
    public const string Together = "together";

    public static readonly string[] All = [Salesforce, Planview, Buying, Together];

    public static bool Known(string? surveyId) =>
        All.Any(id => id.Equals(surveyId?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static SurveyDefinition Default(string surveyId) => (surveyId.Trim().ToLowerInvariant()) switch
    {
        Planview => PlanviewSurvey(),
        Buying => BuyingSurvey(),
        Together => TogetherSurvey(),
        _ => SalesforceSurvey()
    };

    /// <summary>Older built-in surveys asked several questions. Those stored copies should become the single question.</summary>
    public static bool UsesRetiredDefaults(SurveyDefinition definition)
    {
        var ids = (definition.Questions ?? []).Select(q => q.Id).ToArray();
        return definition.Id?.Trim().ToLowerInvariant() switch
        {
            Salesforce => ids.SequenceEqual(["area", "goal", "who"]),
            Planview => ids.SequenceEqual(["product", "goal", "today"]),
            Buying => ids.SequenceEqual(["product", "pain", "timing", "size"]),
            Together => ids.SequenceEqual(["priority", "goal"]),
            _ => false
        };
    }

    public static string? Match(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || IsSurveyTraffic(message))
        {
            return null;
        }

        var lower = message.Trim().ToLowerInvariant();
        var requirement = lower.Contains("what should we buy")
                          || lower.Contains("what should i buy")
                          || lower.Contains("what to buy")
                          || lower.Contains("which package")
                          || lower.Contains("recommend a package")
                          || lower.Contains("help us choose")
                          || lower.Contains("help me choose")
                          || lower.Contains("for our team")
                          || lower.Contains("our requirements")
                          || lower.Contains("our requirement");
        if (!requirement)
        {
            return null;
        }

        var salesforce = lower.Contains("salesforce") || lower.Contains("agentforce") || lower.Contains("sales cloud");
        var planview = lower.Contains("planview") || lower.Contains("adaptivework") || lower.Contains("agileplace")
                       || lower.Contains("projectplace") || lower.Contains("ppm");
        var buying = lower.Contains("recommend") || lower.Contains("what to buy") || lower.Contains("should we buy")
                     || lower.Contains("should i buy") || lower.Contains("package") || lower.Contains("pricing")
                     || lower.Contains("price") || lower.Contains("license");
        if (buying)
        {
            return Buying;
        }

        if (salesforce && planview)
        {
            return Together;
        }

        if (planview)
        {
            return Planview;
        }

        if (salesforce)
        {
            return Salesforce;
        }

        return null;
    }

    public static bool IsSkip(string message) =>
        Normalized(message) is "skip survey" or "skip the survey";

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

    public static bool TryParseStep(string message, out string surveyId, out string questionId, out string answer)
    {
        surveyId = "";
        questionId = "";
        answer = "";
        const string prefix = "survey-next:";
        if (!message.Trim().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = message.Trim()[prefix.Length..].Split(':', 3);
        if (parts.Length < 3)
        {
            return false;
        }

        surveyId = parts[0].Trim().ToLowerInvariant();
        questionId = parts[1].Trim();
        answer = parts[2].Trim();
        return Known(surveyId) && questionId.Length > 0 && answer.Length > 0 && answer.Length <= 240;
    }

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

    public static string Context(SurveyDefinition definition, IReadOnlyDictionary<string, string> answers)
    {
        var lines = new List<string>();
        foreach (var question in definition.Questions)
        {
            if (answers.TryGetValue(question.Id, out var answer) && !string.IsNullOrWhiteSpace(answer))
            {
                lines.Add($"{definition.Title} — {question.Prompt.Trim().TrimEnd('?')}: {answer.Trim()}");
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
            .Where(line => !line.StartsWith("Remembered", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Recent conversation", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Buyer:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Agent:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Fact:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Summary:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("This is a spoken turn", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Language", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("The customer is speaking", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Answer in clear professional", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Name:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Email:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Company:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Role:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("People:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Interest:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Pain:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Timeline:", StringComparison.OrdinalIgnoreCase)
                           && !line.StartsWith("Objection:", StringComparison.OrdinalIgnoreCase))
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

    public static SurveyView ToStep(SurveyDefinition definition, IReadOnlyDictionary<string, string> answers, int step, bool editing)
    {
        var questions = definition.Questions.Select(q => new SurveyQuestionView
        {
            Id = q.Id,
            Prompt = q.Prompt,
            Options = q.Options,
            Answer = answers.TryGetValue(q.Id, out var answer) ? answer : null
        }).ToList();
        var total = questions.Count;
        var index = total == 0 ? 0 : Math.Clamp(step, 0, total - 1);
        return new SurveyView
        {
            Id = definition.Id,
            Title = definition.Title,
            Intro = definition.Intro,
            Editing = editing,
            Step = index,
            Total = total,
            Last = total == 0 || index >= total - 1,
            Answered = questions.Count(q => !string.IsNullOrWhiteSpace(q.Answer)),
            Complete = total > 0 && questions.All(q => !string.IsNullOrWhiteSpace(q.Answer)),
            Current = editing || total == 0 ? null : questions[index],
            Questions = editing ? questions : total == 0 ? [] : [questions[index]]
        };
    }

    public static void ApplyToProspect(ProspectProfile prospect, string questionId, string answer)
    {
        var value = answer.Trim();
        var lower = value.ToLowerInvariant();
        if (questionId.Equals("focus", StringComparison.OrdinalIgnoreCase)
            || questionId.Equals("product", StringComparison.OrdinalIgnoreCase)
            || questionId.Equals("priority", StringComparison.OrdinalIgnoreCase)
            || questionId.Equals("area", StringComparison.OrdinalIgnoreCase))
        {
            prospect.Interest = lower.Contains("planview") && lower.Contains("salesforce")
                ? VendorFocus.Both
                : lower.Contains("planview") || lower.Contains("adaptive") || lower.Contains("agileplace") || lower.Contains("projectplace")
                    ? VendorFocus.Planview
                    : lower.Contains("salesforce") || lower.Contains("agentforce") || lower.Contains("sales cloud")
                        ? VendorFocus.Salesforce
                        : lower == "both" || lower.Contains("together")
                            ? VendorFocus.Both
                            : prospect.Interest;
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

        if (questionId.Equals("pain", StringComparison.OrdinalIgnoreCase) || questionId.Equals("goal", StringComparison.OrdinalIgnoreCase))
        {
            prospect.PainPoint ??= value;
        }
    }

    private static SurveyDefinition SalesforceSurvey() => new()
    {
        Id = Salesforce,
        Title = "Salesforce",
        Audience = Salesforce,
        Intro = "One detail helps me answer this Salesforce question.",
        Questions =
        [
            new() { Id = "area", Prompt = "Which Salesforce area is this about?", Options = ["Sales Cloud", "Agentforce", "Service Cloud", "Not sure yet"] }
        ]
    };

    private static SurveyDefinition PlanviewSurvey() => new()
    {
        Id = Planview,
        Title = "Planview",
        Audience = Planview,
        Intro = "One detail helps me answer this Planview question.",
        Questions =
        [
            new() { Id = "product", Prompt = "Which Planview product is this about?", Options = ["AdaptiveWork", "AgilePlace", "ProjectPlace", "Not sure yet"] }
        ]
    };

    private static SurveyDefinition BuyingSurvey() => new()
    {
        Id = Buying,
        Title = "What to buy",
        Audience = Buying,
        Intro = "One choice helps me recommend the right package.",
        Questions =
        [
            new() { Id = "product", Prompt = "What are you trying to buy?", Options = ["Salesforce", "Planview", "Both"] }
        ]
    };

    private static SurveyDefinition TogetherSurvey() => new()
    {
        Id = Together,
        Title = "Salesforce and Planview",
        Audience = Together,
        Intro = "One choice helps me answer how these work together.",
        Questions =
        [
            new() { Id = "priority", Prompt = "Which side matters more right now?", Options = ["Salesforce", "Planview", "They need to work together"] }
        ]
    };

    private static bool IsSurveyTraffic(string message)
    {
        var lower = message.Trim().ToLowerInvariant();
        return lower.StartsWith("survey-next:", StringComparison.Ordinal)
               || IsSkip(message)
               || IsCloseEditor(message)
               || IsEditCommand(message);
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
