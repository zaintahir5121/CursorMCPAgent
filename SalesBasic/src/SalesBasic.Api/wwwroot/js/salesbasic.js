(() => {
  const overlay = document.getElementById("chatOverlay");
  const form = document.getElementById("chatForm");
  const input = document.getElementById("chatInput");
  const messages = document.getElementById("messages");
  const quickReplies = document.getElementById("quickReplies");
  const typing = document.getElementById("typing");
  const statusPill = document.getElementById("sdrStatus");
  const integrationStatus = document.getElementById("integrationStatus");
  const stripStatus = document.getElementById("stripStatus");
  const tenantList = document.getElementById("tenantList");
  const connectDialog = document.getElementById("connectDialog");
  const connectForm = document.getElementById("connectForm");
  const tenantStatus = document.getElementById("tenantStatus");
  const settingsDialog = document.getElementById("settingsDialog");
  const settingsForm = document.getElementById("settingsForm");
  const settingsStatus = document.getElementById("settingsStatus");

  let sessionId = localStorage.getItem("salesbasic.sessionId") || null;
  let started = false;
  const params = new URLSearchParams(window.location.search);

  function openChat() {
    if (!overlay) return;
    overlay.hidden = false;
    document.body.style.overflow = "hidden";
    input?.focus();
    if (!started) boot();
  }

  function closeChat() {
    if (!overlay) return;
    overlay.hidden = true;
    document.body.style.overflow = "";
  }

  ["btnOpenChatHero", "btnOpenChatNav", "btnOpenChatStrip"].forEach((id) => {
    document.getElementById(id)?.addEventListener("click", openChat);
  });
  document.getElementById("closeChat")?.addEventListener("click", closeChat);
  document.getElementById("closeChatRail")?.addEventListener("click", closeChat);

  document.getElementById("btnConnectSfHero")?.addEventListener("click", () => {
    openChat();
    openConnectDialog("Salesforce");
  });
  document.getElementById("btnConnectSf")?.addEventListener("click", () => openConnectDialog("Salesforce"));
  document.getElementById("btnConnectPv")?.addEventListener("click", () => openConnectDialog("Planview"));
  document.getElementById("tenantRefreshListBtn")?.addEventListener("click", refreshTenantList);

  ["btnOpenSettings", "btnOpenSettingsStrip", "btnOpenSettingsRail"].forEach((id) => {
    document.getElementById(id)?.addEventListener("click", openSettings);
  });

  if (params.get("chat") === "1" || location.hash === "#chat") {
    openChat();
  }
  if (location.hash === "#settings") {
    openSettings();
  }
  window.addEventListener("hashchange", () => {
    if (location.hash === "#settings") openSettings();
    if (location.hash === "#chat") openChat();
  });

  form?.addEventListener("submit", async (e) => {
    e.preventDefault();
    const text = input.value.trim();
    if (!text) return;
    input.value = "";
    await sendMessage(text);
  });

  document.getElementById("newChat")?.addEventListener("click", async () => {
    localStorage.removeItem("salesbasic.sessionId");
    sessionId = null;
    started = false;
    messages.innerHTML = "";
    renderQuickReplies([]);
    await boot();
  });

  async function openSettings() {
    settingsStatus.textContent = "Loading…";
    settingsDialog?.showModal();
    try {
      const res = await fetch("/api/settings/integrations");
      const data = await res.json();
      document.getElementById("setPublicBaseUrl").value = data.publicBaseUrl || "";
      document.getElementById("setSfLoginUrl").value = data.salesforceLoginUrl || "https://login.salesforce.com";
      document.getElementById("setSfInstanceUrl").value = data.salesforceInstanceUrl || "";
      document.getElementById("setPvAuthUrl").value = data.planviewAuthUrl || "";
      document.getElementById("setPvTokenUrl").value = data.planviewTokenUrl || "";
      document.getElementById("setPvApiBaseUrl").value = data.planviewApiBaseUrl || "";
      document.getElementById("setSfClientId").value = "";
      document.getElementById("setSfClientSecret").value = "";
      document.getElementById("setPvClientId").value = "";
      document.getElementById("setPvClientSecret").value = "";
      document.getElementById("callbackHint").textContent =
        `Salesforce callback: ${data.salesforceCallbackUrl} · Planview callback: ${data.planviewCallbackUrl} · SF configured: ${data.salesforceConfigured ? "yes" : "no"} · PV configured: ${data.planviewConfigured ? "yes" : "no"}`;
      settingsStatus.textContent = data.salesforceConfigured || data.planviewConfigured
        ? "Loaded. Secrets are write-only — paste new values only when rotating."
        : "Not configured yet — paste Salesforce Connected App and/or Planview OAuth values below.";
    } catch (err) {
      console.error(err);
      settingsStatus.textContent = "Could not load settings.";
    }
  }

  settingsForm?.addEventListener("submit", async (e) => {
    const submitter = e.submitter;
    if (submitter?.value === "cancel") return;
    e.preventDefault();
    settingsStatus.textContent = "Saving…";
    const patch = {
      publicBaseUrl: val("setPublicBaseUrl"),
      salesforceClientId: val("setSfClientId"),
      salesforceClientSecret: val("setSfClientSecret"),
      salesforceLoginUrl: val("setSfLoginUrl"),
      salesforceInstanceUrl: val("setSfInstanceUrl"),
      planviewClientId: val("setPvClientId"),
      planviewClientSecret: val("setPvClientSecret"),
      planviewAuthUrl: val("setPvAuthUrl"),
      planviewTokenUrl: val("setPvTokenUrl"),
      planviewApiBaseUrl: val("setPvApiBaseUrl"),
      allowDemoIntegrations: false
    };
    try {
      const res = await fetch("/api/settings/integrations", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(patch)
      });
      const data = await res.json();
      settingsStatus.textContent = `Saved. Salesforce ${data.salesforceConfigured ? "ready" : "still missing keys"} · Planview ${data.planviewConfigured ? "ready" : "still missing keys"}.`;
      refreshIntegrationStatus();
    } catch (err) {
      console.error(err);
      settingsStatus.textContent = "Save failed.";
    }
  });

  function val(id) {
    const v = document.getElementById(id)?.value?.trim();
    return v || undefined;
  }

  function openConnectDialog(provider, defaults = {}) {
    document.getElementById("tenantProvider").value = provider || "Salesforce";
    document.getElementById("tenantCustomerKey").value = defaults.customerKey || "";
    document.getElementById("tenantCustomerName").value = defaults.customerName || "";
    document.getElementById("tenantLoginHint").value = defaults.loginHint || "";
    document.getElementById("connectDialogTitle").textContent =
      provider === "Planview" ? "Connect Planview tenant" : "Connect Salesforce org";
    tenantStatus.textContent = "";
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
    tenantStatus.textContent = "Starting real admin consent…";
    try {
      const data = await startOAuth({ provider, customerKey, customerName, loginHint });
      if (data.requiresSettings || !data.authorizeUrl) {
        tenantStatus.textContent = data.message || "Not configured — open Settings first.";
        return;
      }
      tenantStatus.textContent = "Consent window opened — finish Allow in Salesforce/Planview.";
      setTimeout(() => connectDialog?.close(), 800);
      openChat();
      appendMessage("assistant", data.message || `Started **${provider}** admin consent for \`${customerKey}\`.`, "tenant");
    } catch (err) {
      console.error(err);
      tenantStatus.textContent = "Could not start OAuth.";
    }
  });

  async function startOAuth({ provider, customerKey, customerName, loginHint }) {
    const path = provider === "Planview" ? "/api/connections/planview/start"
      : "/api/connections/salesforce/start";
    const res = await fetch(path, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        customerKey,
        customerName: customerName || customerKey,
        loginHint,
        returnUrl: "/?chat=1"
      })
    });
    const data = await res.json();
    if (data.authorizeUrl) {
      window.open(data.authorizeUrl, "_blank", "noopener,width=720,height=780");
    }
    setTimeout(refreshTenantList, 1600);
    return data;
  }

  async function boot() {
    if (started) return;
    started = true;
    await startConversation();
  }

  async function startConversation() {
    setTyping(true);
    try {
      const res = await fetch("/api/chat/start", { method: "POST" });
      const data = await res.json();
      sessionId = data.sessionId;
      localStorage.setItem("salesbasic.sessionId", sessionId);
      updateStatus(data);
      appendMessage("assistant", data.reply, data.agent, data);
      renderQuickReplies(data.quickReplies || []);
    } catch (err) {
      appendMessage("assistant", "I couldn't start the session. Please refresh.");
      console.error(err);
    } finally {
      setTyping(false);
    }
  }

  async function sendMessage(text, extras = {}) {
    openChat();
    if (!started) await boot();

    if (text.toLowerCase() === "open settings") {
      appendMessage("user", text);
      openSettings();
      appendMessage("assistant", "Opened **Settings** — paste your Salesforce Connected App and Planview OAuth values, then Connect.", "tenant");
      renderQuickReplies(["Connect Salesforce", "Connect Planview", "What is Agentforce?"]);
      return;
    }
    if (text.toLowerCase() === "open connect guide") {
      window.open("/connect-guide.html", "_blank", "noopener");
      appendMessage("user", text);
      appendMessage("assistant", "Opened the production connect guide.", "tenant", { guideUrl: "/connect-guide.html" });
      return;
    }

    appendMessage("user", text);
    renderQuickReplies([]);
    setTyping(true);
    try {
      const payload = {
        sessionId,
        message: text,
        channel: "web",
        campaignSource: extras.campaignSource || params.get("campaign") || undefined,
        companyDomainHint: extras.companyDomainHint || params.get("domain") || undefined,
        formSubmitted: !!extras.formSubmitted,
        isTrialUser: params.get("trial") === "1",
        isExistingCustomer: params.get("customer") === "1"
      };
      const res = await fetch("/api/chat/message", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload)
      });
      const data = await res.json();
      sessionId = data.sessionId;
      localStorage.setItem("salesbasic.sessionId", sessionId);
      updateStatus(data);
      const showSlots = (data.meetingSlots || []).length > 0 && !data.meeting && (data.activeGoal === "BookMeeting" || data.stage === "BookMeeting");
      appendMessage("assistant", data.reply, data.agent, showSlots ? data : { ...data, meetingSlots: [] });
      const slotLabels = new Set((data.meetingSlots || []).map((s) => s.label));
      const chips = (data.quickReplies || []).filter((label) => !showSlots || !slotLabels.has(label));
      renderQuickReplies(chips);
      if (text.toLowerCase().includes("start over")) {
        localStorage.removeItem("salesbasic.sessionId");
        sessionId = null;
        started = false;
      }
    } catch (err) {
      appendMessage("assistant", "Something went wrong sending that message.");
      console.error(err);
    } finally {
      setTyping(false);
    }
  }

  function updateStatus(data) {
    if (!statusPill) return;
    const goal = enumLabel(data.activeGoal, ["Engage","Qualify","Recommend","BookMeeting","LiveHandoff","Nurture","Deflect","ClosedWonPath"]);
    const rawQual = data.qualification?.status ?? data.prospect?.qualification ?? "Unknown";
    const qual = enumLabel(rawQual, ["Unknown","Gathering","Qualified","Nurture","Disqualified"]);
    statusPill.textContent = `${goal} · ${qual}${data.vipAlert ? " · VIP" : ""}`;
  }

  function enumLabel(value, names) {
    if (typeof value === "number" && names[value] != null) return names[value];
    if (typeof value === "string" && value.length) return value;
    return names[0] || "Unknown";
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
        btn.innerHTML = `<strong>${escapeHtml(action.label || `Connect ${action.provider}`)}</strong><span>${escapeHtml(action.provider)} · key ${escapeHtml(action.customerKey || "")}</span>`;
        btn.addEventListener("click", () => openConnectDialog(action.provider || "Salesforce", {
          customerKey: action.customerKey,
          customerName: action.customerName,
          loginHint: action.loginHint
        }));
        wrap.appendChild(btn);
      });
      el.appendChild(wrap);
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
    items.forEach((label) => {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.textContent = label;
      btn.addEventListener("click", () => {
        const lower = label.toLowerCase();
        if (lower === "connect salesforce") return openConnectDialog("Salesforce");
        if (lower === "connect planview") return openConnectDialog("Planview");
        if (lower === "open settings") return openSettings();
        sendMessage(label);
      });
      quickReplies.appendChild(btn);
    });
    scrollMessagesToEnd();
  }

  function scrollMessagesToEnd() {
    requestAnimationFrame(() => { messages.scrollTop = messages.scrollHeight; });
  }
  function setTyping(on) { typing.hidden = !on; }

  function formatMarkdown(text) {
    return escapeHtml(text || "")
      .replace(/\[([^\]]+)\]\(([^)]+)\)/g, '<a href="$2" target="_blank" rel="noopener">$1</a>')
      .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
      .replace(/_(.+?)_/g, "<em>$1</em>")
      .replace(/`([^`]+)`/g, "<code>$1</code>")
      .replace(/\n/g, "<br/>");
  }

  function escapeHtml(text) {
    return String(text).replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
  }

  async function refreshIntegrationStatus() {
    try {
      const res = await fetch("/api/settings/integrations");
      const data = await res.json();
      const line = `SF app ${data.salesforceConfigured ? "configured" : "not configured"} · Planview ${data.planviewConfigured ? "configured" : "not configured"} · demo tokens off · base ${data.publicBaseUrl}`;
      if (integrationStatus) integrationStatus.textContent = line;
      if (stripStatus) {
        if (data.salesforceConfigured || data.planviewConfigured) {
          stripStatus.textContent = "Integrations ready — connect customer tenants from chat. Demo tokens off.";
        } else {
          stripStatus.textContent = "Not configured — add Salesforce / Planview OAuth in Settings. Demo tokens off.";
        }
      }
    } catch {
      if (integrationStatus) integrationStatus.textContent = "Status unavailable.";
      if (stripStatus) stripStatus.textContent = "Could not load integration status.";
    }
  }

  async function refreshTenantList() {
    if (!tenantList) return;
    try {
      const res = await fetch("/api/connections");
      const data = await res.json();
      tenantList.innerHTML = "";
      const live = (data || []).filter((c) => c.authMode !== "Demo" && c.authMode !== 1);
      live.forEach((c) => {
        const li = document.createElement("li");
        li.textContent = `${c.provider} · ${c.customerName || c.customerKey} · ${c.status || "connected"}`;
        tenantList.appendChild(li);
      });
      if (!live.length) tenantList.innerHTML = "<li>None yet — connect from chat.</li>";
    } catch {
      tenantList.innerHTML = "<li>Could not load connections.</li>";
    }
  }

  window.addEventListener("message", (ev) => {
    if (ev.data?.type === "salesbasic-connected") {
      refreshTenantList();
      openChat();
      appendMessage(
        "assistant",
        `**${ev.data.provider || "Tenant"}** connected for \`${ev.data.customerKey || "org"}\` with real admin consent. Ask about accounts, licenses, health, or products — live tenant data is used when available; otherwise advisory RAG.`,
        "tenant"
      );
      renderQuickReplies(["What licenses do we have?", "What is Agentforce?", "Book a meeting"]);
    }
  });

  refreshIntegrationStatus();
  refreshTenantList();
})();
