(() => {
  const form = document.getElementById("chatForm");
  const input = document.getElementById("chatInput");
  const messages = document.getElementById("messages");
  const quickReplies = document.getElementById("quickReplies");
  const statusPill = document.getElementById("sdrStatus");
  const connectDialog = document.getElementById("connectDialog");
  const connectForm = document.getElementById("connectForm");
  const tenantStatus = document.getElementById("tenantStatus");
  const composerHint = document.getElementById("composerHint");
  const sendBtn = document.getElementById("sendBtn");

  let sessionId = localStorage.getItem("salesbasic.sessionId") || null;
  let boundCustomerKey = localStorage.getItem("salesbasic.boundCustomerKey") || null;
  let boundProvider = localStorage.getItem("salesbasic.boundProvider") || null;
  let started = false;
  let busy = false;
  let thinkingEl = null;
  let thinkingTimer = null;
  let statusBeforeBusy = null;
  const params = new URLSearchParams(window.location.search);

  const THINKING_LABELS = [
    "Thinking…",
    "Working on it…",
    "Almost there…",
    "One moment…"
  ];

  function persistBoundTenant(customerKey, provider) {
    if (!customerKey) return;
    boundCustomerKey = customerKey;
    boundProvider = provider || boundProvider || "Salesforce";
    localStorage.setItem("salesbasic.boundCustomerKey", boundCustomerKey);
    localStorage.setItem("salesbasic.boundProvider", boundProvider);
  }

  form?.addEventListener("submit", async (e) => {
    e.preventDefault();
    if (busy) return;
    const text = input.value.trim();
    if (!text) return;
    input.value = "";
    await sendMessage(text);
  });

  const signInLink = document.getElementById("signInLink");
  if (signInLink) {
    fetch("/api/auth/me", { credentials: "include" }).then(async (res) => {
      if (!res.ok) return;
      const me = await res.json();
      signInLink.textContent = me.email || "Sales desk";
      signInLink.href = "/";
      signInLink.title = "You are on Sales Basic";
    }).catch(() => {});
  }

  document.getElementById("newChat")?.addEventListener("click", async () => {
    if (busy) return;
    localStorage.removeItem("salesbasic.sessionId");
    sessionId = null;
    started = false;
    messages.innerHTML = "";
    renderQuickReplies([]);
    await boot();
  });

  function openConnectDialog(provider, defaults = {}) {
    document.getElementById("tenantProvider").value = provider || "Salesforce";
    document.getElementById("tenantCustomerKey").value = defaults.customerKey || boundCustomerKey || "";
    document.getElementById("tenantCustomerName").value = defaults.customerName || "";
    document.getElementById("tenantLoginHint").value = defaults.loginHint || "";
    document.getElementById("connectDialogTitle").textContent =
      provider === "Planview" ? "Connect your Planview" : "Connect your Salesforce";
    if (tenantStatus) tenantStatus.textContent = "";
    connectDialog?.showModal();
    document.getElementById("tenantCustomerKey")?.focus();
  }

  connectForm?.addEventListener("submit", async (e) => {
    const submitter = e.submitter;
    if (submitter?.value === "cancel") return;
    e.preventDefault();
    const provider = document.getElementById("tenantProvider")?.value || "Salesforce";
    const customerKey = document.getElementById("tenantCustomerKey")?.value?.trim();
    const customerName = document.getElementById("tenantCustomerName")?.value?.trim();
    const loginHint = document.getElementById("tenantLoginHint")?.value?.trim();
    if (!customerKey) return;
    if (tenantStatus) tenantStatus.textContent = "Starting real admin consent…";
    try {
      const data = await startOAuth({ provider, customerKey, customerName, loginHint });
      if (data.requiresSettings || !data.authorizeUrl) {
        if (tenantStatus) {
          tenantStatus.textContent = data.message || "Not configured — set SalesBasic:* in appsettings.json and restart the API.";
        }
        return;
      }
      if (tenantStatus) tenantStatus.textContent = "Consent window opened — finish Allow on the vendor page.";
      setTimeout(() => connectDialog?.close(), 800);
      appendMessage("assistant", data.message || `Started **${provider}** admin consent for \`${customerKey}\`.`, "tenant");
    } catch (err) {
      console.error(err);
      if (tenantStatus) tenantStatus.textContent = "Could not start OAuth.";
    }
  });

  async function startOAuth({ provider, customerKey, customerName, loginHint }) {
    const path = provider === "Planview"
      ? "/api/connections/planview/start"
      : "/api/connections/salesforce/start";
    const res = await fetch(path, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        customerKey,
        customerName: customerName || customerKey,
        loginHint,
        returnUrl: "/"
      })
    });
    const data = await res.json();
    if (data.authorizeUrl) {
      // Keep window.opener so the consent popup can notify this chat (do not use noopener).
      const popup = window.open(data.authorizeUrl, "salesbasic-oauth", "width=720,height=780");
      if (!popup) {
        appendMessage(
          "assistant",
          "Popup blocked — allow popups for this site, then tap Connect again. After Allow, you'll stay in this chat.",
          "tenant"
        );
      } else {
        appendMessage(
          "assistant",
          `Opened **${provider}** admin consent. Finish **Allow** in that window — this chat will confirm when it's connected.`,
          "tenant"
        );
      }
    }
    return data;
  }

  async function boot() {
    if (started) return;
    started = true;
    await startConversation();
  }

  async function startConversation() {
    setBusy(true, "Starting…");
    try {
      const res = await fetch("/api/chat/start", { method: "POST", credentials: "include" });
      const data = await res.json();
      sessionId = data.sessionId;
      localStorage.setItem("salesbasic.sessionId", sessionId);
      updateStatus(data);
      paintDeal(data);
      paintPlay(data);
      appendMessage("assistant", data.reply, data.agent, data);
      paintSurvey(data);
      renderQuickReplies(data.quickReplies || []);
    } catch (err) {
      appendMessage("assistant", "I couldn't start the session. Please refresh.");
      console.error(err);
    } finally {
      setBusy(false);
    }
  }

  async function sendMessage(text, extras = {}) {
    if (busy) return;
    if (!started) await boot();
    if (!extras.quiet) call.armVoice();
    call.interrupt();

    const lower = text.toLowerCase();
    if (lower === "open settings") {
      appendMessage("user", text);
      appendMessage(
        "assistant",
        "There is no Settings UI. Put Salesforce / Planview / Azure OpenAI / Graph values in `SalesBasic/src/SalesBasic.Api/appsettings.json` under the **SalesBasic** section, then restart the API. See [/connect-guide.html](/connect-guide.html).",
        "tenant"
      );
      renderQuickReplies(["Book a meeting", "Talk to sales", "What is Agentforce?"]);
      return;
    }
    if (lower === "open connect guide") {
      window.open("/connect-guide.html", "_blank", "noopener");
      appendMessage("user", text);
      appendMessage("assistant", "Opened the production connect guide.", "tenant", { guideUrl: "/connect-guide.html" });
      return;
    }
    if (isConnectChip(lower)) {
      appendMessage("user", extras.display || text);
      openConnectDialog(
        lower.includes("planview") ? "Planview" : "Salesforce",
        { customerKey: boundCustomerKey || "my-org" }
      );
      return;
    }

    const quiet = !!extras.quiet;
    if (!quiet) {
      appendMessage("user", extras.display || text);
      renderQuickReplies([]);
    }
    setBusy(true, quiet ? "Saving…" : "Thinking…");
    try {
      const payload = {
        sessionId,
        message: text,
        channel: "web",
        campaignSource: extras.campaignSource || params.get("campaign") || undefined,
        companyDomainHint: extras.companyDomainHint || params.get("domain") || boundCustomerKey || undefined,
        boundCustomerKey: extras.boundCustomerKey || boundCustomerKey || undefined,
        boundProvider: extras.boundProvider || boundProvider || undefined,
        formSubmitted: !!extras.formSubmitted || params.get("form") === "1",
        isTrialUser: params.get("trial") === "1",
        isExistingCustomer: params.get("customer") === "1"
      };
      const res = await fetch("/api/chat/message", {
        method: "POST",
        credentials: "include",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload)
      });
      const data = await res.json();
      sessionId = data.sessionId;
      localStorage.setItem("salesbasic.sessionId", sessionId);
      updateStatus(data);
      const showSlots = (data.meetingSlots || []).length > 0 && !data.meeting && (data.activeGoal === "BookMeeting" || data.stage === "BookMeeting");
      paintDeal(data);
      paintPlay(data);
      paintSurvey(data);
      if (!quiet || (data.reply && data.reply.trim() && !data.survey)) {
        appendMessage("assistant", data.reply, data.agent, showSlots ? data : { ...data, meetingSlots: [] });
      }
      if (!quiet) {
        const slotLabels = new Set((data.meetingSlots || []).map((s) => s.label));
        const chips = (data.quickReplies || []).filter((label) => !showSlots || !slotLabels.has(label));
        renderQuickReplies(chips);
      }
      if (lower.includes("start over")) {
        localStorage.removeItem("salesbasic.sessionId");
        sessionId = null;
        started = false;
      }
    } catch (err) {
      appendMessage("assistant", "Something went wrong sending that message.");
      console.error(err);
    } finally {
      setBusy(false);
    }
  }

  function isConnectChip(lower) {
    return lower === "connect salesforce"
      || lower === "connect planview"
      || lower === "connect your salesforce"
      || lower === "connect your planview";
  }

  function updateStatus(data) {
    if (!statusPill) return;
    const goal = enumLabel(data.activeGoal, ["Engage", "Qualify", "Recommend", "BookMeeting", "LiveHandoff", "Nurture", "Deflect", "ClosedWonPath"]);
    const rawQual = data.qualification?.status ?? data.prospect?.qualification ?? "Unknown";
    const qual = enumLabel(rawQual, ["Unknown", "Gathering", "Qualified", "Nurture", "Disqualified"]);
    statusBeforeBusy = `${goal} · ${qual}${data.vipAlert ? " · VIP" : ""}`;
    if (!busy) statusPill.textContent = statusBeforeBusy;
  }

  function enumLabel(value, names) {
    if (typeof value === "number" && names[value] != null) return names[value];
    if (typeof value === "string" && value.length) return value;
    return names[0] || "Unknown";
  }

  function paintDeal(data) {
    const deal = data?.deal;
    const strip = document.getElementById("dealStrip");
    if (!deal || !strip) return;
    const named = deal.deal && deal.deal !== "This conversation" && deal.deal !== "Waiting for a company";
    strip.hidden = !named;
    const name = document.getElementById("dealName");
    const action = document.getElementById("dealAction");
    const risk = document.getElementById("dealRisk");
    const momentum = document.getElementById("dealMomentum");
    if (name) name.textContent = deal.deal || "This deal";
    if (action) action.textContent = deal.nextAction || "";
    if (risk) {
      risk.textContent = `Risk · ${deal.risk || "—"}`;
      risk.className = `deal-pill risk-${deal.risk || "low"}`;
    }
    if (momentum) {
      momentum.textContent = `Momentum · ${deal.momentum || "—"}`;
      momentum.className = `deal-pill momentum-${deal.momentum || "steady"}`;
    }
  }

  function paintPlay() {
    // Deal-room gaps are suggested as chips when a company is on the deal, not as side buttons.
  }

  function paintSurvey(data) {
    const card = document.getElementById("surveyCard");
    const survey = data?.survey;
    if (!card) return;
    card.innerHTML = "";
    const question = survey?.current;
    if (!survey || (survey.editing ? !(survey.questions || []).length : !question)) {
      card.hidden = true;
      return;
    }
    card.hidden = false;
    if (survey.editing) {
      paintSurveyEditor(card, survey);
      return;
    }
    const title = document.createElement("h2");
    title.textContent = survey.title || "A few questions";
    const progress = document.createElement("p");
    progress.className = "survey-progress";
    progress.textContent = `Step ${(survey.step || 0) + 1} of ${survey.total || 1}`;
    const prompt = document.createElement("p");
    prompt.className = "survey-prompt";
    prompt.textContent = question.prompt;
    const options = document.createElement("div");
    options.className = "survey-options";
    let picked = question.answer || "";
    (question.options || []).forEach((option) => {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.textContent = option;
      if (picked && picked.toLowerCase() === option.toLowerCase()) btn.className = "picked";
      btn.addEventListener("click", () => {
        picked = option;
        options.querySelectorAll("button").forEach((el) => el.classList.remove("picked"));
        btn.classList.add("picked");
      });
      options.appendChild(btn);
    });
    const actions = document.createElement("div");
    actions.className = "survey-actions";
    const skip = document.createElement("button");
    skip.type = "button";
    skip.textContent = "Skip";
    skip.addEventListener("click", () => sendMessage("skip survey", { display: "Skip" }));
    const edit = document.createElement("button");
    edit.type = "button";
    edit.textContent = "Edit questions";
    edit.addEventListener("click", () => sendMessage("edit survey", { display: "Edit questions" }));
    const next = document.createElement("button");
    next.type = "button";
    next.className = "survey-save";
    next.textContent = survey.last ? "Finish" : "Next";
    next.addEventListener("click", () => {
      if (!picked) return;
      sendMessage(`survey-next:${survey.id}:${question.id}:${picked}`, { quiet: true, display: picked });
    });
    actions.append(skip, edit, next);
    card.append(title, progress, prompt, options, actions);
  }

  function paintSurveyEditor(card, survey) {
    const title = document.createElement("h2");
    title.textContent = `Edit the ${survey.title || "survey"} questions`;
    const intro = document.createElement("p");
    intro.className = "survey-intro";
    intro.textContent = "Change a prompt or the choices, then save. Separate choices with a vertical bar.";
    card.append(title, intro);
    const rows = [];
    const actions = document.createElement("div");
    actions.className = "survey-actions";
    card.appendChild(actions);
    function addRow(question) {
      const row = document.createElement("div");
      row.className = "survey-edit-row";
      const prompt = document.createElement("input");
      prompt.value = question?.prompt || "";
      prompt.placeholder = "Question";
      const options = document.createElement("input");
      options.value = (question?.options || []).join(" | ");
      options.placeholder = "Choice one | Choice two";
      const remove = document.createElement("button");
      remove.type = "button";
      remove.textContent = "Remove";
      const entry = { prompt, options, id: question?.id || "" };
      remove.addEventListener("click", () => {
        row.remove();
        rows.splice(rows.indexOf(entry), 1);
      });
      row.append(prompt, options, remove);
      card.insertBefore(row, actions);
      rows.push(entry);
    }
    survey.questions.forEach(addRow);
    const add = document.createElement("button");
    add.type = "button";
    add.textContent = "Add question";
    add.addEventListener("click", () => addRow(null));
    const save = document.createElement("button");
    save.type = "button";
    save.className = "survey-save";
    save.textContent = "Save questions";
    save.addEventListener("click", () => saveSurvey(rows, survey));
    const done = document.createElement("button");
    done.type = "button";
    done.textContent = "Done";
    done.addEventListener("click", () => sendMessage("close survey editor", { display: "Done editing" }));
    actions.append(add, save, done);
  }

  async function saveSurvey(rows, survey) {
    const questions = rows.map((row) => ({
      id: row.id,
      prompt: row.prompt.value.trim(),
      options: row.options.value.split("|").map((part) => part.trim()).filter(Boolean)
    })).filter((q) => q.prompt);
    const res = await fetch(`/api/surveys/${encodeURIComponent(survey.id || "salesforce")}`, {
      method: "PUT",
      credentials: "include",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        id: survey.id,
        title: survey.title,
        intro: survey.intro,
        questions
      })
    });
    if (res.status === 401) {
      appendMessage("assistant", "Sign in to change the survey questions.", "survey");
      return;
    }
    if (!res.ok) {
      appendMessage("assistant", "I couldn't save those questions.", "survey");
      return;
    }
    const saved = await res.json();
    paintSurvey({ survey: saved });
    appendMessage("assistant", "Saved. This survey will use these steps the next time that kind of question comes up.", "survey");
  }

  function appendMessage(role, content, agent, data) {
    const el = document.createElement("div");
    el.className = `msg ${role}`;
    if (role === "assistant" && agent) {
      const meta = document.createElement("span");
      meta.className = "meta";
      meta.textContent = agent;
      el.appendChild(meta);
    }
    const body = document.createElement("div");
    body.innerHTML = formatMarkdown(content);
    el.appendChild(body);

    if (data?.meetingSlots?.length) {
      const slotWrap = document.createElement("div");
      slotWrap.className = "slot-cards";
      data.meetingSlots.forEach((slot) => {
        const btn = document.createElement("button");
        btn.type = "button";
        btn.className = "slot-card";
        btn.textContent = slot.label;
        btn.addEventListener("click", () => sendMessage(slot.label));
        slotWrap.appendChild(btn);
      });
      el.appendChild(slotWrap);
    }

    const actions = data?.connectActions || data?.ConnectActions;
    if (actions?.length) {
      const wrap = document.createElement("div");
      wrap.className = "connect-cards";
      actions.forEach((action) => {
        const btn = document.createElement("button");
        btn.type = "button";
        btn.className = "connect-card";
        btn.innerHTML = `<strong>${escapeHtml(action.label || `Connect your ${action.provider}`)}</strong><span>${escapeHtml(action.provider)} · ${escapeHtml(action.customerKey || "")}</span>`;
        btn.addEventListener("click", () => openConnectDialog(action.provider || "Salesforce", {
          customerKey: action.customerKey,
          customerName: action.customerName,
          loginHint: action.loginHint
        }));
        wrap.appendChild(btn);
      });
      el.appendChild(wrap);
    }

    const schedulingUrl = data?.schedulingUrl || data?.SchedulingUrl;
    if (schedulingUrl && !data?.meeting) {
      const book = document.createElement("button");
      book.type = "button";
      book.className = "calendly-card";
      book.textContent = "Pick a time on Calendly";
      book.addEventListener("click", () => openCalendly(schedulingUrl));
      el.appendChild(book);
    }

    if (data?.guideUrl || data?.GuideUrl) {
      const link = document.createElement("p");
      link.style.margin = "10px 0 0";
      link.innerHTML = `<a href="${escapeHtml(data.guideUrl || data.GuideUrl)}" target="_blank" rel="noopener">Open production connect guide →</a>`;
      el.appendChild(link);
    }

    messages.appendChild(el);
    scrollMessagesToEnd();
  }

  function renderQuickReplies(items) {
    quickReplies.innerHTML = "";
    (items || []).forEach((label) => {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.textContent = label;
      btn.addEventListener("click", () => {
        if (busy) return;
        const lower = label.toLowerCase();
        if (isConnectChip(lower)) {
          openConnectDialog(lower.includes("planview") ? "Planview" : "Salesforce", {
            customerKey: boundCustomerKey || "my-org"
          });
          return;
        }
        sendMessage(label);
      });
      quickReplies.appendChild(btn);
    });
    scrollMessagesToEnd();
  }

  function scrollMessagesToEnd() {
    requestAnimationFrame(() => { messages.scrollTop = messages.scrollHeight; });
  }

  function setBusy(on, label = "Thinking…") {
    busy = on;
    form?.classList.toggle("is-busy", on);
    quickReplies?.classList.toggle("is-busy", on);
    if (input) input.disabled = on;
    if (sendBtn) sendBtn.disabled = on;

    if (on) {
      showThinking(label);
      call.hold();
      if (statusPill) {
        statusBeforeBusy = statusPill.textContent || statusBeforeBusy;
        statusPill.textContent = label;
      }
      if (composerHint) composerHint.textContent = "Please wait — SalesBasic is working…";
    } else {
      hideThinking();
      call.release();
      if (statusPill && statusBeforeBusy) statusPill.textContent = statusBeforeBusy;
      if (composerHint) composerHint.textContent = call.hint();
    }
  }

  function showThinking(label) {
    hideThinking();
    thinkingEl = document.createElement("div");
    thinkingEl.className = "msg assistant thinking";
    thinkingEl.setAttribute("aria-live", "polite");
    thinkingEl.innerHTML = `
      <div class="thinking-orb" aria-hidden="true"></div>
      <div class="thinking-copy">
        <div class="thinking-label">${escapeHtml(label)}</div>
        <div class="thinking-dots" aria-hidden="true"><i></i><i></i><i></i></div>
      </div>`;
    messages.appendChild(thinkingEl);
    scrollMessagesToEnd();

    let i = 0;
    thinkingTimer = setInterval(() => {
      if (!thinkingEl) return;
      i = (i + 1) % THINKING_LABELS.length;
      const labelEl = thinkingEl.querySelector(".thinking-label");
      if (labelEl) labelEl.textContent = THINKING_LABELS[i];
      if (statusPill) statusPill.textContent = THINKING_LABELS[i];
      if (composerHint) composerHint.textContent = THINKING_LABELS[i];
    }, 1600);
  }

  function hideThinking() {
    if (thinkingTimer) {
      clearInterval(thinkingTimer);
      thinkingTimer = null;
    }
    if (thinkingEl) {
      thinkingEl.remove();
      thinkingEl = null;
    }
  }

  function formatMarkdown(text) {
    let html = escapeHtml(text || "");
    html = html
      .replace(/\[([^\]]+)\]\(([^)]+)\)/g, '<a href="$2" target="_blank" rel="noopener">$1</a>')
      .replace(/^### (.+)$/gm, '<div class="md-h3">$1</div>')
      .replace(/^## (.+)$/gm, '<div class="md-h2">$1</div>')
      .replace(/^\s*[-*] (.+)$/gm, '<div class="md-li">$1</div>')
      .replace(/^\s*\d+\.\s+(.+)$/gm, '<div class="md-li">$1</div>')
      .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
      .replace(/_(.+?)_/g, "<em>$1</em>")
      .replace(/`([^`]+)`/g, "<code>$1</code>")
      .replace(/\n{2,}/g, "<br/><br/>")
      .replace(/\n/g, "<br/>")
      .replace(/(<\/div>)(?:\s*<br\s*\/?>)+/g, "$1");
    return html;
  }

  function openCalendly(url) {
    const popup = () => {
      if (window.Calendly && typeof window.Calendly.initPopupWidget === "function") {
        window.Calendly.initPopupWidget({ url });
        return;
      }
      window.open(url, "_blank", "noopener");
    };
    if (window.Calendly) {
      popup();
      return;
    }
    if (!document.querySelector("link[data-calendly]")) {
      const css = document.createElement("link");
      css.rel = "stylesheet";
      css.href = "https://assets.calendly.com/assets/external/widget.css";
      css.setAttribute("data-calendly", "1");
      document.head.appendChild(css);
    }
    const existing = document.querySelector("script[data-calendly]");
    if (existing) {
      existing.addEventListener("load", popup, { once: true });
      existing.addEventListener("error", () => window.open(url, "_blank", "noopener"), { once: true });
      return;
    }
    const script = document.createElement("script");
    script.src = "https://assets.calendly.com/assets/external/widget.js";
    script.async = true;
    script.setAttribute("data-calendly", "1");
    script.onload = popup;
    script.onerror = () => window.open(url, "_blank", "noopener");
    document.body.appendChild(script);
  }

  function escapeHtml(text) {
    return String(text).replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
  }

  let lastConnectedKey = null;
  const call = createCall();

  function onTenantConnected(data) {
    if (!data || data.type !== "salesbasic-connected") return;
    const key = data.customerKey || boundCustomerKey;
    const provider = data.provider || "Salesforce";
    const dedupe = `${provider}:${key || ""}`;
    if (dedupe === lastConnectedKey) return;
    lastConnectedKey = dedupe;
    try { localStorage.removeItem("salesbasic.pendingConnection"); } catch { /* ignore */ }

    persistBoundTenant(key, provider);
    try { window.focus(); } catch { /* ignore */ }
    appendMessage(
      "assistant",
      `**${provider} connected** for \`${key || "org"}\`.\n\nYou're back in this chat. Password stayed on ${provider}'s page — we only kept the OAuth token for MCP.\n\nAsk about **Accounts**, **Opportunities**, health, or usage.`,
      "tenant"
    );
    renderQuickReplies(["Show my Accounts", "Show Opportunities", "Book a meeting", "Talk to sales"]);
    if (key) {
      sendMessage(`Use connected tenant ${key}`, { boundCustomerKey: key, boundProvider: provider });
    }
  }

  function consumePendingConnection() {
    try {
      const raw = localStorage.getItem("salesbasic.pendingConnection");
      if (!raw) return;
      const data = JSON.parse(raw);
      onTenantConnected(data);
    } catch { /* ignore */ }
  }

  window.addEventListener("message", (ev) => onTenantConnected(ev.data));
  window.addEventListener("focus", consumePendingConnection);
  document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible") consumePendingConnection();
  });
  try {
    const bc = new BroadcastChannel("salesbasic-oauth");
    bc.onmessage = (ev) => onTenantConnected(ev.data);
  } catch { /* BroadcastChannel unsupported */ }

  consumePendingConnection();
  boot();

  function createCall() {
    const frame = document.getElementById("videoFrame");
    const caption = document.getElementById("callCaption");
    const joinBtn = document.getElementById("callJoin");
    const muteBtn = document.getElementById("callMute");
    const selfView = document.getElementById("selfView");
    let joined = false;
    let muted = false;
    let speaking = false;
    let listening = false;
    let voiceOn = false;
    let lastAssistant = "";
    let lastSent = "";
    let lastSentAt = 0;
    let rec = null;
    let selfStream = null;
    let voice = null;
    let speakGen = 0;
    let speakTimer = null;
    let micBlocked = false;

    function setMode(mode) {
      if (frame) frame.dataset.mode = mode;
    }

    function setCaption(text) {
      if (caption) caption.textContent = text;
    }

    function pickVoice() {
      const synth = window.speechSynthesis;
      if (!synth) return null;
      const voices = synth.getVoices() || [];
      const female = /aria|jenny|samantha|zira|libby|sara|natasha|female|woman|karen|moira|serena/i;
      voice = voices.find((item) => female.test(item.name) && /^en/i.test(item.lang))
        || voices.find((item) => female.test(item.name))
        || voices.find((item) => /^en/i.test(item.lang))
        || null;
      return voice;
    }

    function stopListen() {
      listening = false;
      try { rec?.abort(); } catch { try { rec?.stop(); } catch { /* already stopped */ } }
    }

    function startListen() {
      if (!joined || muted || speaking || busy) return;
      const Rec = window.SpeechRecognition || window.webkitSpeechRecognition;
      if (!Rec) {
        setMode("idle");
        setCaption("This browser has no microphone. Type, and I will still answer on the call.");
        return;
      }
      if (!rec) {
        rec = new Rec();
        rec.continuous = true;
        rec.interimResults = true;
        rec.lang = "en-US";
        rec.onresult = onHeard;
        rec.onerror = (ev) => {
          if (ev.error === "not-allowed" || ev.error === "service-not-allowed") {
            listening = false;
            micBlocked = true;
            setMode("idle");
            if (!speaking) setCaption("Microphone is off. Type, and I still answer on the call.");
          }
        };
        rec.onend = () => {
          if (!listening) return;
          setTimeout(() => {
            if (!listening || speaking || muted || busy) return;
            try { rec.start(); } catch { /* already running */ }
          }, 250);
        };
      }
      listening = true;
      setMode("listening");
      setCaption("Listening… ask about Salesforce, Planview, or a meeting.");
      try { rec.start(); } catch { /* already running */ }
    }

    function onHeard(ev) {
      if (!listening || speaking || busy) return;
      let interim = "";
      let finalText = "";
      for (let i = ev.resultIndex; i < ev.results.length; i++) {
        const piece = ev.results[i][0]?.transcript || "";
        if (ev.results[i].isFinal) finalText += piece;
        else interim += piece;
      }
      const live = (interim || finalText).trim();
      if (live) setCaption(live);
      const said = finalText.trim().replace(/\s+/g, " ");
      if (said.length < 2) return;
      const key = said.toLowerCase();
      const now = Date.now();
      if (key === lastSent && now - lastSentAt < 4000) return;
      lastSent = key;
      lastSentAt = now;
      sendMessage(said, { display: said });
    }

    function finishSpeaking(gen) {
      if (gen !== speakGen || !speaking) return;
      speaking = false;
      if (speakTimer) clearTimeout(speakTimer);
      speakTimer = null;
      if (joined && !muted && !busy && !micBlocked) startListen();
    }

    function speak(text) {
      const plain = String(text || "").replace(/[*_`#]/g, " ").replace(/\s+/g, " ").trim();
      if (!plain) return;
      const spoken = plain.length > 1400 ? plain.slice(0, 1400).replace(/\s+\S*$/, "") : plain;
      const gen = ++speakGen;
      if (speakTimer) clearTimeout(speakTimer);
      stopListen();
      speaking = true;
      setMode("speaking");
      setCaption(spoken.length > 220 ? spoken.slice(0, 220).replace(/\s+\S*$/, "") + "…" : spoken);
      const done = () => finishSpeaking(gen);
      if (!window.speechSynthesis) {
        speakTimer = setTimeout(done, 1600);
        return;
      }
      window.speechSynthesis.cancel();
      const utter = new SpeechSynthesisUtterance(spoken);
      const chosen = pickVoice();
      if (chosen) utter.voice = chosen;
      utter.lang = chosen?.lang || "en-US";
      utter.rate = 1.02;
      utter.pitch = 1.04;
      utter.onend = done;
      utter.onerror = done;
      speakTimer = setTimeout(done, 25000);
      window.speechSynthesis.speak(utter);
    }

    async function openMedia() {
      if (!navigator.mediaDevices?.getUserMedia) return;
      try {
        selfStream = await navigator.mediaDevices.getUserMedia({
          audio: { echoCancellation: true, noiseSuppression: true },
          video: { facingMode: "user", width: { ideal: 320 } }
        });
      } catch {
        try {
          selfStream = await navigator.mediaDevices.getUserMedia({
            audio: { echoCancellation: true, noiseSuppression: true }
          });
        } catch {
          setCaption("Camera and microphone stayed off. Type, and I will still answer on the call.");
          return;
        }
      }
      const videoTrack = selfStream.getVideoTracks()[0];
      if (videoTrack && selfView) {
        selfView.srcObject = selfStream;
        selfView.hidden = false;
      }
    }

    joinBtn?.addEventListener("click", async () => {
      joined = true;
      voiceOn = true;
      joinBtn.hidden = true;
      if (muteBtn) muteBtn.hidden = false;
      await openMedia();
      if (lastAssistant) speak(lastAssistant);
      else startListen();
    });

    muteBtn?.addEventListener("click", () => {
      muted = !muted;
      muteBtn.setAttribute("aria-pressed", muted ? "true" : "false");
      muteBtn.textContent = muted ? "Unmute" : "Mute";
      selfStream?.getAudioTracks().forEach((track) => { track.enabled = !muted; });
      if (muted) {
        speakGen += 1;
        if (speakTimer) clearTimeout(speakTimer);
        speakTimer = null;
        speaking = false;
        if (window.speechSynthesis) window.speechSynthesis.cancel();
        stopListen();
        setMode("muted");
        setCaption("Muted. Type in the thread, or unmute to speak.");
      } else {
        startListen();
      }
    });

    window.speechSynthesis?.addEventListener?.("voiceschanged", () => pickVoice());
    pickVoice();

    const originalAppend = appendMessage;
    appendMessage = function (role, content, agent, data) {
      originalAppend(role, content, agent, data);
      if (role === "assistant" && content && String(content).trim()) {
        lastAssistant = content;
        if (voiceOn) speak(content);
      }
    };

    window.addEventListener("pagehide", () => {
      stopListen();
      selfStream?.getTracks().forEach((track) => track.stop());
    });

    return {
      armVoice() { voiceOn = true; },
      interrupt() {
        speakGen += 1;
        if (speakTimer) clearTimeout(speakTimer);
        speakTimer = null;
        speaking = false;
        if (window.speechSynthesis) window.speechSynthesis.cancel();
        stopListen();
      },
      hold() {
        stopListen();
        if (!speaking && (joined || voiceOn)) {
          setMode("thinking");
          setCaption("Working on the answer…");
        }
      },
      release() {
        if (speaking) return;
        if (joined && !muted && !micBlocked) startListen();
        else if (!joined) {
          setMode("idle");
          setCaption("Join the call and speak. I answer out loud, and the thread keeps the same steps.");
        }
      },
      isJoined() { return joined; },
      hint() {
        return joined && !muted
          ? "Speak on the call, or type. Both use the same answers."
          : "Type a question, or join the call to speak.";
      }
    };
  }
})();
