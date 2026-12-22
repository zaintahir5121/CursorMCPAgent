using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Agents.Discovery;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Core.Sales;

namespace SalesBasic.Agents.Coordinator;

/// <summary>
/// Piper-style AI SDR coordinator: engage → qualify (ICP) → recommend/pitch → book meeting / live handoff / deflect / nurture.
/// </summary>
public sealed class SalesCoordinator(
    ISessionStore sessions,
    IEnumerable<IAgent> agents,
    IContentSafetyGate contentSafety,
    ICostMonitor costMonitor,
    ICrmConnector crmConnector,
    ISalesNotifier notifier,
    IOutboundEmailService email,
    IAnalyticsSink analytics,
    IIcpQualifier icp,
    IAccountGuideService guides,
    ITargetAccountDirectory targets,
    ISalesforceCustomerLookup salesforceLookup,
    IPlanviewTenantClient planviewTenant,
    ICatalogueService catalogue,
    ISurveyStore surveys,
    IBuyerMemoryStore memories,
    IOptions<SalesBasicOptions> options,
    IReplyReviewer replyReviewer,
    IDocumentIngester documents,
    ICallNoteWriter callNotes,
    IMeetingScheduler scheduler,
    ILogger<SalesCoordinator> logger) : ICoordinator
{
    private readonly SalesBasicOptions _options = options.Value;

    public async Task<ChatResponse> StartAsync(string channel = "web", string? sessionId = null, string? buyerEmail = null, CancellationToken ct = default, string? language = null)
    {
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            var existing = await sessions.FindAsync(sessionId, ct);
            if (existing is not null && existing.Messages.Count > 0)
            {
                existing.Metadata["channel"] = channel;
                await LoadBuyerMemoryAsync(existing, buyerEmail, ct);
                var last = existing.Messages.LastOrDefault(m => string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase));
                var resumed = ToResponse(
                    existing,
                    last?.Content ?? "Hello, welcome back. How may I help with the marketplace, Planview, or Salesforce?",
                    last?.Agent ?? "sdr",
                    last?.QuickReplies ?? SuggestionGuide.Welcome(),
                    costMonitor.Record("resume", 0, 20));
                resumed.Resumed = true;
                resumed.History = existing.Messages.TakeLast(40).ToList();
                resumed.MemorySummary = existing.Metadata.GetValueOrDefault("buyer-summary");
                resumed.GuideUrl = null;
                return resumed;
            }
        }

        var session = await sessions.GetOrCreateAsync(null, ct);
        session.Metadata["channel"] = channel;
        var welcomeLanguage = ConversationLanguage.Detect("", language);
        session.Metadata["language"] = welcomeLanguage;
        session.Stage = ConversationStage.Greeting;
        session.ActiveGoal = SdrGoal.Engage;
        var memory = await LoadBuyerMemoryAsync(session, buyerEmail, ct);

        var afterHours = IsAfterHours();
        var welcomeText = memory is not null && !string.IsNullOrWhiteSpace(memory.Summary)
            ? BuyerConversation.ReturningGreeting(memory, _options.CompanyName)
            : ConversationLanguage.Welcome(welcomeLanguage, _options.CompanyName);
        if (afterHours && welcomeLanguage == "en")
        {
            welcomeText += " The sales team is offline. I can still help.";
        }

        var welcome = new ChatMessage
        {
            Role = "assistant",
            Agent = "sdr",
            Content = welcomeText,
            QuickReplies = SuggestionGuide.Welcome()
        };
        session.Messages.Add(welcome);
        session.Stage = ConversationStage.Discovery;
        await sessions.SaveAsync(session, ct);
        await PersistBuyerMemoryAsync(session, ct);
        var start = ToResponse(session, welcome.Content, "sdr", welcome.QuickReplies ?? [], costMonitor.Record("start", 0, 50));
        start.GuideUrl = null;
        start.ConnectActions = [];
        start.MemorySummary = memory?.Summary;
        await RecordConversionsAsync(session, started: true, ct);
        return start;
    }

    public async Task<ChatResponse> HandleAsync(ChatRequest request, CancellationToken ct = default)
    {
        var response = await HandleTurnAsync(request, ct);
        await PersistBuyerMemoryAsync(response.SessionId, ct);
        var session = await sessions.FindAsync(response.SessionId, ct);
        if (session is not null && ReplyReview.ShouldReview(response.Agent, session))
        {
            var asked = session.Messages.LastOrDefault(message => message.Role == "user")?.Content ?? request.Message;
            var conversation = string.Join(" | ", session.Messages.TakeLast(6).Select(message => message.Role + ": " + message.Content));
            var reviewed = await replyReviewer.ReviewAsync(
                asked,
                response.Reply,
                response.Agent,
                session.Metadata.GetValueOrDefault("language"),
                conversation,
                ct);
            if (!string.IsNullOrWhiteSpace(reviewed) && !string.Equals(reviewed, response.Reply, StringComparison.Ordinal))
            {
                response.Reply = reviewed;
                var last = session.Messages.LastOrDefault(message => message.Role == "assistant");
                if (last is not null)
                {
                    last.Content = reviewed;
                    await sessions.SaveAsync(session, ct);
                }
            }
        }
        if (session is not null)
        {
            await RecordConversionsAsync(session, started: false, ct);
            if (!string.Equals(response.Agent, "guard", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(response.Agent, "governance", StringComparison.OrdinalIgnoreCase)
                && !session.Metadata.ContainsKey("lead-form-open")
                && !session.Metadata.ContainsKey("lead-ask")
                && !session.Metadata.ContainsKey("handoff-calendar")
                && !session.Metadata.ContainsKey("buyer-case-ask")
                && !session.Metadata.ContainsKey("buyer-case-calendar")
                && !string.Equals(response.Agent, "handoff", StringComparison.OrdinalIgnoreCase))
            {
                await ApplySalesforceUseCaseAsync(session, ct);
            }
        }

        if (session is not null)
        {
            var asked = session.Messages.LastOrDefault(message => message.Role == "user")?.Content;
            response.Diagram = SalesDiagram.For(asked, response.Agent);
            if (string.Equals(session.Metadata.GetValueOrDefault("buyer-case"), SalesBuyerCase.Compare, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(session.Recommendation?.Title))
            {
                response.Diagram = SalesDiagram.For(session.Recommendation.Title, response.Agent);
            }
            if (response.Diagram is not null)
            {
                var last = session.Messages.LastOrDefault(message => message.Role == "assistant");
                if (last is not null && last.Diagram is null)
                {
                    last.Diagram = response.Diagram;
                    await sessions.SaveAsync(session, ct);
                }
            }
        }

        response.MemorySummary = session?.Metadata.GetValueOrDefault("buyer-summary");
        if (!string.IsNullOrWhiteSpace(response.Prospect.Email) || !string.IsNullOrWhiteSpace(response.Prospect.Company))
        {
            response.Prospect = session?.Prospect ?? response.Prospect;
        }

        return response;
    }

    private async Task<ChatResponse> HandleTurnAsync(ChatRequest request, CancellationToken ct = default)
    {
        var session = await sessions.GetOrCreateAsync(request.SessionId, ct);
        ApplyRequestContext(session, request);

        var safety = await contentSafety.EvaluateAsync(request.Message, ct);
        if (!safety.Allowed)
        {
            var language = session.Metadata.GetValueOrDefault("language") ?? "en";
            var blocked = ConversationGuard.Check(request.Message, session) is { Allowed: false } guarded
                ? guarded.Reply
                : ConversationGuard.UnethicalReply(language);
            session.Messages.Add(new ChatMessage { Role = "user", Content = request.Message });
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "governance", Content = blocked });
            await sessions.SaveAsync(session, ct);
            var gov = costMonitor.Record("blocked", 20, 20);
            gov.ContentSafe = false;
            gov.Notes = safety.Reason;
            return ToResponse(session, blocked, "governance", ["Book a meeting", "Ask about Salesforce"], gov);
        }

        var guard = ConversationGuard.Check(request.Message, session);
        if (!guard.Allowed)
        {
            session.Messages.Add(new ChatMessage { Role = "user", Content = request.Message });
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "guard", Content = guard.Reply });
            session.Metadata["guard"] = guard.Reason;
            await sessions.SaveAsync(session, ct);
            var blockedTurn = costMonitor.Record("guard", 10, 20);
            blockedTurn.Notes = guard.Reason;
            return ToResponse(session, guard.Reply, "guard", SuggestionGuide.Welcome(), blockedTurn);
        }

        session.Metadata.Remove("guard");
        session.Messages.Add(new ChatMessage { Role = "user", Content = request.Message });
        await AlertSalesAsync(session, request.Message, ct);
        var surveyReply = await TrySurveyAsync(session, request, ct);
        if (surveyReply is not null)
        {
            return surveyReply;
        }

        DiscoveryAgent.ExtractSignals(session.Prospect, request.Message);
        await LoadBuyerMemoryAsync(session, session.Prospect.Email, ct);

        if (request.LeadForm is not null)
        {
            return await SubmitLeadFormAsync(session, request.LeadForm, ct);
        }

        if (session.Metadata.ContainsKey("lead-ask"))
        {
            return await ContinueLeadQuestionsAsync(session, request.Message, ct);
        }

        if (session.Metadata.ContainsKey("awaiting-handoff-phone"))
        {
            return await ContinuePhoneHandoffAsync(session, request.Message, ct);
        }

        if (session.Metadata.ContainsKey("handoff-calendar"))
        {
            return await ContinueHandoffCalendarAsync(session, request.Message, ct);
        }

        if (session.Metadata.ContainsKey("buyer-case-calendar"))
        {
            return await ContinueDemoCalendarAsync(session, request.Message, ct);
        }

        if (session.Metadata.ContainsKey("buyer-case-ask"))
        {
            return await ContinueBuyerCaseAsync(session, request.Message, ct);
        }
        var capturedPlay = SalesPlayAdvisor.Capture(session, request.Message);
        TryAttachTargetAccount(session);
        session.Prospect.FitScore = Math.Max(session.Prospect.FitScore, DiscoveryAgent.Score(session.Prospect));
        await EnrichFromSalesforceAsync(session, ct);
        await EnrichFromPlanviewAsync(session, ct);

        // Instant form follow-up play
        if (request.FormSubmitted || LooksLikeFormFollowUp(request.Message))
        {
            session.Metadata["play"] = "instant-form-follow-up";
            var formReply = await RunFormFollowUpAsync(session, ct);
            return formReply;
        }

        // Campaign / outbound email handoff personalization
        if (!string.IsNullOrWhiteSpace(request.CampaignSource) || LooksLikeOutboundHandoff(request.Message))
        {
            session.Metadata["play"] = "ad-or-outbound-sync";
            session.Prospect.CampaignSource ??= request.CampaignSource ?? "outbound-email";
        }

        var qualification = icp.Evaluate(session.Prospect, request.Message);
        session.LastQualification = qualification;
        session.Prospect.Qualification = qualification.Status;
        session.Prospect.Segment = qualification.Segment;
        session.Prospect.FitScore = Math.Max(session.Prospect.FitScore, qualification.Score);
        if (string.IsNullOrWhiteSpace(session.Prospect.AccountGuideId))
        {
            session.Prospect.AccountGuideId = guides.GetForSegment(qualification.Segment)?.Id;
        }

        await RememberLeadAsync(session, request.Message, ct);

        // Deflection play
        if (qualification.Status == QualificationStatus.Disqualified || IsDeflectIntent(request.Message))
        {
            var deflect = await DeflectAsync(session, ct);
            return deflect;
        }

        // Real-time email (Graph Mail.Send when configured; otherwise archived with clear reason)
        if (IsEmailIntent(request.Message))
        {
            return await SendSalesEmailAsync(session, request.Message, ct);
        }

        // Meeting booking / recovery
        if (IsMeetingIntent(request.Message) || session.Stage == ConversationStage.BookMeeting ||
            (session.OfferedSlots.Count > 0 && IsSlotChoice(session, request.Message)))
        {
            var meetingAgent = agents.First(a => a.Name == "meeting");
            var meetingResult = await meetingAgent.HandleAsync(session, request.Message, ct);
            return await FinalizeAgentResultAsync(session, meetingResult, ct);
        }

        var buyerCase = SalesBuyerCase.Detect(request.Message);
        if (buyerCase is not null)
        {
            return await StartBuyerCaseAsync(session, buyerCase, request.Message, ct);
        }

        var playKind = SalesPlayAdvisor.Kind(request.Message);
        if (playKind is not null || (capturedPlay && !LooksLikeQuestion(request.Message.ToLowerInvariant())))
        {
            return await HandlePlayAsync(session, playKind ?? "buying", ct);
        }

        var dealKind = DealSignalAdvisor.Kind(request.Message);
        if (dealKind is not null)
        {
            return await HandleDealDeskAsync(session, dealKind, ct);
        }

        // Connect to the team: collect the details, show the calendar, then email the sales agent.
        if (IsHandoffIntent(request.Message) || TeamsEscalation.WantsHuman(request.Message))
        {
            return await StartLeadQuestionsAsync(session, request.Message, ct);
        }

        // VIP greeting when the buyer only names the company. A real question still gets answered.
        var tenantAgentEarly = agents.FirstOrDefault(a => a.Name == "tenant");
        var tenantBridgeTurn = tenantAgentEarly is not null && tenantAgentEarly.CanHandle(session, request.Message);
        var answeringQuestion = LooksLikeQuestion(request.Message.ToLowerInvariant())
                                || SalesReplyStyle.WantsMoreDetail(request.Message);
        if (session.Prospect.IsVipTargetAccount && !session.Metadata.ContainsKey("vip-greeted") && !tenantBridgeTurn && !answeringQuestion)
        {
            session.Metadata["vip-greeted"] = "1";
            var owner = session.Prospect.TargetAccountOwner;
            var vip = string.IsNullOrWhiteSpace(owner)
                ? "You are a priority account. I can book a meeting or recommend a package."
                : $"You are a priority account. I have alerted {owner}. I can book a meeting or recommend a package.";
            var vipResult = new AgentResult
            {
                Agent = "abm",
                Reply = vip,
                ActiveGoal = SdrGoal.BookMeeting,
                QuickReplies = ["Book a meeting", "Recommend a package"]
            };
            var response = await FinalizeAgentResultAsync(session, vipResult, ct);
            response.VipAlert = true;
            return response;
        }

        if (qualification.Status == QualificationStatus.Nurture || LooksLikeNurture(request.Message))
        {
            session.ActiveGoal = SdrGoal.Nurture;
            session.Stage = ConversationStage.Nurture;
        }

        var surveyContext = await SurveyContextAsync(session.SessionId, ct);
        if (string.IsNullOrWhiteSpace(surveyContext))
        {
            session.Metadata.Remove("survey-context");
        }
        else
        {
            session.Metadata["survey-context"] = surveyContext;
        }

        var effectiveMessage = SalesReplyStyle.WithDetailContext(
            session.Messages.Select(m => (m.Role, m.Content)),
            request.Message);
        var agent = SelectAgent(session, effectiveMessage);
        var result = await agent.HandleAsync(session, effectiveMessage, ct);
        if (ShouldSuggest(result))
        {
            var earlier = PreviousUserQuestion(session, request.Message);
            result.QuickReplies = SuggestionGuide.After(request.Message, earlier, session);
        }
        if (session.Prospect.IsVipTargetAccount && !session.Metadata.ContainsKey("vip-greeted") && answeringQuestion)
        {
            session.Metadata["vip-greeted"] = "1";
            if (!string.IsNullOrWhiteSpace(session.Prospect.TargetAccountOwner))
            {
                result.Reply = result.Reply.Trim()
                    + $" I have alerted {session.Prospect.TargetAccountOwner}.";
            }
        }

        // After discovery completes, auto-qualify nudge
        if (result.Agent == "discovery" && result.NextStage == ConversationStage.Recommendation &&
            qualification.Status == QualificationStatus.Qualified)
        {
            result.QuickReplies = ["Book a meeting", "Recommend a package", "Show interactive pitch", "Talk to sales"];
            result.Reply += "\n\nYou're tracking as **ICP-qualified**. I can book a meeting now or tailor a package.";
            result.ActiveGoal = SdrGoal.BookMeeting;
        }

        return await FinalizeAgentResultAsync(session, result, ct);
    }

    public async Task<HandoffPacket> HandoffAsync(string sessionId, CancellationToken ct = default)
    {
        var session = await sessions.FindAsync(sessionId, ct)
                      ?? throw new InvalidOperationException($"Session '{sessionId}' was not found.");
        var packet = await CompleteHandoffAsync(session, ct);
        await RecordConversionsAsync(session, started: false, ct);
        await ApplySalesforceUseCaseAsync(session, ct);
        return packet;
    }

    public async Task<ChatResponse> AttachRfpAsync(string sessionId, Stream content, string fileName, CancellationToken ct = default)
    {
        var session = await sessions.GetOrCreateAsync(sessionId, ct);
        var safeName = Path.GetFileName(fileName);
        var result = await documents.IngestAsync(
            content,
            safeName,
            BuyerRfp.Vendor,
            Path.GetFileNameWithoutExtension(safeName),
            ct,
            BuyerRfp.Source(session.SessionId, safeName));

        string reply;
        if (result.ChunkCount == 0)
        {
            reply = "I could not read that file. Please upload a PDF, Word, or text requirement, then ask about it.";
        }
        else
        {
            session.Metadata["rfp-file"] = result.FileName;
            session.Metadata["buyer-context"] = BuyerConversation.PromptContext(session, null);
            reply = $"I have read {result.FileName}. Ask about that requirement, and I will answer from the file and the AG ONE marketplace notes.";
        }

        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "knowledge", Content = reply });
        await sessions.SaveAsync(session, ct);
        var response = ToResponse(session, reply, "knowledge", ["Ask about this requirement", "Open the buyer guide"], costMonitor.Record("rfp", 20, 40));
        response.GuideUrl = "/buyer-guide.html";
        return response;
    }

    public async Task<ChatResponse> FinishCallAsync(string sessionId, CancellationToken ct = default)
    {
        var session = await sessions.FindAsync(sessionId, ct)
                      ?? throw new InvalidOperationException($"Session '{sessionId}' was not found.");
        var transcript = string.Join(
            "\n",
            session.Messages.TakeLast(16).Select(message =>
                (string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase) ? "Buyer: " : "Sales Basic: ")
                + message.Content));
        var note = await callNotes.WriteAsync(transcript, session.Metadata.GetValueOrDefault("language"), ct);
        note = ConversationGuard.CleanReply(note, session.Metadata.GetValueOrDefault("language") ?? "en");
        if (!note.StartsWith("Call note.", StringComparison.OrdinalIgnoreCase))
        {
            note = "Call note. " + note;
        }
        session.Metadata["call-note"] = note;
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "call-note", Content = note });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, note, "call-note", ["Book a meeting", "Ask about this requirement"], costMonitor.Record("call-note", 40, 60));
    }

    private async Task<ChatResponse> RunFormFollowUpAsync(ConversationSession session, CancellationToken ct)
    {
        session.ActiveGoal = SdrGoal.Qualify;
        session.Stage = ConversationStage.Qualify;
        var q = icp.Evaluate(session.Prospect, "form follow-up");
        session.LastQualification = q;
        session.Prospect.Qualification = q.Status;
        session.Prospect.FitScore = Math.Max(session.Prospect.FitScore, q.Score);

        if (q.Status == QualificationStatus.Disqualified)
        {
            return await DeflectAsync(session, ct);
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Email) || string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            var need = "Thanks for submitting the form — I'll qualify you against our ICP and book a meeting in seconds. Confirm your **work email** and **company**.";
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sdr", Content = need });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, need, "sdr", [], costMonitor.Record("form-follow-up", 30, 40));
        }

        var meetingAgent = agents.First(a => a.Name == "meeting");
        var offer = await meetingAgent.HandleAsync(session, "book a meeting", ct);
        offer.Reply = "You're in. Let's lock a meeting while this is fresh. " + offer.Reply;
        return await FinalizeAgentResultAsync(session, offer, ct);
    }

    private async Task<ChatResponse> DeflectAsync(ConversationSession session, CancellationToken ct)
    {
        session.ActiveGoal = SdrGoal.Deflect;
        session.Stage = ConversationStage.Deflected;
        var guide = guides.GetById("deflect-self-serve");
        var reply = $"{guide?.Greeting}\n\n" +
                    "I won't book sales calendar time for student / job-seeker / non-ICP traffic, but I can share public AG ONE marketplace overviews or point you to self-serve docs.";
        session.Messages.Add(new ChatMessage
        {
            Role = "assistant",
            Agent = "deflect",
            Content = reply,
            QuickReplies = ["What is AG ONE Safe?", "What does AG ONE Hire do?", "Browse knowledge"]
        });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, reply, "deflect", ["What is AG ONE Safe?", "What does AG ONE Hire do?", "Browse knowledge"], costMonitor.Record("deflect", 20, 40));
    }

    private async Task<ChatResponse> FinalizeAgentResultAsync(ConversationSession session, AgentResult result, CancellationToken ct)
    {
        if (result.NextStage is { } stage)
        {
            session.Stage = stage;
        }

        if (result.ActiveGoal is { } goal)
        {
            session.ActiveGoal = goal;
        }

        if (result.Recommendation is not null)
        {
            session.Recommendation = result.Recommendation;
        }

        if (result.Qualification is not null)
        {
            session.LastQualification = result.Qualification;
        }

        if (result.MeetingSlots.Count > 0)
        {
            session.OfferedSlots = result.MeetingSlots;
        }

        if (result.Meeting is not null)
        {
            session.Meeting = result.Meeting;
            session.Metadata.Remove("schedulingUrl");
        }

        if (!string.IsNullOrWhiteSpace(result.SchedulingUrl))
        {
            session.Metadata["schedulingUrl"] = result.SchedulingUrl;
        }

        if (result.TriggerHandoff || result.TriggerCrmUpsert)
        {
            var packet = await CompleteHandoffAsync(session, ct);
            if (result.TriggerHandoff)
            {
                result.Reply = string.IsNullOrWhiteSpace(result.Reply)
                    ? BuildHandoffReply(session, packet)
                    : result.Reply + "\n\n" + BuildHandoffReply(session, packet);
                result.Agent = result.Meeting is null ? "handoff" : "meeting";
            }
        }

        session.Messages.Add(new ChatMessage
        {
            Role = "assistant",
            Agent = result.Agent,
            Content = result.Reply,
            QuickReplies = result.QuickReplies
        });
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await sessions.SaveAsync(session, ct);

        var governance = costMonitor.Record(result.Agent, EstimateTokens(result.Reply) / 2, EstimateTokens(result.Reply));
        var response = ToResponse(session, result.Reply, result.Agent, result.QuickReplies, governance, ready: session.Meeting is not null || session.CrmLeadId is not null);
        if (session.Messages.Count > 0)
        {
            session.Messages[^1].Content = response.Reply;
        }

        await sessions.SaveAsync(session, ct);
        response.ConnectActions = result.ConnectActions;
        response.GuideUrl = result.GuideUrl;
        return await WithSurvey(response, session, ct);
    }

    private async Task<ChatResponse?> TrySurveyAsync(ConversationSession session, ChatRequest request, CancellationToken ct)
    {
        var message = request.Message ?? string.Empty;
        if (CustomerSurvey.IsSkip(message))
        {
            if (session.Metadata.TryGetValue("survey-active", out var skipped))
            {
                session.Metadata["survey-skip:" + skipped] = "1";
            }

            session.Metadata.Remove("survey-active");
            session.Metadata.Remove("survey-step");
            session.Metadata.Remove("survey-editing");
            return await SurveyReply(session, "No problem. Ask me something else whenever you want.", ct);
        }

        if (CustomerSurvey.IsCloseEditor(message))
        {
            session.Metadata.Remove("survey-editing");
            return await SurveyReply(session, "Saved. The next person who asks this kind of question will see these steps.", ct);
        }

        if (CustomerSurvey.IsEditCommand(message))
        {
            if (!session.Metadata.TryGetValue("survey-active", out var active))
            {
                return await SurveyReply(session, "Ask about Salesforce, Planview, or what to buy. The matching survey opens, and then you can edit it.", ct);
            }

            if (!request.CanEditSurvey)
            {
                return await SurveyReply(session, "Sign in to change these questions. Anyone can still answer them.", ct);
            }

            var definition = await surveys.GetAsync(active, ct);
            var error = CustomerSurvey.ApplyEdit(definition, message);
            if (error is not null)
            {
                session.Metadata["survey-editing"] = "1";
                return await SurveyReply(session, error, ct);
            }

            var lower = message.Trim().ToLowerInvariant();
            var changed = lower.StartsWith("add ", StringComparison.Ordinal)
                          || lower.StartsWith("change question", StringComparison.Ordinal)
                          || lower.StartsWith("remove question", StringComparison.Ordinal);
            if (changed)
            {
                await surveys.SaveDefinitionAsync(definition, ct);
            }

            session.Metadata["survey-editing"] = "1";
            var reply = changed
                ? $"Updated. This survey now has {definition.Questions.Count} steps."
                : "Change this survey, then save. It shows the next time someone asks this kind of question.";
            return await SurveyReply(session, reply, ct);
        }

        if (!CustomerSurvey.TryParseStep(message, out var surveyId, out var questionId, out var answer))
        {
            return null;
        }

        var survey = await surveys.GetAsync(surveyId, ct);
        var question = survey.Questions.FirstOrDefault(q => q.Id.Equals(questionId, StringComparison.OrdinalIgnoreCase));
        if (question is null)
        {
            return await SurveyReply(session, "That step is no longer on the survey.", ct);
        }

        var record = await surveys.GetResponseAsync(session.SessionId, ct);
        record.SessionId = session.SessionId;
        record.SurveyId = surveyId;
        record.Company = session.Prospect.Company;
        record.Email = session.Prospect.Email;
        record.Sheet(surveyId)[question.Id] = answer;
        await surveys.SaveResponseAsync(record, ct);
        CustomerSurvey.ApplyToProspect(session.Prospect, question.Id, answer);
        session.Metadata["survey-context"] = await SurveyContextAsync(session.SessionId, ct);
        session.Metadata["survey-active"] = surveyId;
        session.Metadata.Remove("survey-editing");

        var step = 0;
        if (session.Metadata.TryGetValue("survey-step", out var raw) && int.TryParse(raw, out var parsed))
        {
            step = parsed;
        }

        var next = step + 1;
        if (next >= survey.Questions.Count)
        {
            session.Metadata["survey-done:" + surveyId] = "1";
            session.Metadata.Remove("survey-active");
            session.Metadata.Remove("survey-step");
            return await SurveyReply(session, "Thanks. I'll use that when I answer.", ct);
        }

        session.Metadata["survey-step"] = next.ToString();
        return await SurveyReply(session, "", ct);
    }

    private async Task<string> SurveyContextAsync(string sessionId, CancellationToken ct)
    {
        var record = await surveys.GetResponseAsync(sessionId, ct);
        var lines = new List<string>();
        foreach (var id in CustomerSurvey.All)
        {
            var definition = await surveys.GetAsync(id, ct);
            var text = CustomerSurvey.Context(definition, record.Sheet(id));
            if (!string.IsNullOrWhiteSpace(text))
            {
                lines.Add(text);
            }
        }

        return string.Join("\n", lines);
    }

    private async Task<ChatResponse> SurveyReply(ConversationSession session, string reply, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(reply))
        {
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "survey", Content = reply });
        }

        await sessions.SaveAsync(session, ct);
        var response = ToResponse(session, reply, "survey", [], costMonitor.Record("survey", 20, 30));
        return await WithSurvey(response, session, ct, offer: false);
    }

    private async Task<ChatResponse> WithSurvey(ChatResponse response, ConversationSession session, CancellationToken ct, bool offer = true)
    {
        var editing = session.Metadata.ContainsKey("survey-editing");
        var opened = false;
        if (offer && !editing && !session.Metadata.ContainsKey("survey-active") && !session.Metadata.ContainsKey("lead-form-open") && !session.Metadata.ContainsKey("lead-ask"))
        {
            var last = session.Messages.LastOrDefault(m => m.Role == "user")?.Content ?? "";
            var matched = CustomerSurvey.Match(last);
            if (matched is not null
                && !session.Metadata.ContainsKey("survey-done:" + matched)
                && !session.Metadata.ContainsKey("survey-skip:" + matched))
            {
                session.Metadata["survey-active"] = matched;
                session.Metadata["survey-step"] = "0";
                opened = true;
                await sessions.SaveAsync(session, ct);
            }
        }

        if (!editing && !session.Metadata.TryGetValue("survey-active", out _))
        {
            response.Survey = null;
            return response;
        }

        var surveyId = session.Metadata.GetValueOrDefault("survey-active") ?? CustomerSurvey.Salesforce;
        var definition = await surveys.GetAsync(surveyId, ct);
        var record = await surveys.GetResponseAsync(session.SessionId, ct);
        var step = 0;
        if (session.Metadata.TryGetValue("survey-step", out var raw) && int.TryParse(raw, out var parsed))
        {
            step = parsed;
        }

        response.Survey = CustomerSurvey.ToStep(definition, record.Sheet(surveyId), step, editing);
        if (!editing && response.Survey.Current is { } current
            && (opened || string.IsNullOrWhiteSpace(response.Reply)))
        {
            response.Reply = current.Prompt.Trim();
            response.QuickReplies = [];
            response.ConnectActions = [];
            var saved = session.Messages.LastOrDefault(m => m.Role == "assistant");
            if (saved is not null)
            {
                saved.Content = response.Reply;
                saved.Agent = "survey";
            }

            await sessions.SaveAsync(session, ct);
        }

        return response;
    }

    private IAgent SelectAgent(ConversationSession session, string message)
    {
        var lower = message.ToLowerInvariant();

        if (lower.Contains("open connect guide") || lower.Contains("connect guide"))
        {
            var tenant = agents.First(a => a.Name == "tenant");
            return tenant;
        }

        if (BuyerRfp.Mentions(message) || (session.Metadata.ContainsKey("rfp-file") && LooksLikeQuestion(lower)))
        {
            return agents.First(a => a.Name == "knowledge");
        }

        if (lower.Contains("pitch") || lower.Contains("presentation") || lower.Contains("slides") || lower.Contains("demo deck"))
        {
            return agents.First(a => a.Name == "pitch");
        }

        var tenantAgent = agents.FirstOrDefault(a => a.Name == "tenant");
        if (tenantAgent is not null && tenantAgent.CanHandle(session, message))
        {
            return tenantAgent;
        }

        // Bound live tenant: CRM-ish questions stay on the tenant bridge, not product RAG
        var bound = !string.IsNullOrWhiteSpace(session.Prospect.BoundCustomerKey)
                    || !string.IsNullOrWhiteSpace(session.Metadata.GetValueOrDefault("boundCustomerKey"));
        if (bound && tenantAgent is not null &&
            (lower.Contains("account") || lower.Contains("contact") || lower.Contains("lead")
             || lower.Contains("opportunit") || lower.Contains("pipeline") || lower.Contains("crm")
             || lower.Contains("health") || lower.Contains("usage") || lower.Contains("purchased")
             || lower.Contains("show me") || lower.Contains("list ") || lower.Contains("how many")))
        {
            return tenantAgent;
        }

        if (lower.Contains("nurture") || lower.Contains("whitepaper") || lower.Contains("webinar") ||
            lower.Contains("plg") || lower.Contains("upsell") ||
            lower.Contains("closed-lost") || lower.Contains("maybe later") ||
            (lower.Contains("free trial") && !lower.Contains("salesforce") && !lower.Contains("connect")) ||
            session.Stage == ConversationStage.Nurture)
        {
            return agents.First(a => a.Name == "nurture");
        }

        // Every real question searches the knowledge index before the model answers.
        if (LooksLikeQuestion(lower) || SalesReplyStyle.WantsMoreDetail(message) || LooksLikeKnowledgeQuestion(lower) || AgOneCatalog.Mentions(message))
        {
            return agents.First(a => a.Name == "knowledge");
        }

        if (lower.Contains("recommend") || lower.Contains("best option") || lower.Contains("package"))
        {
            return agents.First(a => a.Name == "recommendation");
        }

        // Knowledge / RAG: product questions (not bare vendor chips used by discovery)
        // Skip when the ask is clearly live CRM for a bound org (tenant CanHandle should have caught it)
        var bareVendorChip = lower is "salesforce" or "planview" or "both salesforce & planview" or "both";
        if (!bareVendorChip &&
            (LooksLikeKnowledgeQuestion(lower) || lower.Contains("handbook") || lower.Contains("manual") ||
             lower.Contains("agentforce") || lower.Contains("adaptivework") || lower.Contains("sales cloud") ||
             (lower.Contains("salesforce") && lower.Length > 12) ||
             (lower.Contains("planview") && lower.Length > 10) ||
             AgOneCatalog.Mentions(message)))
        {
            return agents.First(a => a.Name == "knowledge");
        }

        if (lower.Contains("compare editions") || lower.Contains("compare options") ||
            lower.Equals("licensing") || lower.StartsWith("licensing "))
        {
            return agents.First(a => a.Name == "licensing");
        }

        if (session.Prospect.Interest == VendorFocus.Unknown ||
            (string.IsNullOrWhiteSpace(session.Prospect.Company) && !LooksLikeQuestion(lower)))
        {
            return agents.First(a => a.Name == "discovery");
        }

        return agents
            .OrderByDescending(a => a.CanHandle(session, message))
            .ThenBy(a => Priority(a.Name))
            .First();
    }

    private static bool LooksLikeKnowledgeQuestion(string lower) =>
        lower.Contains('?')
        || lower.StartsWith("what ")
        || lower.StartsWith("how ")
        || lower.Contains("what does")
        || lower.Contains("tell me about")
        || lower.Contains("explain ")
        || lower.Contains("ask about");

    private void ApplyRequestContext(ConversationSession session, ChatRequest request)
    {
        session.Metadata["channel"] = request.Channel;
        var language = ConversationLanguage.Detect(request.Message, request.Language);
        session.Metadata["language"] = language;
        session.Metadata["buyer-language"] = ConversationLanguage.ReplyInstruction(language);
        if (!string.IsNullOrWhiteSpace(request.CampaignSource))
        {
            session.Prospect.CampaignSource = request.CampaignSource;
            session.Metadata["campaign"] = request.CampaignSource;
        }

        if (!string.IsNullOrWhiteSpace(request.CompanyDomainHint))
        {
            session.Metadata["domainHint"] = request.CompanyDomainHint;
        }

        if (!string.IsNullOrWhiteSpace(request.BoundCustomerKey))
        {
            var key = request.BoundCustomerKey.Trim().ToLowerInvariant();
            session.Prospect.BoundCustomerKey = key;
            session.Prospect.PlanviewCustomerKey = key;
            session.Metadata["domainHint"] = key;
            session.Metadata["boundCustomerKey"] = key;
            if (!string.IsNullOrWhiteSpace(request.BoundProvider))
            {
                session.Prospect.BoundProvider = request.BoundProvider;
                session.Metadata["boundProvider"] = request.BoundProvider;
            }
        }

        if (request.IsTrialUser)
        {
            session.Prospect.IsTrialUser = true;
        }

        if (request.IsExistingCustomer)
        {
            session.Prospect.IsExistingCustomer = true;
        }

        if (request.FormSubmitted)
        {
            session.Metadata["formSubmitted"] = "1";
        }
    }

    private void TryAttachTargetAccount(ConversationSession session)
    {
        var hit = targets.Find(session.Prospect.Company, session.Prospect.Email, session.Metadata.GetValueOrDefault("domainHint"));
        if (hit is null)
        {
            return;
        }

        session.Prospect.IsVipTargetAccount = true;
        session.Prospect.TargetAccountOwner = hit.Owner;
        session.Prospect.AccountGuideId = hit.GuideId;
        session.Prospect.Company ??= hit.Company;
        session.Metadata["slackChannel"] = hit.SlackChannel;
        session.Metadata["targetTier"] = hit.Tier;
    }

    private async Task EnrichFromSalesforceAsync(ConversationSession session, CancellationToken ct)
    {
        if (session.Metadata.ContainsKey("sf-enriched"))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Email) && string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            return;
        }

        var ctx = await salesforceLookup.LookupAsync(
            session.Prospect.Email,
            session.Prospect.Company,
            session.Metadata.GetValueOrDefault("domainHint"),
            ct);
        if (!ctx.Found)
        {
            return;
        }

        session.Metadata["sf-enriched"] = ctx.Source;
        session.Metadata["sf-open-count"] = ctx.OpenOpportunityCount.ToString();
        session.Metadata["sf-pipeline"] = ctx.OpenPipelineAmount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        session.Metadata["sf-deals"] = string.Join("|", ctx.RecentOpportunityNames);
        session.Metadata["sf-lost-names"] = string.Join("|", ctx.ClosedLostNames);
        session.Prospect.SalesforceAccountId = ctx.AccountId;
        session.Prospect.SalesforceContactId = ctx.ContactId;
        session.Prospect.SalesforceContextSummary = ctx.Summary;
        session.Prospect.Company ??= ctx.AccountName;
        session.Prospect.Email ??= ctx.ContactEmail;
        session.Prospect.FullName ??= ctx.ContactName;
        if (ctx.IsExistingCustomer)
        {
            session.Prospect.IsExistingCustomer = true;
        }

        if (!string.IsNullOrWhiteSpace(ctx.OwnerName))
        {
            session.Prospect.TargetAccountOwner ??= ctx.OwnerName;
        }

        logger.LogInformation("Salesforce enrich session={SessionId} account={Account} source={Source}",
            session.SessionId, ctx.AccountId, ctx.Source);
    }

    private async Task EnrichFromPlanviewAsync(ConversationSession session, CancellationToken ct)
    {
        if (session.Metadata.ContainsKey("pv-enriched"))
        {
            return;
        }

        var key = session.Metadata.GetValueOrDefault("domainHint")
                  ?? InferEmailDomain(session.Prospect.Email)
                  ?? session.Prospect.Company;
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        var snapshot = await planviewTenant.GetSnapshotAsync(key, ct);
        if (!snapshot.Found)
        {
            return;
        }

        session.Metadata["pv-enriched"] = snapshot.Source;
        session.Prospect.PlanviewCustomerKey = snapshot.CustomerKey;
        session.Prospect.PlanviewContextSummary = snapshot.Summary;
        session.Prospect.PlanviewTenantHealthy = snapshot.Health.Healthy;
        logger.LogInformation("Planview enrich session={SessionId} customer={Customer} healthy={Healthy}",
            session.SessionId, snapshot.CustomerKey, snapshot.Health.Healthy);
    }

    private async Task RecordConversionsAsync(ConversationSession session, bool started, CancellationToken ct)
    {
        if (started)
        {
            await RecordOnceAsync(session, "started", ct);
        }

        var qualification = session.Prospect.Qualification;
        if (qualification == QualificationStatus.Qualified)
        {
            await RecordOnceAsync(session, "qualified", ct);
        }
        else if (qualification == QualificationStatus.Nurture)
        {
            await RecordOnceAsync(session, "nurture", ct);
        }
        else if (qualification == QualificationStatus.Disqualified || session.Stage == ConversationStage.Deflected)
        {
            await RecordOnceAsync(session, "disqualified", ct);
        }

        if (session.Recommendation is not null)
        {
            await RecordOnceAsync(session, "recommended", ct);
        }

        if (session.Meeting is not null)
        {
            await RecordOnceAsync(session, "meeting-booked", ct);
        }

        if (session.Stage is ConversationStage.Handoff or ConversationStage.Closed && !string.IsNullOrWhiteSpace(session.CrmLeadId))
        {
            await RecordOnceAsync(session, "handoff", ct);
        }
    }

    private async Task<string?> ApplySalesforceUseCaseAsync(ConversationSession session, CancellationToken ct)
    {
        var plan = SalesUseCase.Detect(session);
        if (plan is null || session.Metadata.ContainsKey("usecase-" + plan.Id))
        {
            return null;
        }

        var crm = await crmConnector.UpsertProspectAsync(session, ct);
        session.CrmLeadId = crm.LeadId;
        session.CrmOpportunityId = crm.OpportunityId ?? session.CrmOpportunityId;
        session.Metadata["crm-source"] = crm.Source;
        if (!string.IsNullOrWhiteSpace(crm.ContactId))
        {
            session.Prospect.SalesforceContactId = crm.ContactId;
        }
        if (!string.IsNullOrWhiteSpace(crm.AccountId))
        {
            session.Prospect.SalesforceAccountId = crm.AccountId;
        }

        session.Metadata["usecase-" + plan.Id] = crm.LeadId;
        var note = SalesUseCase.Describe(plan, crm);
        session.Metadata["salesforce-note"] = note;
        await sessions.SaveAsync(session, ct);
        logger.LogInformation("Salesforce use case {UseCase} lead={LeadId} source={Source}", plan.Id, crm.LeadId, crm.Source);
        return note;
    }

    private async Task RecordOnceAsync(ConversationSession session, string kind, CancellationToken ct)
    {
        var key = "conversion-" + kind;
        if (session.Metadata.ContainsKey(key))
        {
            return;
        }

        session.Metadata[key] = "1";
        await analytics.PublishConversionAsync(new ConversionRecord
        {
            SessionId = session.SessionId,
            Kind = kind,
            Company = session.Prospect.Company,
            Email = session.Prospect.Email,
            Product = session.Recommendation?.Title,
            Qualification = session.Prospect.Qualification.ToString(),
            FitScore = session.Prospect.FitScore,
            MeetingId = session.Meeting?.MeetingId,
            PackageId = session.Recommendation?.PackageId
        }, ct);
        await sessions.SaveAsync(session, ct);
    }

    private static string? InferEmailDomain(string? email) =>
        !string.IsNullOrWhiteSpace(email) && email.Contains('@') ? email.Split('@')[^1] : null;

    private async Task<HandoffPacket> CompleteHandoffAsync(ConversationSession session, CancellationToken ct)
    {
        session.Stage = ConversationStage.Handoff;
        session.Prospect.ConsentToContact = true;
        session.Prospect.FitScore = Math.Max(session.Prospect.FitScore, DiscoveryAgent.Score(session.Prospect));
        session.LastQualification ??= icp.Evaluate(session.Prospect, "handoff");

        var crm = await crmConnector.UpsertProspectAsync(session, ct);
        session.CrmLeadId = crm.LeadId;
        session.CrmOpportunityId = crm.OpportunityId;
        session.Metadata["crm-source"] = crm.Source;
        session.Metadata["usecase-sales-handoff"] = crm.LeadId;
        if (!string.IsNullOrWhiteSpace(crm.ContactId))
        {
            session.Prospect.SalesforceContactId = crm.ContactId;
        }
        if (!string.IsNullOrWhiteSpace(crm.AccountId))
        {
            session.Prospect.SalesforceAccountId = crm.AccountId;
        }

        var slack = BuildSlackBriefing(session);
        session.SlackBriefing = slack;
        session.HandoffSummary = BuildSummary(session);

        var packet = new HandoffPacket
        {
            SessionId = session.SessionId,
            Prospect = session.Prospect,
            Recommendation = session.Recommendation,
            Meeting = session.Meeting,
            Qualification = session.LastQualification,
            Summary = session.HandoffSummary,
            TranscriptMarkdown = TeamsEscalation.Transcript(session.Messages),
            Crm = crm,
            Slack = slack,
            HandoffEvent = TeamsEscalation.InitiateEvent,
            TeamsCallUrl = TeamsEscalation.TeamsCallUrl(session.Prospect.Phone)
        };

        await notifier.NotifyAsync(packet, ct);
        session.Metadata["teams-escalation"] = packet.TeamsDelivered ? "delivered" : "archived";
        session.Metadata.Remove("awaiting-handoff-phone");
        session.Metadata.Remove("handoff-wants-call");
        await analytics.PublishHandoffAsync(packet, ct);
        await SaveSellerBriefAsync(session, packet, ct);
        session.Stage = ConversationStage.Closed;
        session.ActiveGoal = session.Meeting is null ? SdrGoal.LiveHandoff : SdrGoal.ClosedWonPath;
        await sessions.SaveAsync(session, ct);
        logger.LogInformation("SDR handoff session={SessionId} lead={LeadId} meeting={Meeting}", session.SessionId, crm.LeadId, session.Meeting?.MeetingId);
        return packet;
    }

    private static SlackBriefing BuildSlackBriefing(ConversationSession session)
    {
        var brief = DescribeForSeller(session);
        return new SlackBriefing
        {
            Channel = session.Metadata.GetValueOrDefault("slackChannel", "#sales-inbound"),
            VipAlert = session.Prospect.IsVipTargetAccount,
            Title = brief.Title,
            Body = brief.ForSeller
        };
    }

    private string BuildHandoffReply(ConversationSession session, HandoffPacket packet)
    {
        _ = packet;
        var name = string.IsNullOrWhiteSpace(session.Prospect.FullName) ? "there" : session.Prospect.FullName.Split(' ')[0];
        var when = session.Meeting is null
            ? string.Empty
            : $" I have booked {session.Meeting.StartUtc.ToLocalTime():dddd d MMMM} at {session.Meeting.StartUtc.ToLocalTime():h:mm tt}.";
        var mail = session.Metadata.GetValueOrDefault("sales-agent-email");
        var mailLine = string.IsNullOrWhiteSpace(mail) ? string.Empty : " " + mail;
        return $"Thank you, {name}.{when}{mailLine}";
    }

    private async Task<ChatResponse> StartBuyerCaseAsync(ConversationSession session, string kind, string message, CancellationToken ct)
    {
        SalesBuyerCase.Begin(session, kind, message);
        return await AdvanceBuyerCaseAsync(session, opening: true, ct);
    }

    private async Task<ChatResponse> ContinueBuyerCaseAsync(ConversationSession session, string message, CancellationToken ct)
    {
        var step = session.Metadata.GetValueOrDefault("buyer-case-ask") ?? "";
        if (!SalesBuyerCase.CaptureAsk(session, step, message))
        {
            var again = SalesBuyerCase.RetryText(step);
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sales", Content = again });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, again, "sales", [], costMonitor.Record("buyer-case", 10, 20));
        }

        return await AdvanceBuyerCaseAsync(session, opening: false, ct);
    }

    private async Task<ChatResponse> AdvanceBuyerCaseAsync(ConversationSession session, bool opening, CancellationToken ct)
    {
        var ask = SalesBuyerCase.NextAsk(session);
        if (ask is not null)
        {
            session.Metadata["buyer-case-ask"] = ask;
            session.Metadata.Remove("buyer-case-ready");
            var reply = opening ? SalesBuyerCase.Opening(session, ask) : SalesBuyerCase.AskText(ask);
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sales", Content = reply });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, reply, "sales", [], costMonitor.Record("buyer-case", 20, 40));
        }

        session.Metadata.Remove("buyer-case-ask");
        if (session.Metadata.GetValueOrDefault("buyer-case") == SalesBuyerCase.Demo)
        {
            return await OfferDemoCalendarAsync(session, SalesBuyerCase.ReadyReply(session), ct);
        }

        session.Metadata["buyer-case-ready"] = "1";
        SalesBuyerCase.ApplyRecommendation(session);
        var ready = SalesBuyerCase.ReadyReply(session);
        session.Stage = ConversationStage.Qualify;
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sales", Content = ready });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, ready, "sales", ["Book a demo", "Talk to sales"], costMonitor.Record("buyer-case", 30, 50));
    }

    private async Task<ChatResponse> OfferDemoCalendarAsync(ConversationSession session, string reply, CancellationToken ct)
    {
        var slots = await scheduler.OfferSlotsAsync(session.Prospect, 6, ct);
        session.OfferedSlots = slots;
        session.Meeting = null;
        session.Stage = ConversationStage.BookMeeting;
        session.ActiveGoal = SdrGoal.BookMeeting;
        session.Metadata["buyer-case-calendar"] = "1";
        session.Metadata.Remove("buyer-case-ask");
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sales", Content = reply });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, reply, "sales", [], costMonitor.Record("demo-calendar", 20, 40));
    }

    private async Task<ChatResponse> ContinueDemoCalendarAsync(ConversationSession session, string message, CancellationToken ct)
    {
        var booked = await scheduler.BookAsync(message, session.Prospect, session.OfferedSlots, ct);
        if (booked is null)
        {
            return await OfferDemoCalendarAsync(session, "Please choose one of the times on the calendar.", ct);
        }

        session.Meeting = booked;
        session.Metadata.Remove("buyer-case-calendar");
        session.Metadata["buyer-case-ready"] = "1";
        session.OfferedSlots = [];
        session.Stage = ConversationStage.Qualify;
        session.ActiveGoal = SdrGoal.BookMeeting;
        var when = $"{booked.StartUtc.ToLocalTime():ddd d MMM, h:mm tt}";
        var reply = SalesBuyerCase.BookedDemoReply(session, when);
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sales", Content = reply });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, reply, "sales", ["Ask another question", "Talk to sales"], costMonitor.Record("demo-booked", 40, 60));
    }

    private async Task<ChatResponse> StartLeadQuestionsAsync(ConversationSession session, string message, CancellationToken ct)
    {
        session.ActiveGoal = SdrGoal.LiveHandoff;
        session.Metadata.Remove("lead-form-open");
        session.Metadata.Remove("handoff-need");
        if (TeamsEscalation.WantsVoiceCall(message))
        {
            session.Metadata["handoff-wants-call"] = "1";
        }

        if (NextLeadQuestion(session) is null)
        {
            return await FinishLeadQuestionsAsync(session, ct);
        }

        var question = NextLeadQuestion(session)!;
        session.Metadata["lead-ask"] = question;
        var reply = "I can connect you with the sales team. " + LeadQuestionText(question);
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = reply });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, reply, "handoff", [], costMonitor.Record("lead-ask", 20, 40));
    }

    private async Task<ChatResponse> ContinueLeadQuestionsAsync(ConversationSession session, string message, CancellationToken ct)
    {
        var step = session.Metadata.GetValueOrDefault("lead-ask") ?? "";
        if (IsHandoffIntent(message) || TeamsEscalation.WantsHuman(message))
        {
            var again = LeadQuestionText(step);
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = again });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, again, "handoff", [], costMonitor.Record("lead-ask", 10, 20));
        }

        if (!CaptureLeadAnswer(session, step, message))
        {
            var again = LeadQuestionRetry(step);
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = again });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, again, "handoff", [], costMonitor.Record("lead-ask", 10, 20));
        }

        var next = NextLeadQuestion(session);
        if (next is null)
        {
            return await FinishLeadQuestionsAsync(session, ct);
        }

        session.Metadata["lead-ask"] = next;
        var reply = LeadQuestionText(next);
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = reply });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, reply, "handoff", [], costMonitor.Record("lead-ask", 10, 20));
    }

    private async Task<ChatResponse> FinishLeadQuestionsAsync(ConversationSession session, CancellationToken ct)
    {
        session.Metadata.Remove("lead-ask");
        session.Metadata.Remove("lead-form-open");
        session.Prospect.ConsentToContact = true;
        return await OfferHandoffCalendarAsync(session, "Thank you. Please choose a time from the calendar. I will send your details and the chosen time to the sales team.", ct);
    }

    private async Task<ChatResponse> OfferHandoffCalendarAsync(ConversationSession session, string reply, CancellationToken ct)
    {
        var slots = await scheduler.OfferSlotsAsync(session.Prospect, 6, ct);
        session.OfferedSlots = slots;
        session.Meeting = null;
        session.Stage = ConversationStage.BookMeeting;
        session.ActiveGoal = SdrGoal.BookMeeting;
        session.Metadata["handoff-calendar"] = "1";
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = reply });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, reply, "handoff", [], costMonitor.Record("handoff-calendar", 20, 40));
    }

    private async Task<ChatResponse> ContinueHandoffCalendarAsync(ConversationSession session, string message, CancellationToken ct)
    {
        var booked = await scheduler.BookAsync(message, session.Prospect, session.OfferedSlots, ct);
        if (booked is null)
        {
            return await OfferHandoffCalendarAsync(session, "Please choose one of the times on the calendar.", ct);
        }

        session.Meeting = booked;
        session.Metadata.Remove("handoff-calendar");
        session.OfferedSlots = [];
        var packet = await CompleteHandoffAsync(session, ct);
        await EmailSalesAgentAsync(session, packet, ct);
        var reply = BuildHandoffReply(session, packet);
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = reply });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, reply, "handoff", ["Ask another question", "Start over"], costMonitor.Record("handoff", 80, 120), ready: true);
    }

    private static string? NextLeadQuestion(ConversationSession session)
    {
        if (string.IsNullOrWhiteSpace(session.Prospect.FullName))
        {
            return "name";
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Email) || !session.Prospect.Email.Contains('@'))
        {
            return "email";
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            return "company";
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Phone))
        {
            return "phone";
        }

        if (!session.Metadata.ContainsKey("handoff-need"))
        {
            return "need";
        }

        return null;
    }

    private static string LeadQuestionText(string step) => step switch
    {
        "email" => "What is your work email?",
        "company" => "Which company are you with?",
        "phone" => "What phone number should the team use?",
        "need" => "What would you like the sales team to cover?",
        _ => "May I have your full name?"
    };

    private static string LeadQuestionRetry(string step) => step switch
    {
        "email" => "Please share your work email.",
        "company" => "Please share your company name.",
        "phone" => "Please share the phone number the team should use.",
        "need" => "Please share what you would like the sales team to cover.",
        _ => "Please share your full name."
    };

    private static bool CaptureLeadAnswer(ConversationSession session, string step, string message)
    {
        var text = message.Trim();
        if (text.Length == 0)
        {
            return false;
        }

        var email = text.Contains('@') ? text.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(part => part.Contains('@')) : null;
        if (!string.IsNullOrWhiteSpace(email) && email.Contains('@'))
        {
            session.Prospect.Email = email.Trim().TrimEnd('.', ',');
        }

        var phone = TeamsEscalation.FindPhone(text);
        if (!string.IsNullOrWhiteSpace(phone))
        {
            session.Prospect.Phone = text.Trim().Length <= 32 ? text.Trim() : phone;
        }

        if (step == "name")
        {
            var name = NameFromAnswer(text);
            if (name is null)
            {
                return false;
            }

            session.Prospect.FullName = name;
            return true;
        }

        if (step == "email")
        {
            ClearGuessedCompany(session);
            return !string.IsNullOrWhiteSpace(session.Prospect.Email) && session.Prospect.Email.Contains('@');
        }

        if (step == "company")
        {
            if (text.Contains('@') || text.Length > 80)
            {
                return false;
            }

            session.Prospect.Company = CompanyFromAnswer(text);
            return !string.IsNullOrWhiteSpace(session.Prospect.Company);
        }

        if (step == "phone")
        {
            return !string.IsNullOrWhiteSpace(session.Prospect.Phone);
        }

        if (step == "need")
        {
            if (text.Length is < 3 or > 240 || text.Contains('@'))
            {
                return false;
            }

            session.Prospect.PainPoint = text.Trim().TrimEnd('.');
            session.Metadata["handoff-need"] = "1";
            return true;
        }

        return false;
    }

    private static void ClearGuessedCompany(ConversationSession session)
    {
        var email = session.Prospect.Email;
        var company = session.Prospect.Company;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(company) || !email.Contains('@'))
        {
            return;
        }

        var host = email.Split('@')[^1].Split('.')[0];
        if (company.Equals(host, StringComparison.OrdinalIgnoreCase))
        {
            session.Prospect.Company = null;
        }
    }

    private static string CompanyFromAnswer(string text)
    {
        var cleaned = text.Trim().TrimEnd('.', ',');
        foreach (var prefix in new[] { "i work at ", "i work for ", "our company is ", "my company is ", "we are " })
        {
            if (cleaned.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                cleaned = cleaned[prefix.Length..].Trim();
                break;
            }
        }

        return cleaned;
    }

    private static string? NameFromAnswer(string text)
    {
        var cleaned = text.Trim();
        if (cleaned.StartsWith("my name is ", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned["my name is ".Length..].Trim();
        }
        else if (cleaned.StartsWith("i am ", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned["i am ".Length..].Trim();
        }
        else if (cleaned.StartsWith("i'm ", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned["i'm ".Length..].Trim();
        }

        if (cleaned.Contains('@') || cleaned.Length is < 2 or > 80 || !cleaned.Any(char.IsLetter))
        {
            return null;
        }

        return cleaned.TrimEnd('.', ',');
    }

    private async Task<ChatResponse> SubmitLeadFormAsync(ConversationSession session, LeadFormDetails form, CancellationToken ct)
    {
        var name = TrimField(form.FullName, 80);
        var emailAddress = TrimField(form.Email, 120);
        var company = TrimField(form.Company, 80);
        var phone = TrimField(form.Phone, 32);
        var need = TrimField(form.Need, 240);
        var wantsCall = session.Metadata.ContainsKey("handoff-wants-call");

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(emailAddress) || !emailAddress.Contains('@')
            || string.IsNullOrWhiteSpace(company) || (wantsCall && string.IsNullOrWhiteSpace(phone)))
        {
            session.Metadata["lead-form-open"] = "1";
            if (!string.IsNullOrWhiteSpace(name)) session.Prospect.FullName = name;
            if (!string.IsNullOrWhiteSpace(emailAddress)) session.Prospect.Email = emailAddress;
            if (!string.IsNullOrWhiteSpace(company)) session.Prospect.Company = company;
            if (!string.IsNullOrWhiteSpace(phone)) session.Prospect.Phone = phone;
            if (!string.IsNullOrWhiteSpace(need)) session.Prospect.PainPoint = need;
            var missing = wantsCall && string.IsNullOrWhiteSpace(phone)
                ? "Please add your name, work email, company, and the phone number the person should call."
                : "Please add your name, work email, and company, then submit again.";
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = missing });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, missing, "handoff", [], costMonitor.Record("lead-form", 10, 20));
        }

        if (!string.IsNullOrWhiteSpace(phone))
        {
            var normalized = TeamsEscalation.FindPhone(phone);
            if (normalized is null)
            {
                session.Metadata["lead-form-open"] = "1";
                session.Prospect.FullName = name;
                session.Prospect.Email = emailAddress;
                session.Prospect.Company = company;
                const string badPhone = "That phone number does not look complete. Please correct it and submit again.";
                session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = badPhone });
                await sessions.SaveAsync(session, ct);
                return ToResponse(session, badPhone, "handoff", [], costMonitor.Record("lead-form", 10, 20));
            }

            phone = normalized;
        }

        session.Prospect.FullName = name;
        session.Prospect.Email = emailAddress;
        session.Prospect.Company = company;
        session.Prospect.Phone = string.IsNullOrWhiteSpace(phone) ? session.Prospect.Phone : phone;
        if (!string.IsNullOrWhiteSpace(need))
        {
            session.Prospect.PainPoint = need;
        }

        session.Prospect.ConsentToContact = true;
        session.Metadata.Remove("lead-form-open");
        var submitted = session.Messages.LastOrDefault(message => message.Role == "user");
        if (submitted is not null)
        {
            submitted.Content = $"Submitted the connect form for {name} at {company}, {emailAddress}"
                + (string.IsNullOrWhiteSpace(phone) ? "." : $", {phone}.");
        }

        if (NextLeadQuestion(session) is { } nextQuestion)
        {
            session.Metadata["lead-ask"] = nextQuestion;
            var ask = LeadQuestionText(nextQuestion);
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = ask });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, ask, "handoff", [], costMonitor.Record("lead-ask", 20, 40));
        }

        return await FinishLeadQuestionsAsync(session, ct);
    }

    private async Task EmailSalesAgentAsync(ConversationSession session, HandoffPacket packet, CancellationToken ct)
    {
        var inbox = SalesHandoffEmail.Inbox(FirstNonEmpty(_options.SalesTeamNotifyEmail, _options.GraphMailboxUser));
        var result = await email.SendAsync(new OutboundEmailMessage
        {
            To = inbox,
            Subject = SalesHandoffEmail.Subject(session),
            BodyText = SalesHandoffEmail.Text(session, packet.TranscriptMarkdown),
            BodyHtml = SalesHandoffEmail.Html(session, packet.TranscriptMarkdown)
        }, ct);

        session.Metadata["sales-agent-email"] = result.Sent
            ? "I have sent your details and the chosen time to the sales team."
            : "I have prepared your details and the chosen time for the sales team.";
        logger.LogInformation("Sales agent email session={SessionId} to={Inbox} sent={Sent}", session.SessionId, inbox, result.Sent);
    }

    private static string? TrimField(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return text.Length <= max ? text : text[..max];
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private async Task<ChatResponse> AskForCallNumberAsync(ConversationSession session, CancellationToken ct)
    {
        session.Stage = ConversationStage.Handoff;
        session.ActiveGoal = SdrGoal.LiveHandoff;
        session.Metadata["awaiting-handoff-phone"] = "1";
        session.Metadata["handoff-wants-call"] = "1";
        const string need = "I can pass this to a person in Microsoft Teams. What phone number should they call?";
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sdr", Content = need });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, need, "sdr", [], costMonitor.Record("handoff-phone", 20, 30));
    }

    private async Task<ChatResponse> ContinuePhoneHandoffAsync(ConversationSession session, string message, CancellationToken ct)
    {
        var phone = TeamsEscalation.FindPhone(message);
        if (string.IsNullOrWhiteSpace(phone))
        {
            const string again = "Please send the phone number the Teams agent should call.";
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sdr", Content = again });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, again, "sdr", [], costMonitor.Record("handoff-phone", 20, 20));
        }

        session.Prospect.Phone = phone;
        if (string.IsNullOrWhiteSpace(session.Prospect.Email) || string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            session.Metadata.Remove("awaiting-handoff-phone");
            var missing = string.IsNullOrWhiteSpace(session.Prospect.Email) ? "your **work email**" : "your **company name**";
            var need = $"Thanks. Please share {missing} so I can hand this to Teams.";
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sdr", Content = need });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, need, "sdr", [], costMonitor.Record("handoff-precheck", 20, 30));
        }

        var packet = await CompleteHandoffAsync(session, ct);
        var reply = BuildHandoffReply(session, packet);
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = reply });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, reply, "handoff", ["Ask another question", "Start over"], costMonitor.Record("handoff", 80, 120), ready: true);
    }

    private async Task SaveSellerBriefAsync(ConversationSession session, HandoffPacket packet, CancellationToken ct)
    {
        var brief = DescribeForSeller(session);
        var root = Path.GetFullPath(Path.Combine(_options.AnalyticsPath, "handoff-briefs"));
        Directory.CreateDirectory(root);
        var payload = new
        {
            packet.SessionId,
            Kind = session.Prospect.IsExistingCustomer ? "existing-customer" : "new-customer",
            brief.Title,
            brief.ForSeller,
            Company = session.Prospect.Company,
            Email = session.Prospect.Email,
            Phone = session.Prospect.Phone,
            TeamsCallUrl = packet.TeamsCallUrl,
            TeamsDelivered = packet.TeamsDelivered,
            HandoffEvent = packet.HandoffEvent,
            Transcript = packet.TranscriptMarkdown,
            LeadId = packet.Crm?.LeadId,
            ContactId = packet.Crm?.ContactId,
            AccountId = packet.Crm?.AccountId,
            packet.CreatedAt
        };
        await File.WriteAllTextAsync(
            Path.Combine(root, $"{packet.SessionId}.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }),
            ct);
    }

    private static (string Title, string ForSeller) DescribeForSeller(ConversationSession session)
    {
        var p = session.Prospect;
        var kind = p.IsExistingCustomer ? "Existing customer" : "New customer";
        var asked = string.Join(" | ", session.Messages
            .Where(m => m.Role == "user" && !IsHandoffIntent(m.Content))
            .Select(m => Trim(m.Content, 140))
            .TakeLast(4));
        if (string.IsNullOrWhiteSpace(asked))
        {
            asked = "Asked to speak with sales.";
        }
        var title = p.IsVipTargetAccount
            ? $"VIP {kind.ToLowerInvariant()}: {p.Company}"
            : $"{kind}: {p.Company}";
        var seller = $"""
                      {kind} handoff
                      Who: {p.FullName ?? "name not given"} <{p.Email}> at {p.Company}
                      Interest: {p.Interest} · Segment: {p.Segment} · Fit: {p.FitScore} · {p.Qualification}
                      What they asked: {Trim(asked, 240)}
                      Pain: {p.PainPoint ?? "not stated"} · Timeline: {p.Timeline ?? "not stated"} · Size: {p.CompanySize ?? "not stated"}
                      First call: {FirstCall(p)}
                      Open: {OpenQuestions(p)}
                      Package: {session.Recommendation?.Title ?? "not chosen yet"}
                      Meeting: {(session.Meeting is null ? "not booked" : session.Meeting.SlotId == "calendly-pending" ? "Calendly — waiting for the time" : session.Meeting.StartUtc.ToString("u"))}
                      Owner: {p.TargetAccountOwner ?? "Inbound queue"}
                      """;
        return (title, seller.Trim());
    }

    private static string FirstCall(ProspectProfile p)
    {
        if (p.IsExistingCustomer)
        {
            return "Open with the health problems already on the account, then offer the one fix they can start this month.";
        }

        return p.Interest switch
        {
            VendorFocus.Planview => "Confirm the PMO pain, then show AdaptiveWork against the work they described. Do not start with a catalogue.",
            VendorFocus.Salesforce => "Confirm who sells today and where leads stall, then show Agentforce on that step.",
            VendorFocus.Both => "Ask which motion hurts more this quarter, Salesforce pipeline or Planview delivery, and stay on that one.",
            _ => "Ask what they hoped the product would change, then recommend one package. Leave licensing for the second call."
        };
    }

    private static string OpenQuestions(ProspectProfile p)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(p.PainPoint)) missing.Add("pain");
        if (string.IsNullOrWhiteSpace(p.Timeline)) missing.Add("timeline");
        if (string.IsNullOrWhiteSpace(p.CompanySize)) missing.Add("company size");
        if (p.Interest == VendorFocus.Unknown) missing.Add("Salesforce vs Planview");
        return missing.Count == 0 ? "Enough to open the call." : "Still need " + string.Join(", ", missing) + ".";
    }

    private static string Trim(string text, int max) =>
        text.Length <= max ? text : text[..max].TrimEnd() + "…";

    private static string BuildSummary(ConversationSession session)
    {
        var p = session.Prospect;
        var rec = session.Recommendation;
        return $"""
                Prospect: {p.FullName ?? "Unknown"} <{p.Email ?? "n/a"}>
                Company: {p.Company ?? "n/a"} ({p.CompanySize ?? "size unknown"}) · VIP={p.IsVipTargetAccount}
                Interest: {p.Interest} | Segment: {p.Segment} | Qual: {p.Qualification}
                Pain: {p.PainPoint ?? "n/a"}
                Timeline: {p.Timeline ?? "n/a"} | Campaign: {p.CampaignSource ?? "direct"}
                Fit score: {p.FitScore}
                Meeting: {(session.Meeting is null ? "n/a" : $"{session.Meeting.StartUtc:u} {session.Meeting.Owner}")}
                Recommendation: {(rec is null ? "n/a" : $"{rec.Title} [{rec.PackageId}] list={rec.Currency} {rec.ListPriceMonthly}")}
                Planview: {p.PlanviewContextSummary ?? "n/a"}
                """;
    }

    private static string BuildTranscript(ConversationSession session) =>
        string.Join("\n\n", session.Messages.Select(m => $"**{m.Role}**{(m.Agent is null ? "" : $"/{m.Agent}")}: {m.Content}"));

    private static bool IsAfterHours()
    {
        var hour = DateTimeOffset.Now.Hour;
        return hour < 8 || hour >= 18;
    }

    private static bool IsHandoffIntent(string message)
    {
        var lower = message.ToLowerInvariant();
        // Tenant/org connect is not a sales handoff
        if (lower.Contains("connect salesforce") || lower.Contains("connect planview") ||
            lower.Contains("connect your salesforce") || lower.Contains("connect your planview") ||
            lower.Contains("connect my org") || lower.Contains("connect my tenant") ||
            lower.Contains("connect tenant") || lower.Contains("admin consent") ||
            lower.Contains("link salesforce") || lower.Contains("link planview") ||
            (lower.Contains("connect") && (lower.Contains("tenant") || lower.Contains("org") || lower.Contains("gmail"))))
        {
            return false;
        }

        return lower.Contains("talk to sales")
               || lower.Contains("connect me with sales")
               || lower.Contains("connect me to sales")
               || lower.Contains("speak to a human")
               || lower.Contains("speak to sales")
               || lower.Contains("contact sales")
               || lower.Contains("handoff")
               || lower.Contains("account manager")
               || lower.Contains("talk to my account manager")
               || lower.Contains("talk to sales instead")
               || lower.Contains("revert to sales")
               || lower.Contains("hand off")
               || TeamsEscalation.WantsHuman(message);
    }

    private static bool IsEmailIntent(string message)
    {
        var lower = message.ToLowerInvariant();
        return lower.Contains("email me")
               || lower.Contains("send me an email")
               || lower.Contains("email a summary")
               || lower.Contains("email summary")
               || lower.Contains("send email")
               || lower.Contains("email our sales")
               || lower.Contains("email sales");
    }

    private static bool IsExplicitSalesHandoff(string message)
    {
        var lower = message.ToLowerInvariant();
        return lower.Contains("talk to sales")
               || lower.Contains("talk to sales instead")
               || lower.Contains("account manager")
               || lower.Contains("handoff")
               || lower.Contains("hand off")
               || lower.Contains("revert to sales")
               || lower.Contains("contact sales")
               || lower.Contains("speak to sales")
               || lower.Contains("speak to a human")
               || lower.Contains("connect me with sales")
               || lower.Contains("connect me to sales")
               || TeamsEscalation.WantsHuman(message);
    }

    private async Task<ChatResponse> SendSalesEmailAsync(ConversationSession session, string userMessage, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(session.Prospect.Email))
        {
            var need = "I can email a summary in real time. Please share your **work email** (and company if you haven't).";
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sdr", Content = need });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, need, "sdr", ["Book a meeting", "Talk to sales"], costMonitor.Record("email-precheck", 20, 30));
        }

        var summary = BuildSummary(session);
        var to = session.Prospect.Email!;
        var cc = string.IsNullOrWhiteSpace(_options.SalesTeamNotifyEmail) ? null : _options.SalesTeamNotifyEmail;
        var result = await email.SendAsync(new OutboundEmailMessage
        {
            To = to,
            Cc = cc,
            Subject = $"SalesBasic follow-up — {session.Prospect.Company ?? "your conversation"}",
            BodyText = $"""
                Hi {(session.Prospect.FullName ?? "there")},

                Here's a summary from your SalesBasic conversation:

                {summary}

                Next steps: reply to this email, or ask me in chat to book a meeting / talk to sales.

                — {_options.ProductName}
                """
        }, ct);

        var reply = result.Sent
            ? $"**Email sent.** {result.Summary}"
            : $"**Email not delivered via Graph** — {result.Summary}\n\nI can still **book a meeting** or **talk to sales** (Salesforce Lead/Contact).";
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "sdr", Content = reply });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, reply, "sdr",
            ["Book a meeting", "Talk to sales", "What is Agentforce?"],
            costMonitor.Record("email", 40, 60));
    }

    private static bool IsMeetingIntent(string message)
    {
        var lower = message.ToLowerInvariant();
        return lower.Contains("book a meeting")
               || lower.Contains("schedule a meeting")
               || lower.Contains("book time")
               || lower.Contains("available slot")
               || lower.Contains("recover meeting")
               || lower.Contains("i booked")
               || lower.Contains("booked it")
               || lower.Contains("booked on calendly");
    }

    private static bool IsSlotChoice(ConversationSession session, string message) =>
        session.OfferedSlots.Any(s =>
            message.Equals(s.Label, StringComparison.OrdinalIgnoreCase)
            || message.Contains(s.Id, StringComparison.OrdinalIgnoreCase)
            || message.Contains(s.Label.Split('·')[0].Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool IsDeflectIntent(string message)
    {
        var lower = message.ToLowerInvariant();
        return lower.Contains("i'm a student")
               || lower.Contains("looking for a job")
               || lower.Contains("internship")
               || lower.Contains("homework");
    }

    private static bool LooksLikeFormFollowUp(string message)
    {
        var lower = message.ToLowerInvariant();
        return lower.Contains("submitted a demo form")
               || lower.Contains("submitted the form")
               || lower.Contains("just filled the contact form")
               || lower.Contains("i submitted a demo form");
    }

    private static bool LooksLikeOutboundHandoff(string message)
    {
        var lower = message.ToLowerInvariant();
        return lower.Contains("from your email")
               || lower.Contains("clicked your outbound")
               || lower.Contains("saw your linkedin ad")
               || lower.Contains("from the ad");
    }

    private static bool LooksLikeNurture(string message)
    {
        var lower = message.ToLowerInvariant();
        return lower.Contains("maybe later")
               || lower.Contains("just browsing")
               || lower.Contains("send me content")
               || lower.Contains("whitepaper");
    }

    private async Task AlertSalesAsync(ConversationSession session, string message, CancellationToken ct)
    {
        try
        {
            var text = message.Length > 280 ? message[..280] : message;
            await notifier.NotifyEventAsync(new SalesTeamAlert
            {
                Kind = "chat",
                Title = $"Inbound · {session.Prospect.Company ?? session.Prospect.Email ?? "new chat"}",
                Body = text,
                SessionId = session.SessionId,
                CustomerKey = session.Prospect.BoundCustomerKey,
                CustomerName = session.Prospect.Company
            }, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Sales team alert skipped for {SessionId}", session.SessionId);
        }
    }

    private static bool ShouldSuggest(AgentResult result)
    {
        if (result.Agent is not ("knowledge" or "pitch" or "licensing"))
        {
            return false;
        }

        if (result.ConnectActions.Count > 0 || result.MeetingSlots.Count > 0 || result.Meeting is not null)
        {
            return false;
        }

        return !result.QuickReplies.Any(q =>
            q.Contains("Connect", StringComparison.OrdinalIgnoreCase)
            || q.Equals("Salesforce", StringComparison.OrdinalIgnoreCase)
            || q.Equals("Planview", StringComparison.OrdinalIgnoreCase)
            || q.Contains("Both Salesforce", StringComparison.OrdinalIgnoreCase));
    }

    private static string? PreviousUserQuestion(ConversationSession session, string current)
    {
        string? prior = null;
        foreach (var message in session.Messages)
        {
            if (!string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(message.Content.Trim(), current.Trim(), StringComparison.Ordinal))
            {
                continue;
            }

            prior = message.Content;
        }

        return prior;
    }

    private static bool LooksLikeQuestion(string lower) =>
        lower.Contains('?') || lower.Contains('؟') || lower.StartsWith("what") || lower.StartsWith("how") || lower.StartsWith("ask about")
        || lower.StartsWith("apa") || lower.StartsWith("bagaimana") || lower.StartsWith("boleh") || lower.Contains(" کیا") || lower.StartsWith("کیا");

    private static int Priority(string name) => name switch
    {
        "discovery" => 1,
        "tenant" => 2,
        "knowledge" => 3,
        "pitch" => 4,
        "recommendation" => 5,
        "licensing" => 6,
        "meeting" => 7,
        "nurture" => 8,
        _ => 9
    };

    private static int EstimateTokens(string text) => Math.Max(1, text.Length / 4);

    private static string LimitForChannel(string text, bool spoken)
    {
        var limited = SalesReplyStyle.Limit(text, detailed: false);
        if (!spoken || text.Length <= 420)
        {
            return spoken && text.Length <= 420 ? text.Trim() : limited;
        }

        var flat = string.Join(' ', text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries).Select(part => part.Trim()));
        if (flat.Length <= 420)
        {
            return flat;
        }

        var end = flat.LastIndexOfAny(['.', '!', '?', '۔'], 419);
        return end >= 40 ? flat[..(end + 1)].Trim() : limited;
    }

    private async Task<BuyerMemory?> LoadBuyerMemoryAsync(ConversationSession session, string? buyerEmail, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(session.Prospect.Email) && !string.IsNullOrWhiteSpace(buyerEmail))
        {
            session.Prospect.Email = buyerEmail.Trim();
        }

        BuyerMemory? memory = null;
        foreach (var key in MemoryKeys(session))
        {
            memory = await memories.FindAsync(key, ct);
            if (memory is not null)
            {
                break;
            }
        }

        if (memory is null)
        {
            session.Metadata["buyer-context"] = BuyerConversation.PromptContext(session, null);
            return null;
        }

        BuyerConversation.Apply(memory, session);
        session.Metadata["buyer-summary"] = memory.Summary;
        session.Metadata["buyer-context"] = BuyerConversation.PromptContext(session, memory);
        return memory;
    }

    private async Task PersistBuyerMemoryAsync(string sessionId, CancellationToken ct)
    {
        var session = await sessions.FindAsync(sessionId, ct);
        if (session is not null)
        {
            await PersistBuyerMemoryAsync(session, ct);
        }
    }

    private async Task PersistBuyerMemoryAsync(ConversationSession session, CancellationToken ct)
    {
        BuyerMemory? existing = null;
        foreach (var key in MemoryKeys(session))
        {
            existing = await memories.FindAsync(key, ct);
            if (existing is not null)
            {
                break;
            }
        }

        var memory = BuyerConversation.Capture(existing, session);
        await memories.SaveAsync(memory, ct);

        var sessionKey = "session:" + session.SessionId;
        if (!string.Equals(memory.MemoryKey, sessionKey, StringComparison.OrdinalIgnoreCase))
        {
            var sessionCopy = BuyerConversation.Capture(existing, session);
            sessionCopy.MemoryKey = sessionKey;
            await memories.SaveAsync(sessionCopy, ct);
        }

        session.Metadata["buyer-summary"] = memory.Summary;
        session.Metadata["buyer-context"] = BuyerConversation.PromptContext(session, memory);
        await sessions.SaveAsync(session, ct);
    }

    private static IEnumerable<string> MemoryKeys(ConversationSession session)
    {
        var email = BuyerConversation.EmailKey(session.Prospect.Email);
        if (email is not null)
        {
            yield return email;
        }

        if (!string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            yield return "company:" + session.Prospect.Company.Trim().ToLowerInvariant();
        }

        yield return "session:" + session.SessionId;
    }

    private async Task RememberLeadAsync(ConversationSession session, string message, CancellationToken ct)
    {
        if (!session.Metadata.ContainsKey("agone-note"))
        {
            var insight = AgOneInsight.For(message, session.Prospect);
            if (!string.IsNullOrWhiteSpace(insight))
            {
                session.Metadata["agone-note"] = insight;
            }
        }

        if (session.Prospect.EmployeeCount is null)
        {
            return;
        }

        if (session.Prospect.EmployeeCount < QualifyLead.MinimumEmployees)
        {
            session.Metadata.TryAdd("qualify-note", $"{session.Prospect.Company ?? "This company"} has {session.Prospect.EmployeeCount} people, under the 500 needed for a Salesforce Contact.");
            return;
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            session.Metadata.TryAdd("qualify-note", $"A company of {session.Prospect.EmployeeCount} people meets the 500 bar. Tell me the company name and I will create the Salesforce Contact.");
            return;
        }

        if (session.Metadata.ContainsKey("qualified-crm"))
        {
            return;
        }

        session.Prospect.ConsentToContact = true;
        session.HandoffSummary = string.Join(" ", new[]
        {
            $"Qualified lead. {session.Prospect.Company} has {session.Prospect.EmployeeCount} people.",
            $"Interest: {session.Prospect.Interest}.",
            string.IsNullOrWhiteSpace(session.Prospect.PainPoint) ? null : $"Pain: {session.Prospect.PainPoint}.",
            string.IsNullOrWhiteSpace(session.Prospect.Email) ? null : $"Email: {session.Prospect.Email}.",
            session.Metadata.GetValueOrDefault("survey-context")
        }.Where(part => !string.IsNullOrWhiteSpace(part)));
        var crm = await crmConnector.UpsertProspectAsync(session, ct);
        session.CrmLeadId ??= crm.LeadId;
        if (!string.IsNullOrWhiteSpace(crm.ContactId))
        {
            session.Prospect.SalesforceContactId = crm.ContactId;
        }

        session.Metadata["qualified-crm"] = crm.ContactId ?? crm.LeadId;
        session.Metadata["qualify-note"] = $"{session.Prospect.Company} qualifies with {session.Prospect.EmployeeCount} people. I created the Salesforce Contact.";
    }

    private static string WithLeadNotes(ConversationSession session, string reply)
    {
        var extras = new List<string>();
        if (session.Metadata.ContainsKey("lead-ask")
            || session.Metadata.ContainsKey("buyer-case")
            || session.ActiveGoal == SdrGoal.LiveHandoff)
        {
            return reply;
        }

        if (session.Metadata.TryGetValue("qualify-note", out var qualify) && session.Metadata.TryAdd("qualify-note-shown", "1"))
        {
            var lead = reply.Trim();
            if (lead.StartsWith("Thanks", StringComparison.OrdinalIgnoreCase)
                || lead.StartsWith("You are a priority account", StringComparison.OrdinalIgnoreCase)
                || lead.StartsWith("Hi.", StringComparison.OrdinalIgnoreCase))
            {
                reply = qualify;
            }
            else
            {
                extras.Add(qualify);
            }
        }

        var language = session.Metadata.GetValueOrDefault("language") ?? "en";
        if (language == "en"
            && session.Metadata.TryGetValue("agone-note", out var insight)
            && !reply.Contains("AG ONE", StringComparison.OrdinalIgnoreCase)
            && session.Metadata.TryAdd("agone-note-shown", "1"))
        {
            extras.Add(insight);
        }

        if (extras.Count == 0)
        {
            return reply;
        }

        var combined = $"{reply.Trim()} {string.Join(" ", extras)}".Trim();
        if (combined.Length <= 480)
        {
            return combined;
        }

        var note = extras.FirstOrDefault(item => item.Contains("Salesforce Contact", StringComparison.OrdinalIgnoreCase)) ?? extras[0];
        var head = SalesReplyStyle.Limit(reply, detailed: false);
        var sentenceEnd = head.LastIndexOfAny(['.', '!', '?']);
        if (sentenceEnd >= 40)
        {
            head = head[..(sentenceEnd + 1)];
        }

        combined = $"{head} {note}".Trim();
        return combined.Length <= 480 ? combined : head;
    }

    private static string PresentReply(ConversationSession session, string reply, string agent)
    {
        var lastUser = session.Messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase))?.Content;
        var detailed = SalesReplyStyle.WantsMoreDetail(lastUser);
        var spoken = string.Equals(session.Metadata.GetValueOrDefault("channel"), "voice", StringComparison.OrdinalIgnoreCase);
        var language = session.Metadata.GetValueOrDefault("language") ?? "en";
        var product = agent is "knowledge" or "pitch" or "licensing" or "recommendation";
        var body = SalesReplyStyle.AsPlainChat(reply);
        if (product && !detailed)
        {
            body = LimitForChannel(body, spoken || language != "en");
        }

        var combined = ConversationGuard.CleanReply(WithLeadNotes(session, body), language);
        var budget = spoken || language != "en" ? 520 : 480;
        if (!product || detailed || combined.Length <= budget
            || combined.Contains("qualifies", StringComparison.OrdinalIgnoreCase)
            || combined.Contains("not created", StringComparison.OrdinalIgnoreCase))
        {
            return combined;
        }

        return LimitForChannel(combined, spoken);
    }

    private static ChatResponse ToResponse(
        ConversationSession session,
        string reply,
        string agent,
        IReadOnlyList<string> quickReplies,
        GovernanceSnapshot governance,
        bool ready = false) => new()
    {
        SessionId = session.SessionId,
        Stage = session.Stage,
        ActiveGoal = session.ActiveGoal,
        Reply = PresentReply(session, reply, agent),
        Agent = agent,
        QuickReplies = quickReplies,
        Prospect = session.Prospect,
        Recommendation = session.Recommendation,
        Qualification = session.LastQualification,
        MeetingSlots = session.OfferedSlots,
        Meeting = session.Meeting,
        SchedulingUrl = session.Meeting is null ? session.Metadata.GetValueOrDefault("schedulingUrl") : null,
        CrmLeadId = session.CrmLeadId,
        ReadyForHandoff = ready || session.Prospect.FitScore >= 60,
        VipAlert = session.Prospect.IsVipTargetAccount,
        Governance = governance,
        Deal = DealSignalAdvisor.Read(session),
        Play = SalesPlayAdvisor.Read(session),
        LeadForm = LeadFormFor(session)
    };

    private static LeadFormView? LeadFormFor(ConversationSession session)
    {
        if (!session.Metadata.ContainsKey("lead-form-open"))
        {
            return null;
        }

        return new LeadFormView
        {
            Open = true,
            Title = "Connect to a person",
            FullName = session.Prospect.FullName,
            Email = session.Prospect.Email,
            Company = session.Prospect.Company,
            Phone = session.Prospect.Phone,
            Need = session.Prospect.PainPoint
        };
    }

    private async Task<ChatResponse> HandlePlayAsync(ConversationSession session, string kind, CancellationToken ct)
    {
        string? leadLine = null;
        if (kind == "expand")
        {
            var foot = await LoadFootprintAsync(session, ct);
            var skus = await catalogue.GetAllAsync(ct);
            var pick = SalesPlayAdvisor.Choose(skus, foot, session.Prospect);
            SalesPlayAdvisor.Remember(session, foot, pick);
            session.Prospect.FitScore = Math.Max(session.Prospect.FitScore, 60);
            if (!string.IsNullOrWhiteSpace(session.Prospect.Email) && !string.IsNullOrWhiteSpace(session.Prospect.Company))
            {
                var crm = await crmConnector.UpsertProspectAsync(session, ct);
                session.CrmLeadId = crm.LeadId;
                session.Metadata["play-lead"] = crm.LeadId;
                if (!string.IsNullOrWhiteSpace(crm.ContactId))
                {
                    session.Prospect.SalesforceContactId = crm.ContactId;
                }

                leadLine = $"Lead `{crm.LeadId}` is with the seller" + (string.IsNullOrWhiteSpace(crm.ContactId) ? "." : $", Contact `{crm.ContactId}`.");
                var play = SalesPlayAdvisor.Read(session);
                await notifier.NotifyEventAsync(new SalesTeamAlert
                {
                    Kind = "expansion",
                    Title = $"Usage recommendation · {session.Prospect.Company}",
                    Body = $"{play.PackageTitle}. {play.PackageWhy}",
                    SessionId = session.SessionId,
                    CustomerName = session.Prospect.Company
                }, ct);
                await SavePlayBriefAsync(session, play, foot, leadLine, ct);
            }

            var ready = SalesPlayAdvisor.Read(session);
            var reply = SalesPlayAdvisor.FormatExpansion(ready, foot, leadLine);
            session.Messages.Add(new ChatMessage
            {
                Role = "assistant",
                Agent = "play",
                Content = reply,
                QuickReplies = ["Build the mutual close plan", "Book a meeting", "Show the buying group"]
            });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, reply, "play", ["Build the mutual close plan", "Book a meeting", "Show the buying group"], costMonitor.Record("play", 40, 80), ready: session.CrmLeadId is not null);
        }

        var board = SalesPlayAdvisor.Read(session);
        var text = SalesPlayAdvisor.Format(board, kind == "close" ? "close" : "buying");
        var chips = kind == "close"
            ? new[] { "Book a meeting", "Recommend from what they bought and what they use", "Show the buying group" }
            : new[] { "Build the mutual close plan", "Who is the economic buyer?", "Recommend from what they bought and what they use" };
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "play", Content = text, QuickReplies = chips });
        await sessions.SaveAsync(session, ct);
        return ToResponse(session, text, "play", chips, costMonitor.Record("play", 30, 50));
    }

    private async Task<UsageFootprint> LoadFootprintAsync(ConversationSession session, CancellationToken ct)
    {
        var key = session.Prospect.BoundCustomerKey
                  ?? session.Prospect.PlanviewCustomerKey
                  ?? session.Metadata.GetValueOrDefault("domainHint")
                  ?? InferEmailDomain(session.Prospect.Email);
        var foot = new UsageFootprint();
        if (string.IsNullOrWhiteSpace(key))
        {
            return foot;
        }

        var snap = await planviewTenant.GetSnapshotAsync(key, ct);
        if (snap.Found && snap.Purchased.Count > 0)
        {
            foot.Provider = "Planview";
            foot.Bought = snap.Purchased.Select(p => $"{p.ProductName} {p.QuantityAssigned}/{p.QuantityPurchased}").ToList();
            foot.Used = snap.Usage.Select(u => $"{u.ProductName} {u.Metric} {u.Value:0}").ToList();
            var purchased = snap.Purchased.Sum(p => p.QuantityPurchased);
            var assigned = snap.Purchased.Sum(p => p.QuantityAssigned);
            foot.Utilization = purchased == 0 ? null : (double)assigned / purchased;
            foot.HasSalesforceConnector = snap.Purchased.Any(p =>
                p.ProductName.Contains("Hub", StringComparison.OrdinalIgnoreCase)
                || p.ProductName.Contains("Salesforce", StringComparison.OrdinalIgnoreCase));
        }

        var health = await salesforceLookup.HealthCheckAsync(key, ct);
        if (health.Healthy)
        {
            foot.Provider = foot.Bought.Count > 0 ? "Both" : "Salesforce";
            var leads = health.RecordCounts.TryGetValue("Lead", out var leadCount) ? leadCount : 0;
            var opps = health.RecordCounts.TryGetValue("Opportunity", out var oppCount) ? oppCount : 0;
            foot.SalesforceLeadHeavy = leads >= 15 && opps * 5 < leads;
            if (health.RecordCounts.Count > 0)
            {
                var counts = string.Join(", ", health.RecordCounts.Select(kv => $"{kv.Key} {kv.Value}"));
                foot.Used = foot.Used.Append($"Salesforce {counts}").ToList();
            }
        }

        return foot;
    }

    private async Task SavePlayBriefAsync(ConversationSession session, SalesPlay play, UsageFootprint foot, string leadLine, CancellationToken ct)
    {
        var root = Path.GetFullPath(Path.Combine(_options.AnalyticsPath, "handoff-briefs"));
        Directory.CreateDirectory(root);
        var bought = foot.Bought.Count == 0 ? "not loaded" : string.Join("; ", foot.Bought);
        var used = foot.Used.Count == 0 ? "not loaded" : string.Join("; ", foot.Used);
        var seller = $"""
                      Usage recommendation
                      Who: {session.Prospect.FullName ?? "name not given"} <{session.Prospect.Email}> at {session.Prospect.Company}
                      Package: {play.PackageTitle}
                      Why it works: {play.PackageWhy}
                      Bought: {bought}
                      Used: {used}
                      Deal room: {play.Headline}
                      {leadLine}
                      Close plan: {string.Join(" | ", play.ClosePlan)}
                      """;
        var payload = new
        {
            session.SessionId,
            Kind = "usage-expansion",
            Title = $"Usage recommendation: {session.Prospect.Company}",
            ForSeller = seller.Trim(),
            Company = session.Prospect.Company,
            Email = session.Prospect.Email,
            LeadId = session.CrmLeadId,
            ContactId = session.Prospect.SalesforceContactId,
            CreatedAt = DateTimeOffset.UtcNow
        };
        await File.WriteAllTextAsync(
            Path.Combine(root, $"{session.SessionId}.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }),
            ct);
    }

    private async Task<ChatResponse> HandleDealDeskAsync(ConversationSession session, string kind, CancellationToken ct)
    {
        string? crmLine = null;
        if (kind == "followup"
            && !string.IsNullOrWhiteSpace(session.Prospect.Email)
            && !string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            var crm = await crmConnector.UpsertProspectAsync(session, ct);
            session.CrmLeadId = crm.LeadId;
            session.CrmOpportunityId = crm.OpportunityId;
            if (!string.IsNullOrWhiteSpace(crm.ContactId))
            {
                session.Prospect.SalesforceContactId = crm.ContactId;
            }

            crmLine = $"Lead `{crm.LeadId}`" + (string.IsNullOrWhiteSpace(crm.ContactId) ? "" : $" and Contact `{crm.ContactId}`") + " are on the CRM record.";
            await notifier.NotifyEventAsync(new SalesTeamAlert
            {
                Kind = "crm",
                Title = $"CRM update · {session.Prospect.Company}",
                Body = crmLine,
                SessionId = session.SessionId,
                CustomerName = session.Prospect.Company
            }, ct);
        }

        var read = DealSignalAdvisor.Read(session);
        if (kind == "risk" && read.Risk == "high")
        {
            await notifier.NotifyEventAsync(new SalesTeamAlert
            {
                Kind = "pipeline",
                Title = $"Pipeline risk · {read.Deal}",
                Body = read.RiskNote,
                SessionId = session.SessionId,
                CustomerName = session.Prospect.Company
            }, ct);
        }

        var reply = DealSignalAdvisor.Format(read, kind, crmLine);
        session.Stage = ConversationStage.Recommendation;
        session.ActiveGoal = SdrGoal.Recommend;
        session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "deal", Content = reply });
        await sessions.SaveAsync(session, ct);
        return ToResponse(
            session,
            reply,
            "deal",
            SuggestionGuide.AfterDeal(kind, session),
            costMonitor.Record("deal-" + kind, 40, 80));
    }
}
