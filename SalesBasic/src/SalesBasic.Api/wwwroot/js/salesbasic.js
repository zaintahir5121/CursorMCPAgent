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
  let buyerEmail = localStorage.getItem("salesbasic.buyerEmail") || null;
  let boundCustomerKey = localStorage.getItem("salesbasic.boundCustomerKey") || null;
  let boundProvider = localStorage.getItem("salesbasic.boundProvider") || null;
  let language = localStorage.getItem("salesbasic.language") || "auto";
  let spokenLanguage = "en";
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

  function rememberBuyer(data) {
    const email = data?.prospect?.email;
    if (!email) return;
    buyerEmail = email;
    localStorage.setItem("salesbasic.buyerEmail", email);
  }

  function persistBoundTenant(customerKey, provider) {
    if (!customerKey) return;
    boundCustomerKey = customerKey;
    boundProvider = provider || boundProvider || "Salesforce";
    localStorage.setItem("salesbasic.boundCustomerKey", boundCustomerKey);
    localStorage.setItem("salesbasic.boundProvider", boundProvider);
  }

  const rfpUpload = document.getElementById("rfpUpload");
  const rfpFile = document.getElementById("rfpFile");
  const rfpStatus = document.getElementById("rfpStatus");
  rfpUpload?.addEventListener("click", () => rfpFile?.click());
  rfpFile?.addEventListener("change", async () => {
    const file = rfpFile.files && rfpFile.files[0];
    rfpFile.value = "";
    if (!file || busy) return;
    if (!sessionId) await startConversation();
    if (!sessionId) return;
    setBusy(true, "Reading the requirement…");
    if (rfpStatus) rfpStatus.textContent = "Reading " + file.name;
    try {
      const body = new FormData();
      body.append("file", file);
      const res = await fetch("/api/chat/" + encodeURIComponent(sessionId) + "/rfp", {
        method: "POST",
        credentials: "include",
        body
      });
      if (res.status === 401) {
        location.href = "/login.html?returnUrl=" + encodeURIComponent(location.pathname + location.search);
        return;
      }
      const data = await res.json().catch(() => ({}));
      if (!res.ok) {
        appendMessage("assistant", data.message || "That requirement could not be read. Please upload a PDF, Word, or text file.");
        return;
      }
      appendMessage("assistant", data.reply, data.agent, data);
      renderQuickReplies(data.quickReplies || []);
      if (rfpStatus) rfpStatus.textContent = file.name;
    } catch {
      appendMessage("assistant", "That requirement could not be uploaded. Please try again.");
    } finally {
      setBusy(false);
    }
  });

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
      if (!res.ok) {
        location.href = "/login.html?returnUrl=" + encodeURIComponent(location.pathname + location.search);
        return;
      }
      signInLink.textContent = "Sign out";
      signInLink.href = "/login.html";
      signInLink.title = "Sign out";
      signInLink.addEventListener("click", async (ev) => {
        ev.preventDefault();
        await fetch("/api/auth/logout", { method: "POST", credentials: "include" });
        location.href = "/login.html";
      });
    }).catch(() => {});
  }

  const viewToggle = document.getElementById("viewToggle");
  function applyView(view) {
    const next = view === "panel" ? "panel" : "full";
    document.body.dataset.view = next;
    localStorage.setItem("salesbasic.view", next);
    if (viewToggle) {
      viewToggle.textContent = next === "full" ? "Panel view" : "Full page";
      viewToggle.setAttribute("aria-pressed", next === "full" ? "true" : "false");
    }
  }
  applyView(localStorage.getItem("salesbasic.view") || "full");
  viewToggle?.addEventListener("click", () => {
    applyView(document.body.dataset.view === "full" ? "panel" : "full");
    const thread = document.getElementById("messages");
    if (thread) requestAnimationFrame(() => { thread.scrollTop = thread.scrollHeight; });
  });

  document.getElementById("newChat")?.addEventListener("click", async () => {
    if (busy) return;
    localStorage.removeItem("salesbasic.sessionId");
    sessionId = null;
    started = false;
    clearMessages();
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
      const startQuery = new URLSearchParams();
      if (sessionId) startQuery.set("sessionId", sessionId);
      if (buyerEmail) startQuery.set("buyerEmail", buyerEmail);
      if (language) startQuery.set("language", language);
      const startPath = startQuery.size ? `/api/chat/start?${startQuery}` : "/api/chat/start";
      const res = await fetch(startPath, { method: "POST", credentials: "include" });
      if (res.status === 401) {
        location.href = "/login.html?returnUrl=" + encodeURIComponent(location.pathname + location.search);
        return;
      }
      if (!res.ok) throw new Error("start failed");
      const data = await res.json();
      sessionId = data.sessionId;
      localStorage.setItem("salesbasic.sessionId", sessionId);
      rememberBuyer(data);
      updateStatus(data);
      paintDeal(data);
      paintPlay(data);
      if (data.resumed && Array.isArray(data.history) && data.history.length) {
        clearMessages();
        data.history.forEach((item) => appendMessage(item.role, item.content, item.agent, item.diagram ? { diagram: item.diagram } : undefined));
      } else {
        appendMessage("assistant", data.reply, data.agent, data);
      }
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
    if (call.isOpen()) {
      if (!extras.quiet) call.armVoice();
      call.interrupt();
    }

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

    if (document.body.classList.contains("agent-open")) {
      document.body.dataset.callAsked = "1";
    }
    const quiet = !!extras.quiet;
    if (!quiet) {
      appendMessage("user", extras.display || text);
      renderQuickReplies([]);
    } else if (extras.display) {
      appendMessage("user", extras.display);
    }
    setBusy(true, quiet ? "Saving…" : "Thinking…");
    try {
      const payload = {
        sessionId,
        message: text,
        channel: document.getElementById("talkAgent")?.getAttribute("aria-pressed") === "true" ? "voice" : "web",
        language,
        campaignSource: extras.campaignSource || params.get("campaign") || undefined,
        companyDomainHint: extras.companyDomainHint || params.get("domain") || boundCustomerKey || undefined,
        boundCustomerKey: extras.boundCustomerKey || boundCustomerKey || undefined,
        boundProvider: extras.boundProvider || boundProvider || undefined,
        formSubmitted: !!extras.formSubmitted || params.get("form") === "1",
        isTrialUser: params.get("trial") === "1",
        isExistingCustomer: params.get("customer") === "1"
      };
      const data = await readChatReply(payload, (event, piece) => {
        if (event === "status" && piece?.text) {
          if (thinkingTimer) {
            clearInterval(thinkingTimer);
            thinkingTimer = null;
          }
          if (statusPill) statusPill.textContent = piece.text;
          if (composerHint) composerHint.textContent = piece.text;
          const label = thinkingEl?.querySelector(".thinking-label");
          if (label) label.textContent = piece.text;
        }
      });
      sessionId = data.sessionId;
      localStorage.setItem("salesbasic.sessionId", sessionId);
      rememberBuyer(data);
      updateStatus(data);
      const showSlots = (data.meetingSlots || []).length > 0 && !data.meeting && (data.activeGoal === "BookMeeting" || data.stage === "BookMeeting");
      paintDeal(data);
      paintPlay(data);
      paintSurvey(data);
      if (!quiet || (data.reply && data.reply.trim())) {
        appendMessage("assistant", data.reply, data.agent, showSlots ? data : { ...data, meetingSlots: [] });
      }
      if (data.meeting) {
        document.querySelectorAll(".meet-calendar button").forEach((btn) => {
          btn.disabled = true;
        });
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
      call.interrupt();
      appendMessage("assistant", "Something went wrong sending that message.");
      console.error(err);
    } finally {
      setBusy(false);
    }
  }

  async function readChatReply(payload, onEvent) {
    const streamRes = await fetch("/api/chat/message/stream", {
      method: "POST",
      credentials: "include",
      headers: { "Content-Type": "application/json", Accept: "text/event-stream" },
      body: JSON.stringify(payload)
    });
    if (streamRes.status === 401) {
      location.href = "/login.html?returnUrl=" + encodeURIComponent(location.pathname + location.search);
      throw new Error("signed out");
    }
    if (streamRes.ok && streamRes.body) {
      const reader = streamRes.body.getReader();
      const decoder = new TextDecoder();
      let buffer = "";
      let donePayload = null;
      while (true) {
        const chunk = await reader.read();
        if (chunk.done) break;
        buffer += decoder.decode(chunk.value, { stream: true });
        const frames = buffer.split("\n\n");
        buffer = frames.pop() || "";
        for (const frame of frames) {
          let eventName = "message";
          let dataLine = "";
          for (const line of frame.split("\n")) {
            if (line.startsWith("event:")) eventName = line.slice(6).trim();
            else if (line.startsWith("data:")) dataLine += line.slice(5).trim();
          }
          if (!dataLine) continue;
          const piece = JSON.parse(dataLine);
          if (eventName === "done") donePayload = piece;
          else if (eventName === "error") throw new Error(piece.text || "message failed");
          else onEvent(eventName, piece);
        }
      }
      if (donePayload) return donePayload;
    }

    const res = await fetch("/api/chat/message", {
      method: "POST",
      credentials: "include",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload)
    });
    if (res.status === 401) {
      location.href = "/login.html?returnUrl=" + encodeURIComponent(location.pathname + location.search);
      throw new Error("signed out");
    }
    if (!res.ok) throw new Error("message failed");
    return res.json();
  }

  function isConnectChip(lower) {
    return lower === "connect salesforce"
      || lower === "connect planview"
      || lower === "connect your salesforce"
      || lower === "connect your planview";
  }

  function updateStatus(data) {
    if (!statusPill) return;
    const goal = enumLabel(data.activeGoal, ["Engage", "Qualify", "Recommend", "Book meeting", "Live handoff", "Nurture", "Deflect", "Closed"]);
    const rawQual = data.qualification?.status ?? data.prospect?.qualification ?? "Unknown";
    const qual = enumLabel(rawQual, ["Unknown", "Gathering", "Qualified", "Nurture", "Disqualified"]);
    statusBeforeBusy = `${goal} · ${qual}${data.vipAlert ? " · VIP" : ""}`;
    if (!busy) statusPill.textContent = statusBeforeBusy;
  }

  function enumLabel(value, names) {
    if (typeof value === "number" && names[value] != null) return names[value];
    if (typeof value === "string" && value.length) {
      const compact = value.replace(/\s+/g, "").toLowerCase();
      const match = names.find((name) => name.replace(/\s+/g, "").toLowerCase() === compact);
      return match || value;
    }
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

  function clearMessages() {
    messages.innerHTML = "";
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
    const prompt = document.createElement("p");
    prompt.className = "survey-prompt";
    prompt.textContent = question.prompt;
    const options = document.createElement("div");
    options.className = "survey-options";
    (question.options || []).forEach((option) => {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.textContent = option;
      btn.addEventListener("click", () => {
        sendMessage(`survey-next:${survey.id}:${question.id}:${option}`, { quiet: true, display: option });
      });
      options.appendChild(btn);
    });
    const actions = document.createElement("div");
    actions.className = "survey-actions";
    const skip = document.createElement("button");
    skip.type = "button";
    skip.textContent = "Not now";
    skip.addEventListener("click", () => sendMessage("skip survey", { display: "Not now" }));
    const edit = document.createElement("button");
    edit.type = "button";
    edit.textContent = "Edit questions";
    edit.addEventListener("click", () => sendMessage("edit survey", { display: "Edit questions" }));
    actions.append(skip, edit);
    card.append(prompt, options, actions);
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

  function renderCalendar(slots) {
    const wrap = document.createElement("div");
    wrap.className = "meet-calendar";
    const head = document.createElement("div");
    head.className = "meet-calendar-head";
    head.textContent = "Sales team calendar";
    wrap.appendChild(head);
    const grid = document.createElement("div");
    grid.className = "meet-calendar-grid";
    const days = new Map();
    slots.forEach((slot) => {
      const when = new Date(slot.startUtc);
      const key = when.toDateString();
      if (!days.has(key)) days.set(key, []);
      days.get(key).push(slot);
    });
    days.forEach((daySlots) => {
      const col = document.createElement("div");
      col.className = "meet-day";
      const label = document.createElement("strong");
      const day = new Date(daySlots[0].startUtc);
      label.textContent = day.toLocaleDateString(undefined, { weekday: "short", day: "numeric", month: "short" });
      col.appendChild(label);
      daySlots.forEach((slot) => {
        const btn = document.createElement("button");
        btn.type = "button";
        btn.className = "slot-card";
        const when = new Date(slot.startUtc);
        btn.textContent = when.toLocaleTimeString(undefined, { hour: "numeric", minute: "2-digit" });
        btn.addEventListener("click", () => sendMessage(slot.label, { display: btn.textContent + ", " + label.textContent }));
        col.appendChild(btn);
      });
      grid.appendChild(col);
    });
    wrap.appendChild(grid);
    return wrap;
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
    if (role === "assistant" && data?.diagram) {
      el.appendChild(renderDiagram(data.diagram));
    }

    if (data?.meetingSlots?.length) {
      el.appendChild(renderCalendar(data.meetingSlots));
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
      const guide = data.guideUrl || data.GuideUrl;
      const guideLabel = String(guide).includes("buyer-guide") ? "Open the buyer guide →" : "Open production connect guide →";
      link.innerHTML = `<a href="${escapeHtml(guide)}" target="_blank" rel="noopener">${guideLabel}</a>`;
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
        if (lower.includes("buyer guide")) {
          window.open("/buyer-guide.html", "_blank", "noopener");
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

  function renderDiagram(diagram) {
    const wrap = document.createElement("figure");
    wrap.className = "sales-diagram";
    const title = document.createElement("figcaption");
    title.textContent = diagram.title || "Diagram";
    wrap.appendChild(title);
    const flow = document.createElement("div");
    flow.className = "sales-diagram-flow";
    (diagram.nodes || []).forEach((node, index) => {
      if (index > 0) {
        const arrow = document.createElement("span");
        arrow.className = "sales-diagram-arrow";
        arrow.setAttribute("aria-hidden", "true");
        arrow.textContent = "→";
        flow.appendChild(arrow);
      }
      const box = document.createElement("div");
      box.className = "sales-diagram-node";
      const label = document.createElement("strong");
      label.textContent = node.label || "";
      const detail = document.createElement("span");
      detail.textContent = node.detail || "";
      box.append(label, detail);
      flow.appendChild(box);
    });
    wrap.appendChild(flow);
    if (diagram.caption) {
      const caption = document.createElement("p");
      caption.textContent = diagram.caption;
      wrap.appendChild(caption);
    }
    return wrap;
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
    const panel = document.getElementById("agentCall");
    const face = document.getElementById("agentFace");
    const stage = document.getElementById("agentStage");
    const stateLabel = document.getElementById("agentState");
    const liveLabel = document.getElementById("agentLive");
    const talkBtn = document.getElementById("talkAgent");
    const endBtn = document.getElementById("callEnd");
    const ctx = stage?.getContext("2d");
    const scratch = document.createElement("canvas");
    scratch.width = 864;
    scratch.height = 1152;
    const sctx = scratch.getContext("2d");
    const photo = new Image();
    photo.src = "/assets/agent-rest.jpg";
    const poses = {
      rest: photo,
      explain: new Image(),
      present: new Image(),
      greet: new Image(),
      emphasize: new Image()
    };
    poses.explain.src = "/assets/agent-explain.jpg";
    poses.present.src = "/assets/agent-present.jpg";
    poses.greet.src = "/assets/agent-greet.jpg";
    poses.emphasize.src = "/assets/agent-emphasize.jpg";
    const blinkFrame = new Image();
    blinkFrame.src = "/assets/agent-rest-blink.jpg";
    const talk = { ee: new Image(), ah: new Image(), oh: new Image() };
    talk.ee.src = "/assets/agent-rest-ee.jpg";
    talk.ah.src = "/assets/agent-rest-ah.jpg";
    talk.oh.src = "/assets/agent-rest-oh.jpg";
    photo.onload = () => { paintFace(); ensureLoop(); };
    Object.values(poses).forEach((frame) => { if (frame !== photo) frame.onload = () => paintFace(); });
    const reduceMotion = window.matchMedia?.("(prefers-reduced-motion: reduce)")?.matches === true;
    let gestureFrom = "rest";
    let gestureTo = "rest";
    let gestureMix = 1;
    let gestureWord = "";
    let gestureSince = 0;
    const avatarVideo = document.getElementById("agentAvatar");
    const avatarAudio = document.getElementById("agentAvatarAudio");
    let avatarReady = false;
    let avatarFailed = false;
    let avatarStarting = null;
    let avatarSynthesizer = null;
    let avatarPeer = null;
    Object.values(talk).forEach((frame) => { frame.onload = () => paintFace(); });
    blinkFrame.onload = () => paintFace();
    let blinkUntil = 0;
    let nextBlink = performance.now() + 2400;
    let open = false;
    let muted = false;
    let speaking = false;
    let listening = false;
    let voiceOn = false;
    let lastSent = "";
    let lastSentAt = 0;
    let rec = null;
    let voice = null;
    let speakGen = 0;
    let speakStartedAt = 0;
    let speakTimer = null;
    let micBlocked = false;
    let loopOn = false;
    let viseme = "rest";
    let visemeFrom = "rest";
    let visemeMix = 1;
    let lips = { text: "", index: 0, at: 0 };
    let neuralReady = false;
    let neuralListen = false;
    let neuralChecked = false;
    let micStream = null;
    let mediaRec = null;
    let micChunks = [];
    let micWatch = null;
    let heardSpeech = false;
    let quietSince = 0;
    let player = null;
    let playerUrl = null;
    let audioCtx = null;
    let analyser = null;
    let audioLevel = 0;
    let azureListen = false;
    let azureRec = null;
    let listenTicket = null;
    let listenTicketAt = 0;
    let captionRec = null;
    let micCtx = null;
    let decodeCtx = null;
    let speechQueue = [];
    let speechOpen = false;
    let queuedLines = new Set();
    let holdAppendSpeak = false;
    const speechPrefetch = new Map();
    const levelBuf = new Uint8Array(256);
    const greeting = "Hello, I am Sales Basic. I can help with the marketplace, Planview, or Salesforce.";

    function setMode(mode) {
      if (face) face.dataset.mode = mode;
      panel?.classList.toggle("is-speaking", mode === "speaking");
      if (stateLabel) stateLabel.textContent = mode === "speaking" ? "Speaking" : mode === "listening" || mode === "thinking" ? (mode === "thinking" ? "Thinking" : "Listening") : "Ready";
      const stage = document.getElementById("talkStageCopy");
      const title = document.getElementById("talkStageTitle");
      const detail = document.getElementById("talkStageDetail");
      const connecting = open && (mode === "idle" || mode === "thinking");
      if (stage) stage.hidden = !connecting;
      if (title && detail) {
        if (mode === "thinking") {
          title.textContent = "Sales Basic is checking the answer";
          detail.textContent = "One moment";
        } else {
          title.textContent = "Connecting you to Sales Basic";
          detail.textContent = "Joining audio";
        }
      }
    }

    function shapeFor(text, index) {
      const slice = (text || "").slice(Math.max(0, index), index + 2).toLowerCase();
      const c = slice[0] || " ";
      if (".!?;:".includes(c)) return "rest";
      if (" \n\t,—-".includes(c)) return "hold";
      if (slice.includes("o")) return "O";
      if (/[uqw]/.test(slice)) return "U";
      if (slice.includes("a")) return "AA";
      if ("mbp".includes(c)) return "M";
      return "E";
    }

    function frameFor(name) {
      if (name === "AA") return talk.ah;
      if (name === "O" || name === "U") return talk.oh;
      if (name === "rest" || name === "M") return null;
      return talk.ee;
    }

    function spokenWord(text, index) {
      const source = text || "";
      if (!source) return "";
      let start = Math.max(0, Math.min(source.length - 1, index || 0));
      while (start > 0 && /[A-Za-z0-9]/.test(source[start - 1])) start -= 1;
      let end = start;
      while (end < source.length && /[A-Za-z0-9]/.test(source[end])) end += 1;
      return source.slice(start, end).toLowerCase();
    }

    function gestureForWord(word) {
      if (!word) return "explain";
      if (/^(hi|hello|hey|welcome|thanks|thank|goodbye|bye)$/.test(word)) return "greet";
      if (/^(planview|salesforce|marketplace|market|safe|hire|learn|product|sales|ag|one)$/.test(word)) return "present";
      if (/^(important|recommend|should|must|first|next|note|please|key|remember|start)$/.test(word)) return "emphasize";
      return "explain";
    }

    function ease(value) {
      const t = Math.max(0, Math.min(1, value));
      return t * t * (3 - 2 * t);
    }

    function updateGesture() {
      const word = speaking ? spokenWord(lips.text, lips.index) : "";
      const wanted = reduceMotion || !speaking ? "rest" : gestureForWord(word);
      if (word !== gestureWord) gestureWord = word;
      const now = performance.now();
      const holding = speaking && wanted !== gestureTo && now - gestureSince < 1500 && gestureTo !== "rest";
      if (wanted !== gestureTo && !holding) {
        gestureFrom = gestureMix > 0.45 ? gestureTo : gestureFrom;
        gestureTo = wanted;
        gestureMix = reduceMotion ? 1 : 0;
        gestureSince = now;
      }
      gestureMix = Math.min(1, gestureMix + (reduceMotion ? 1 : 0.045));
      if (gestureMix >= 0.995) {
        gestureFrom = gestureTo;
        gestureMix = 1;
      }
      if (face) face.dataset.gesture = gestureMix < 0.98 ? gestureFrom : gestureTo;
    }

    function drawPose(name, alpha) {
      const frame = poses[name] || poses.rest;
      if (!frame?.complete || !frame.naturalWidth || alpha < 0.02) return;
      ctx.globalAlpha = alpha;
      ctx.drawImage(frame, 0, 0, 864, 1152);
      ctx.globalAlpha = 1;
    }

    function stampHead() {
      if (!sctx || !photo.complete || !photo.naturalWidth) return;
      const cx = 432;
      const cy = 292;
      sctx.setTransform(1, 0, 0, 1, 0, 0);
      sctx.globalCompositeOperation = "source-over";
      sctx.globalAlpha = 1;
      sctx.clearRect(0, 0, 864, 1152);
      sctx.drawImage(photo, 0, 0, 864, 1152);
      sctx.save();
      sctx.globalCompositeOperation = "destination-in";
      const mask = sctx.createRadialGradient(cx, cy, 150, cx, cy, 248);
      mask.addColorStop(0, "rgba(0,0,0,1)");
      mask.addColorStop(0.72, "rgba(0,0,0,0.96)");
      mask.addColorStop(1, "rgba(0,0,0,0)");
      sctx.fillStyle = mask;
      sctx.fillRect(cx - 280, cy - 300, 560, 560);
      sctx.restore();
      ctx.drawImage(scratch, 0, 0);
    }

    function stampMouth(src, alpha) {
      if (!sctx || !src || alpha < 0.04 || !src.complete || !src.naturalWidth) return;
      const cx = 456;
      const cy = 332;
      sctx.setTransform(1, 0, 0, 1, 0, 0);
      sctx.globalCompositeOperation = "source-over";
      sctx.globalAlpha = 1;
      sctx.clearRect(0, 0, 864, 1152);
      sctx.drawImage(src, 0, 0, 864, 1152);
      sctx.save();
      sctx.translate(cx, cy);
      sctx.scale(1.35, 0.82);
      sctx.translate(-cx, -cy);
      sctx.globalCompositeOperation = "destination-in";
      const mask = sctx.createRadialGradient(cx, cy, 14, cx, cy, 58);
      mask.addColorStop(0, "rgba(0,0,0,1)");
      mask.addColorStop(0.55, "rgba(0,0,0,0.92)");
      mask.addColorStop(1, "rgba(0,0,0,0)");
      sctx.fillStyle = mask;
      sctx.fillRect(cx - 120, cy - 120, 240, 240);
      sctx.restore();
      ctx.globalAlpha = alpha;
      ctx.drawImage(scratch, 0, 0);
      ctx.globalAlpha = 1;
    }

    function paintFace() {
      if (!ctx || !photo.complete || !photo.naturalWidth) return;
      updateGesture();
      const t = performance.now() / 1000;
      const energy = speaking && !reduceMotion ? 0.55 + Math.min(0.45, audioLevel * 4) : 0.22;
      const breath = reduceMotion ? 0 : Math.sin(t * (speaking ? 1.7 : 1.15)) * (speaking ? 9 : 6) * energy;
      const drift = reduceMotion ? 0 : Math.sin(t * 0.62) * (speaking ? 5 : 3);
      const lean = reduceMotion ? 0 : Math.sin(t * 0.7) * (speaking ? 0.012 : 0.005);
      ctx.setTransform(1, 0, 0, 1, 0, 0);
      ctx.globalAlpha = 1;
      ctx.clearRect(0, 0, 864, 1152);
      ctx.save();
      ctx.translate(432 + drift, 700 + breath);
      ctx.rotate(lean);
      ctx.translate(-432, -700);
      const poseMix = ease(gestureMix);
      drawPose(poseMix >= 0.995 ? gestureTo : gestureFrom, 1);
      if (poseMix < 0.995 && gestureTo !== gestureFrom) drawPose(gestureTo, poseMix);
      stampHead();
      paintEyes(performance.now());
      if (visemeFrom !== viseme && visemeMix < 0.98) stampMouth(frameFor(visemeFrom), 1);
      stampMouth(frameFor(viseme), visemeMix);
      ctx.restore();
    }

    function stampEyes(src, alpha) {
      if (!ctx || !sctx || !src?.complete || !src.naturalWidth || alpha < 0.04) return;
      for (const eye of [[396, 232], [492, 230]]) {
        sctx.setTransform(1, 0, 0, 1, 0, 0);
        sctx.globalCompositeOperation = "source-over";
        sctx.globalAlpha = 1;
        sctx.clearRect(0, 0, 864, 1152);
        sctx.drawImage(src, 0, 0, 864, 1152);
        sctx.save();
        sctx.globalCompositeOperation = "destination-in";
        const mask = sctx.createRadialGradient(eye[0], eye[1], 8, eye[0], eye[1], 28);
        mask.addColorStop(0, "rgba(0,0,0,1)");
        mask.addColorStop(0.62, "rgba(0,0,0,0.92)");
        mask.addColorStop(1, "rgba(0,0,0,0)");
        sctx.fillStyle = mask;
        sctx.fillRect(eye[0] - 40, eye[1] - 32, 80, 64);
        sctx.restore();
        ctx.globalAlpha = alpha;
        ctx.drawImage(scratch, 0, 0);
        ctx.globalAlpha = 1;
      }
    }

    function paintEyes(now) {
      if (reduceMotion) return;
      if (now < blinkUntil) stampEyes(blinkFrame, 1);
    }

    function readAudioLevel() {
      if (!analyser || !speaking) {
        audioLevel *= 0.7;
        return audioLevel;
      }
      analyser.getByteTimeDomainData(levelBuf);
      let sum = 0;
      for (let i = 0; i < levelBuf.length; i++) {
        const n = (levelBuf[i] - 128) / 128;
        sum += n * n;
      }
      const rms = Math.sqrt(sum / levelBuf.length);
      audioLevel = audioLevel * 0.55 + rms * 0.45;
      return audioLevel;
    }

    function renderMouth(now) {
      const level = readAudioLevel();
      let name = speaking && lips.text ? shapeFor(lips.text, lips.index) : "rest";
      if (analyser && speaking && level < 0.018) name = "rest";
      if (name === "hold") name = viseme === "rest" ? "E" : viseme;
      if (name !== viseme) {
        visemeFrom = viseme;
        viseme = name;
        visemeMix = 0.35;
      }
      visemeMix = Math.min(1, visemeMix + 0.16);
      if (face) face.dataset.viseme = viseme;
      paintFace();
      if (speaking && lips.text) {
        const step = Math.floor((now - lips.at) / 120);
        if (step > 0) {
          lips.index = Math.min(lips.text.length - 1, lips.index + step);
          lips.at += step * 120;
        }
      }
    }

    function ensureLoop() {
      if (loopOn) return;
      loopOn = true;
      const frame = (now) => {
        if (now > nextBlink) {
          blinkUntil = now + 160;
          nextBlink = now + 2800 + Math.random() * 3200;
        }
        renderMouth(now);
        requestAnimationFrame(frame);
      };
      requestAnimationFrame(frame);
    }

    function setCaption(text) {
      if (face && text) face.setAttribute("aria-label", text);
      if (!liveLabel) return;
      const shown = String(text || "").trim().replace(/\bA G One\b/gi, "AG ONE");
      liveLabel.hidden = !shown;
      liveLabel.textContent = shown;
    }

    function voiceScore(item) {
      const name = item?.name || "";
      const lang = item?.lang || "";
      let score = 0;
      if (lang.toLowerCase().startsWith(speechLocale().slice(0, 2).toLowerCase())) score += 8;
      if (/^en/i.test(lang)) score += 4;
      if (/en[-_]GB|en[-_]US/i.test(lang)) score += 2;
      if (/natural|neural|premium|enhanced|online/i.test(name)) score += 10;
      if (/aria|jenny|samantha|libby|sara|natasha|serena|fiona|karen|moira|zira|female|woman/i.test(name)) score += 5;
      if (/\bmale\b|david|mark/i.test(name)) score -= 4;
      if (/espeak|compact/i.test(name)) score -= 6;
      return score;
    }

    function pickVoice() {
      const synth = window.speechSynthesis;
      if (!synth) return null;
      const voices = synth.getVoices() || [];
      voice = voices.slice().sort((a, b) => voiceScore(b) - voiceScore(a))[0] || null;
      return voice;
    }

    function looksLikeEcho(said) {
      const stop = new Set(["what", "about", "the", "and", "for", "you", "your", "how", "can", "does", "with", "that", "this", "from", "just", "please"]);
      const words = (value) => value.toLowerCase().replace(/[^a-z0-9 ]/g, " ").split(/\s+/).filter((word) => word.length > 3 && !stop.has(word));
      const heard = words(said);
      const spoken = new Set(words(lips.text || ""));
      if (!heard.length) {
        const plain = said.toLowerCase().replace(/[^a-z0-9 ]/g, " ").replace(/\s+/g, " ").trim();
        return (lips.text || "").toLowerCase().includes(plain);
      }
      return heard.every((word) => spoken.has(word));
    }

    function stopListen() {
      listening = false;
      if (micWatch) cancelAnimationFrame(micWatch);
      micWatch = null;
      try { if (mediaRec && mediaRec.state !== "inactive") mediaRec.stop(); } catch { /* already stopped */ }
      mediaRec = null;
      try { rec?.abort(); } catch { try { rec?.stop(); } catch { /* already stopped */ } }
      try { captionRec?.abort(); } catch { try { captionRec?.stop(); } catch { /* already stopped */ } }
      if (azureRec) {
        const active = azureRec;
        azureRec = null;
        try {
          active.stopContinuousRecognitionAsync(() => active.close(), () => active.close());
        } catch {
          try { active.close(); } catch { /* already closed */ }
        }
      }
    }

    function startListen() {
      if (!open || muted || busy || listening) return;
      if (azureListen) {
        startAzureListen();
        return;
      }
      if (neuralListen) {
        startNeuralListen();
        return;
      }
      const Rec = window.SpeechRecognition || window.webkitSpeechRecognition;
      if (!Rec) {
        setMode("idle");
        setCaption("No microphone here. Type, and she will still speak the answer.");
        return;
      }
      if (!rec) {
        rec = new Rec();
        rec.continuous = true;
        rec.interimResults = true;
        rec.lang = speechLocale();
        rec.onresult = onHeard;
        rec.onerror = (ev) => {
          if (ev.error === "not-allowed" || ev.error === "service-not-allowed") {
            listening = false;
            micBlocked = true;
            setMode("idle");
          }
        };
        rec.onend = () => {
          if (!listening) return;
          setTimeout(() => {
            if (!listening || muted || busy) return;
            try { rec.start(); } catch { /* already running */ }
          }, 250);
        };
      }
      listening = true;
      setMode("listening");
      setCaption("Listening");
      try { rec.start(); } catch { /* already running */ }
    }

    function onHeard(ev) {
      if (!listening || busy) return;
      let interim = "";
      let finalText = "";
      for (let i = ev.resultIndex; i < ev.results.length; i++) {
        const piece = ev.results[i][0]?.transcript || "";
        if (ev.results[i].isFinal) finalText += piece;
        else interim += piece;
      }
      const live = (interim || finalText).trim();
      if (live && !speaking) setCaption(live);
      const said = finalText.trim().replace(/\s+/g, " ");
      if (said.length < 2) return;
      if (speaking) {
        if (Date.now() - speakStartedAt < 800 || looksLikeEcho(said) || said.split(/\s+/).length < 2) return;
        sendMessage(said, { display: said });
        return;
      }
      const key = said.toLowerCase();
      const now = Date.now();
      if (key === lastSent && now - lastSentAt < 4000) return;
      lastSent = key;
      lastSentAt = now;
      sendMessage(said, { display: said });
    }

    function spokenText(raw) {
      return String(raw || "")
        .replace(/\[([^\]]+)\]\([^)]+\)/g, "$1")
        .replace(/[*_`#]/g, " ")
        .replace(/\bAG ONE\b/gi, "A G One")
        .replace(/\s+/g, " ")
        .trim();
    }

    function sentences(text) {
      const parts = text.match(/[^.!?]+[.!?]+|[^.!?]+$/g) || [text];
      return parts.map((part) => part.trim()).filter(Boolean).slice(0, 8);
    }

    function finishSpeaking(gen) {
      if (gen !== speakGen || !speaking) return;
      speaking = false;
      lips = { text: "", index: 0, at: 0 };
      audioLevel = 0;
      if (speakTimer) clearTimeout(speakTimer);
      speakTimer = null;
      if (open && !muted && !busy && !micBlocked) startListen();
    }

    function stopNeural() {
      if (player) {
        try { player.pause(); } catch { /* already stopped */ }
        player.removeAttribute("src");
        try { player.load(); } catch { /* ignore */ }
      }
      if (playerUrl) {
        URL.revokeObjectURL(playerUrl);
        playerUrl = null;
      }
    }

    async function ensureSpeechStatus() {
      if (neuralChecked) return neuralReady;
      neuralChecked = true;
      try {
        const res = await fetch("/api/speech/status", { credentials: "include" });
        if (!res.ok) return false;
        const data = await res.json();
        neuralReady = !!data.tts;
        neuralListen = !!data.stt;
        azureListen = data.sttProvider === "azure-speech" && !!window.SpeechSDK;
      } catch {
        neuralReady = false;
        neuralListen = false;
      }
      return neuralReady;
    }

    function encodeWav(buffer) {
      const samples = buffer.getChannelData(0);
      const bytes = new ArrayBuffer(44 + samples.length * 2);
      const view = new DataView(bytes);
      const write = (offset, text) => {
        for (let i = 0; i < text.length; i++) view.setUint8(offset + i, text.charCodeAt(i));
      };
      write(0, "RIFF");
      view.setUint32(4, 36 + samples.length * 2, true);
      write(8, "WAVE");
      write(12, "fmt ");
      view.setUint32(16, 16, true);
      view.setUint16(20, 1, true);
      view.setUint16(22, 1, true);
      view.setUint32(24, buffer.sampleRate, true);
      view.setUint32(28, buffer.sampleRate * 2, true);
      view.setUint16(32, 2, true);
      view.setUint16(34, 16, true);
      write(36, "data");
      view.setUint32(40, samples.length * 2, true);
      let offset = 44;
      for (let i = 0; i < samples.length; i++, offset += 2) {
        const sample = Math.max(-1, Math.min(1, samples[i]));
        view.setInt16(offset, sample < 0 ? sample * 0x8000 : sample * 0x7fff, true);
      }
      return new Blob([bytes], { type: "audio/wav" });
    }

    async function blobToWav(blob) {
      const Ctx = window.AudioContext || window.webkitAudioContext;
      decodeCtx = decodeCtx || new Ctx({ sampleRate: 16000 });
      if (decodeCtx.state === "suspended") await decodeCtx.resume();
      const audio = await decodeCtx.decodeAudioData(await blob.arrayBuffer());
      return encodeWav(audio);
    }

    async function ensureListenTicket() {
      if (listenTicket && Date.now() - listenTicketAt < 8 * 60 * 1000) return listenTicket;
      const res = await fetch("/api/speech/listen-ticket", { credentials: "include" });
      if (!res.ok) return null;
      listenTicket = await res.json();
      listenTicketAt = Date.now();
      return listenTicket?.token ? listenTicket : null;
    }

    function startCaptionListen() {
      const Rec = window.SpeechRecognition || window.webkitSpeechRecognition;
      if (!Rec) return;
      if (!captionRec) {
        captionRec = new Rec();
        captionRec.continuous = true;
        captionRec.interimResults = true;
        captionRec.onresult = (ev) => {
          if (!listening || speaking) return;
          let text = "";
          for (let i = 0; i < ev.results.length; i++) text += ev.results[i][0]?.transcript || "";
          const live = text.trim();
          if (live) setCaption(live);
        };
        captionRec.onend = () => {
          if (!listening || speaking || azureListen) return;
          try { captionRec.start(); } catch { /* already running */ }
        };
      }
      captionRec.lang = speechLocale();
      try { captionRec.start(); } catch { /* mic may already belong to the recorder */ }
    }

    async function startAzureListen() {
      if (!window.SpeechSDK || listening) return;
      listening = true;
      setMode("listening");
      setCaption("Listening");
      try {
        const ticket = await ensureListenTicket();
        if (!ticket || !listening) throw new Error("ticket");
        const sdk = window.SpeechSDK;
        const speechConfig = sdk.SpeechConfig.fromAuthorizationToken(ticket.token, ticket.region);
        speechConfig.speechRecognitionLanguage = speechLocale();
        const audioConfig = sdk.AudioConfig.fromDefaultMicrophoneInput();
        const recognizer = new sdk.SpeechRecognizer(speechConfig, audioConfig);
        azureRec = recognizer;
        recognizer.recognizing = (_sender, ev) => {
          const live = String(ev.result?.text || "").trim();
          if (live && listening && !speaking) setCaption(live);
        };
        recognizer.recognized = (_sender, ev) => {
          if (!listening || busy || speaking) return;
          if (ev.result?.reason !== sdk.ResultReason.RecognizedSpeech) return;
          const said = String(ev.result.text || "").trim().replace(/\s+/g, " ");
          if (said.length < 2) return;
          const key = said.toLowerCase();
          const now = Date.now();
          if (key === lastSent && now - lastSentAt < 4000) return;
          lastSent = key;
          lastSentAt = now;
          setCaption(said);
          sendMessage(said, { display: said });
        };
        recognizer.canceled = () => {
          if (!listening) return;
          azureListen = false;
          listening = false;
          azureRec = null;
          try { recognizer.close(); } catch { /* already closed */ }
          if (open && !muted && !busy) startListen();
        };
        await recognizer.startContinuousRecognitionAsync();
      } catch {
        azureListen = false;
        listening = false;
        if (azureRec) {
          try { azureRec.close(); } catch { /* ignore */ }
          azureRec = null;
        }
        if (open && !muted && !busy) startListen();
      }
    }

    async function startNeuralListen() {
      if (!navigator.mediaDevices?.getUserMedia || listening) return;
      try {
        micStream = micStream || await navigator.mediaDevices.getUserMedia({ audio: true });
      } catch {
        neuralListen = false;
        micBlocked = true;
        setMode("idle");
        setCaption("Microphone blocked. Type, and she will still speak the answer.");
        return;
      }
      listening = true;
      heardSpeech = false;
      quietSince = 0;
      micChunks = [];
      setMode("listening");
      setCaption("Listening");
      startCaptionListen();
      const mime = MediaRecorder.isTypeSupported("audio/webm") ? "audio/webm" : "";
      mediaRec = mime ? new MediaRecorder(micStream, { mimeType: mime }) : new MediaRecorder(micStream);
      mediaRec.ondataavailable = (ev) => {
        if (ev.data && ev.data.size) micChunks.push(ev.data);
      };
      mediaRec.onstop = () => finishNeuralListen();
      mediaRec.start(120);
      const Ctx = window.AudioContext || window.webkitAudioContext;
      micCtx = micCtx || new Ctx();
      if (micCtx.state === "suspended") micCtx.resume().catch(() => {});
      const source = micCtx.createMediaStreamSource(micStream);
      const meter = micCtx.createAnalyser();
      meter.fftSize = 512;
      source.connect(meter);
      const buf = new Uint8Array(meter.fftSize);
      const started = performance.now();
      const tick = () => {
        if (!listening || !mediaRec) {
          try { source.disconnect(); } catch { /* already stopped */ }
          return;
        }
        meter.getByteTimeDomainData(buf);
        let sum = 0;
        for (let i = 0; i < buf.length; i++) {
          const n = (buf[i] - 128) / 128;
          sum += n * n;
        }
        const rms = Math.sqrt(sum / buf.length);
        const now = performance.now();
        if (speaking && rms > 0.08 && now - speakStartedAt > 700) {
          interruptSpeech();
        }
        if (!speaking && rms > 0.045) {
          heardSpeech = true;
          quietSince = 0;
          if (liveLabel?.hidden || liveLabel?.textContent === "Listening") setCaption("Listening");
        } else if (heardSpeech && !speaking) {
          quietSince = quietSince || now;
          if (now - quietSince > 420) {
            try { mediaRec.stop(); } catch { /* already stopped */ }
            try { source.disconnect(); } catch { /* already stopped */ }
            return;
          }
        }
        if (now - started > 12000) {
          try { mediaRec.stop(); } catch { /* already stopped */ }
          try { source.disconnect(); } catch { /* already stopped */ }
          return;
        }
        micWatch = requestAnimationFrame(tick);
      };
      micWatch = requestAnimationFrame(tick);
    }

    async function watchBargeIn() {
      if (!neuralListen) return;
      if (!micStream) {
        try { micStream = await navigator.mediaDevices.getUserMedia({ audio: true }); }
        catch { return; }
      }
      if (!speaking) return;
      const Ctx = window.AudioContext || window.webkitAudioContext;
      const watchCtx = new Ctx();
      const source = watchCtx.createMediaStreamSource(micStream);
      const meter = watchCtx.createAnalyser();
      meter.fftSize = 512;
      source.connect(meter);
      const buf = new Uint8Array(meter.fftSize);
      const tick = () => {
        if (!speaking || !open) {
          watchCtx.close().catch(() => {});
          return;
        }
        meter.getByteTimeDomainData(buf);
        let sum = 0;
        for (let i = 0; i < buf.length; i++) {
          const n = (buf[i] - 128) / 128;
          sum += n * n;
        }
        if (Math.sqrt(sum / buf.length) > 0.08 && Date.now() - speakStartedAt > 700) {
          interruptSpeech();
          watchCtx.close().catch(() => {});
          startListen();
          return;
        }
        requestAnimationFrame(tick);
      };
      requestAnimationFrame(tick);
    }

    function stopAvatarSpeech() {
      if (!avatarSynthesizer || typeof avatarSynthesizer.stopSpeakingAsync !== "function") return;
      try { avatarSynthesizer.stopSpeakingAsync(() => {}, () => {}); } catch { /* ignore */ }
    }

    function closeAvatar() {
      avatarReady = false;
      stopAvatarSpeech();
      try { avatarSynthesizer?.close(); } catch { /* ignore */ }
      avatarSynthesizer = null;
      try { avatarPeer?.close(); } catch { /* ignore */ }
      avatarPeer = null;
      if (avatarVideo) {
        avatarVideo.hidden = true;
        avatarVideo.srcObject = null;
      }
      if (face) face.dataset.avatar = "portrait";
    }

    async function ensureAvatar() {
      if (avatarReady) return true;
      if (avatarFailed || !window.SpeechSDK || !avatarVideo) return false;
      if (avatarStarting) return avatarStarting;
      avatarStarting = (async () => {
        const res = await fetch("/api/speech/avatar-ticket", { credentials: "include" });
        if (!res.ok) throw new Error("avatar-ticket");
        const ticket = await res.json();
        const sdk = window.SpeechSDK;
        const speechConfig = sdk.SpeechConfig.fromAuthorizationToken(ticket.token, ticket.region);
        speechConfig.speechSynthesisVoiceName = ticket.voice || "en-US-AvaNeural";
        const avatarConfig = new sdk.AvatarConfig(ticket.character || "lisa", ticket.style || "casual-sitting");
        avatarPeer = new RTCPeerConnection({
          iceServers: [{
            urls: ticket.iceUrls,
            username: ticket.iceUsername,
            credential: ticket.iceCredential
          }]
        });
        avatarPeer.ontrack = (event) => {
          if (event.track.kind === "video") {
            avatarVideo.srcObject = event.streams[0];
            avatarVideo.hidden = false;
            avatarVideo.play().catch(() => {});
          }
          if (event.track.kind === "audio" && avatarAudio) {
            avatarAudio.srcObject = event.streams[0];
            avatarAudio.play().catch(() => {});
          }
        };
        avatarPeer.addTransceiver("video", { direction: "sendrecv" });
        avatarPeer.addTransceiver("audio", { direction: "sendrecv" });
        avatarSynthesizer = new sdk.AvatarSynthesizer(speechConfig, avatarConfig);
        const started = await avatarSynthesizer.startAvatarAsync(avatarPeer);
        if (started.reason !== sdk.ResultReason.SynthesizingAudioCompleted && started.reason !== sdk.ResultReason.Canceled) {
          // startAvatarAsync resolves when the connection is up; a canceled result is a failure.
        }
        if (started.reason === sdk.ResultReason.Canceled) throw new Error("avatar-start");
        const videoReady = await new Promise((resolve) => {
          const startedAt = performance.now();
          const tick = () => {
            if (avatarVideo.srcObject && avatarVideo.videoWidth > 0) {
              resolve(true);
              return;
            }
            if (performance.now() - startedAt > 8000) {
              resolve(false);
              return;
            }
            requestAnimationFrame(tick);
          };
          tick();
        });
        if (!videoReady) throw new Error("avatar-video");
        avatarReady = true;
        if (face) face.dataset.avatar = "live";
        avatarVideo.play().catch(() => {});
        return true;
      })().catch(() => {
        avatarFailed = true;
        closeAvatar();
        return false;
      }).finally(() => { avatarStarting = null; });
      return avatarStarting;
    }

    async function speakAvatar(gen, line) {
      const ready = await ensureAvatar();
      if (!ready || gen !== speakGen || !avatarSynthesizer) throw new Error("avatar");
      const result = await avatarSynthesizer.speakTextAsync(line);
      if (gen !== speakGen) return;
      if (result.reason !== window.SpeechSDK.ResultReason.SynthesizingAudioCompleted) throw new Error("avatar-speak");
    }

    function interruptSpeech() {
      speakGen += 1;
      speaking = false;
      if (window.speechSynthesis) window.speechSynthesis.cancel();
      stopNeural();
      stopAvatarSpeech();
    }

    async function finishNeuralListen() {
      const chunks = micChunks;
      micChunks = [];
      const shouldSend = heardSpeech && chunks.length > 0 && open;
      heardSpeech = false;
      if (!shouldSend) {
        if (open && !muted && !busy) startListen();
        return;
      }
      setCaption(liveLabel?.textContent && liveLabel.textContent !== "Listening" ? liveLabel.textContent : "Checking what you said…");
      try {
        const raw = new Blob(chunks, { type: chunks[0].type || "audio/webm" });
        const wav = await blobToWav(raw);
        const form = new FormData();
        form.append("file", wav, "speech.wav");
        const res = await fetch("/api/speech/listen?language=" + encodeURIComponent(activeLanguage()), { method: "POST", credentials: "include", body: form });
        if (!res.ok) throw new Error("listen");
        const data = await res.json();
        const said = String(data.text || "").trim();
        if (said.length >= 2) {
          setCaption(said);
          sendMessage(said, { display: said });
          return;
        }
      } catch {
        neuralListen = false;
      }
      if (open && !muted && !busy && !speaking) startListen();
    }

    function armAnalyser(audio) {
      const Ctx = window.AudioContext || window.webkitAudioContext;
      if (!Ctx) return;
      if (!audioCtx) audioCtx = new Ctx();
      if (audioCtx.state === "suspended") audioCtx.resume().catch(() => {});
      if (!analyser) {
        analyser = audioCtx.createAnalyser();
        analyser.fftSize = 512;
        try {
          const source = audioCtx.createMediaElementSource(audio);
          source.connect(analyser);
          analyser.connect(audioCtx.destination);
        } catch {
          analyser = null;
        }
      }
    }

    function requestSpeech(line) {
      if (speechPrefetch.has(line)) return speechPrefetch.get(line);
      const pending = fetch("/api/speech/speak", {
        method: "POST",
        credentials: "include",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ text: line, language: activeLanguage(line) })
      }).then(async (res) => {
        if (!res.ok) throw new Error("neural-speech");
        return res.blob();
      });
      speechPrefetch.set(line, pending);
      return pending;
    }

    function prefetchSpeech(line) {
      if (!line || !neuralReady) return;
      requestSpeech(line).catch(() => speechPrefetch.delete(line));
    }

    async function speakNeural(gen, line) {
      const blob = await requestSpeech(line);
      speechPrefetch.delete(line);
      if (gen !== speakGen) return;
      stopNeural();
      player = player || new Audio();
      playerUrl = URL.createObjectURL(blob);
      player.src = playerUrl;
      armAnalyser(player);
      const started = performance.now();
      await player.play();
      await new Promise((resolve) => {
        const tick = () => {
          if (gen !== speakGen) {
            resolve();
            return;
          }
          if (player && player.duration && Number.isFinite(player.duration)) {
            const ratio = Math.min(1, player.currentTime / player.duration);
            lips.index = Math.min(line.length - 1, Math.floor(ratio * line.length));
            lips.at = performance.now();
          }
          if (!player || player.ended) {
            resolve();
            return;
          }
          requestAnimationFrame(tick);
        };
        player.onended = () => resolve();
        player.onerror = () => resolve();
        tick();
        speakTimer = setTimeout(resolve, Math.max(8000, 900 + line.length * 80));
      });
      if (gen === speakGen && performance.now() - started < 200) {
        await new Promise((resolve) => setTimeout(resolve, 200));
      }
    }

    function speakBrowser(gen, line, done) {
      if (!window.speechSynthesis) {
        speakTimer = setTimeout(done, Math.min(4200, 700 + line.length * 42));
        return;
      }
      window.speechSynthesis.cancel();
      const utter = new SpeechSynthesisUtterance(line);
      const chosen = pickVoice();
      if (chosen) utter.voice = chosen;
      utter.lang = speechLocale();
      utter.rate = 0.9;
      utter.pitch = 1;
      utter.onboundary = (ev) => {
        if (gen !== speakGen || typeof ev.charIndex !== "number") return;
        lips.index = ev.charIndex;
        lips.at = performance.now();
      };
      utter.onend = done;
      utter.onerror = done;
      speakTimer = setTimeout(done, 12000);
      window.speechSynthesis.speak(utter);
    }

    async function sayNext(gen, queue) {
      if (gen !== speakGen) return;
      const line = queue.shift();
      if (!line) {
        if (speechOpen) {
          speakTimer = setTimeout(() => sayNext(gen, queue), 40);
          return;
        }
        finishSpeaking(gen);
        return;
      }
      if (queue[0]) prefetchSpeech(queue[0]);
      speaking = true;
      setMode("speaking");
      setCaption(line);
      lips = { text: line, index: 0, at: performance.now() };
      ensureLoop();
      let moved = false;
      const started = performance.now();
      const minHold = Math.min(2600, 480 + line.length * 26);
      const done = () => {
        if (moved || gen !== speakGen) return;
        moved = true;
        if (speakTimer) clearTimeout(speakTimer);
        const wait = Math.max(140, minHold - (performance.now() - started));
        speakTimer = setTimeout(() => sayNext(gen, queue), wait);
      };
      if (await ensureAvatar()) {
        try {
          await speakAvatar(gen, line);
          if (gen !== speakGen) return;
          moved = true;
          if (speakTimer) clearTimeout(speakTimer);
          speakTimer = setTimeout(() => sayNext(gen, queue), 40);
          return;
        } catch {
          avatarFailed = true;
          closeAvatar();
        }
      }
      const neural = await ensureSpeechStatus();
      if (gen !== speakGen) return;
      if (neural) {
        try {
          await speakNeural(gen, line);
          if (gen !== speakGen) return;
          moved = true;
          if (speakTimer) clearTimeout(speakTimer);
          speakTimer = setTimeout(() => sayNext(gen, queue), 40);
          return;
        } catch {
          neuralReady = false;
        }
      }
      speakBrowser(gen, line, done);
    }

    function speak(text) {
      const plain = spokenText(text);
      if (!plain || !open) return;
      speechOpen = false;
      speechQueue = sentences(plain);
      queuedLines = new Set(speechQueue);
      const gen = ++speakGen;
      if (speakTimer) clearTimeout(speakTimer);
      stopNeural();
      speakStartedAt = Date.now();
      speaking = true;
      stopListen();
      watchBargeIn();
      if (speechQueue[0]) prefetchSpeech(speechQueue[0]);
      sayNext(gen, speechQueue);
    }

    function speakLive(text, finished) {
      if (!open) return;
      const plain = spokenText(text);
      if (!plain) return;
      let parts = sentences(plain);
      if (!finished) {
        const last = parts[parts.length - 1] || "";
        if (!/[.!?۔]$/.test(last)) parts = parts.slice(0, -1);
      }
      if (!parts.length) {
        speechOpen = !finished;
        return;
      }
      const fresh = parts.filter((line) => !queuedLines.has(line));
      if (!speaking && !speechQueue.length) {
        speechOpen = !finished;
        speechQueue = fresh.slice();
        queuedLines = new Set(speechQueue);
        const gen = ++speakGen;
        if (speakTimer) clearTimeout(speakTimer);
        stopNeural();
        speakStartedAt = Date.now();
        speaking = true;
        stopListen();
        watchBargeIn();
        if (speechQueue[0]) prefetchSpeech(speechQueue[0]);
        sayNext(gen, speechQueue);
        return;
      }
      fresh.forEach((line) => {
        queuedLines.add(line);
        speechQueue.push(line);
        prefetchSpeech(line);
      });
      speechOpen = !finished;
    }

    function closeCall() {
      const shouldNote = document.body.dataset.callAsked === "1" && sessionId;
      document.body.dataset.callAsked = "";
      speakGen += 1;
      if (speakTimer) clearTimeout(speakTimer);
      speakTimer = null;
      speaking = false;
      voiceOn = false;
      open = false;
      muted = false;
      document.body.classList.remove("agent-open");
      viseme = "rest";
      visemeFrom = "rest";
      visemeMix = 1;
      paintFace();
      if (window.speechSynthesis) window.speechSynthesis.cancel();
      stopNeural();
      stopAvatarSpeech();
      stopListen();
      if (micStream) {
        micStream.getTracks().forEach((track) => track.stop());
        micStream = null;
      }
      if (callEnd) callEnd.hidden = true;
      if (talkBtn) {
        talkBtn.setAttribute("aria-pressed", "false");
        talkBtn.setAttribute("aria-label", "Speak with Sales Basic");
        const label = talkBtn.querySelector("span");
        if (label) label.textContent = "Speak with Sales Basic";
      }
      setMode("idle");
      lips = { text: "", index: 0, at: 0 };
      if (shouldNote) writeCallNote();
    }

    async function writeCallNote() {
      const id = sessionId;
      if (!id) return;
      try {
        const res = await fetch("/api/chat/" + encodeURIComponent(id) + "/call-note", {
          method: "POST",
          credentials: "include"
        });
        if (!res.ok) return;
        const data = await res.json();
        if (data?.reply) appendMessage("assistant", data.reply, data.agent || "call-note", data);
      } catch { /* the call is already closed */ }
    }

    function openCall() {
      open = true;
      voiceOn = true;
      document.body.classList.add("agent-open");
      if (callEnd) callEnd.hidden = false;
      if (talkBtn) {
        talkBtn.setAttribute("aria-pressed", "true");
        talkBtn.setAttribute("aria-label", "Listening. Tap to stop.");
        const label = talkBtn.querySelector("span");
        if (label) label.textContent = "End conversation";
      }
      setMode("idle");
      ensureLoop();
      neuralChecked = false;
      ensureSpeechStatus().then(async () => {
        if (!open) return;
        if (azureListen) ensureListenTicket().catch(() => {});
        if (neuralListen && !azureListen) {
          try { micStream = micStream || await navigator.mediaDevices.getUserMedia({ audio: true }); }
          catch { neuralListen = false; }
        }
        await new Promise((resolve) => setTimeout(resolve, 900));
        if (!open) return;
        speak(greeting);
      });
    }

    talkBtn?.addEventListener("click", () => {
      if (open) closeCall();
      else openCall();
    });
    endBtn?.addEventListener("click", closeCall);

    const minBtn = document.getElementById("avatarMin");
    const maxBtn = document.getElementById("avatarMax");
    function setPortraitSize(size) {
      if (!panel) return;
      panel.dataset.size = size;
      localStorage.setItem("salesbasic.portrait", size);
      minBtn?.setAttribute("aria-pressed", size === "min" ? "true" : "false");
      maxBtn?.setAttribute("aria-pressed", size === "max" ? "true" : "false");
      scrollMessagesToEnd();
    }
    const savedPortrait = localStorage.getItem("salesbasic.portrait");
    setPortraitSize(savedPortrait === "min" || savedPortrait === "max" ? savedPortrait : "normal");
    minBtn?.addEventListener("click", () => setPortraitSize(panel?.dataset.size === "min" ? "normal" : "min"));
    maxBtn?.addEventListener("click", () => setPortraitSize(panel?.dataset.size === "max" ? "normal" : "max"));

    const languagePick = document.getElementById("languagePick");
    if (languagePick) {
      languagePick.value = language;
      languagePick.addEventListener("change", () => {
        language = languagePick.value || "auto";
        localStorage.setItem("salesbasic.language", language);
      });
    }

    function activeLanguage(text) {
      if (language && language !== "auto") return language;
      const sample = String(text || "");
      if (/[\u0600-\u06FF]/.test(sample)) return /[ےںھٹڈڑ]|کیا|ہے/.test(sample) ? "ur" : "ar";
      if (/\b(apa|bagaimana|boleh|adakah|saya|anda|tolong)\b/i.test(sample)) return "ms";
      return "en";
    }

    function speechLocale() {
      const code = language && language !== "auto" ? language : spokenLanguage;
      return ({ en: "en-US", ms: "ms-MY", ur: "ur-PK", hi: "hi-IN", ar: "ar-SA", zh: "zh-CN", ta: "ta-IN", es: "es-ES", fr: "fr-FR" })[code] || "en-US";
    }

    window.speechSynthesis?.addEventListener?.("voiceschanged", () => pickVoice());
    pickVoice();
    photo.onload = () => { paintFace(); ensureLoop(); };
    if (photo.complete && photo.naturalWidth) { paintFace(); ensureLoop(); }

    const originalAppend = appendMessage;
    appendMessage = function (role, content, agent, data) {
      originalAppend(role, content, agent, data);
      if (role === "assistant" && content && String(content).trim()) spokenLanguage = activeLanguage(content);
      if (!holdAppendSpeak && role === "assistant" && content && String(content).trim() && voiceOn && open) speak(content);
    };

    window.addEventListener("pagehide", () => {
      stopListen();
      if (window.speechSynthesis) window.speechSynthesis.cancel();
      stopNeural();
      closeAvatar();
    });

    ensureAvatar();

    return {
      armVoice() { voiceOn = true; },
      speakLive,
      holdSpeak(on) { holdAppendSpeak = !!on; },
      interrupt() {
        speakGen += 1;
        speechOpen = false;
        speechQueue = [];
        queuedLines = new Set();
        if (speakTimer) clearTimeout(speakTimer);
        speakTimer = null;
        speaking = false;
        lips = { text: "", index: 0, at: 0 };
        if (window.speechSynthesis) window.speechSynthesis.cancel();
        stopNeural();
        stopAvatarSpeech();
        stopListen();
      },
      hold() {
        stopListen();
        if (open && !speaking) {
          setMode("thinking");
          setCaption("One moment.");
        }
      },
      release() {
        if (!open || speaking) return;
        if (!muted && !micBlocked) startListen();
      },
      isOpen() { return open; },
      hint() {
        return open
          ? "Speak or type. She answers in the chat and through the speaker."
          : "Press Enter to send. Speak with Sales Basic listens and answers out loud.";
      }
    };
  }
})();
