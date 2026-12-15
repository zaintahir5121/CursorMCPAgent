(() => {
  const form = document.getElementById("chatForm");
  const input = document.getElementById("chatInput");
  const messages = document.getElementById("messages");
  const quickReplies = document.getElementById("quickReplies");
  const typing = document.getElementById("typing");
  const statusPill = document.getElementById("sdrStatus");
  const integrationStatus = document.getElementById("integrationStatus");
  const tenantList = document.getElementById("tenantList");
  const connectDialog = document.getElementById("connectDialog");
  const connectForm = document.getElementById("connectForm");
  const tenantStatus = document.getElementById("tenantStatus");

  let sessionId = localStorage.getItem("salesbasic.sessionId") || null;
  let started = false;
  const params = new URLSearchParams(window.location.search);

  async function boot() {
    if (started) return;
    started = true;
    await startConversation();
  }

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

  document.getElementById("btnConnectSf")?.addEventListener("click", () => openConnectDialog("Salesforce"));
  document.getElementById("btnConnectPv")?.addEventListener("click", () => openConnectDialog("Planview"));
  document.getElementById("tenantRefreshListBtn")?.addEventListener("click", refreshTenantList);

  function openConnectDialog(provider, defaults = {}) {
    document.getElementById("tenantProvider").value = provider || "Salesforce";
    document.getElementById("tenantCustomerKey").value = defaults.customerKey || (provider === "Salesforce" ? "gmail.com" : "my-org");
    document.getElementById("tenantCustomerName").value = defaults.customerName || "";
    document.getElementById("tenantLoginHint").value = defaults.loginHint || "";
    document.getElementById("connectDialogTitle").textContent =
      provider === "Planview" ? "Connect Planview tenant" : "Connect Salesforce org";
    tenantStatus.textContent = "";
    connectDialog?.showModal();
  }

  connectForm?.addEventListener("submit", async (e) => {
    const submitter = e.submitter;
    if (submitter?.value === "cancel") {
      return;
    }
    e.preventDefault();
    const provider = document.getElementById("tenantProvider")?.value || "Salesforce";
    const customerKey = document.getElementById("tenantCustomerKey")?.value?.trim();
    const customerName = document.getElementById("tenantCustomerName")?.value?.trim();
    const loginHint = document.getElementById("tenantLoginHint")?.value?.trim();
    if (!customerKey) return;
    tenantStatus.textContent = "Starting admin-consent…";
    try {
      await startOAuth({ provider, customerKey, customerName, loginHint });
      tenantStatus.textContent = "Consent window opened — finish sign-in there.";
      setTimeout(() => connectDialog?.close(), 900);
      appendMessage(
        "assistant",
        `Started **${provider}** admin consent for \`${customerKey}\`. After you allow access, ask me anything about that org.`,
        "tenant"
      );
    } catch (err) {
      console.error(err);
      tenantStatus.textContent = "Could not start OAuth.";
    }
  });

  async function startOAuth({ provider, customerKey, customerName, loginHint }) {
    const path = provider === "Planview" ? "/api/connections/planview/start"
      : provider === "Entra" ? "/api/connections/entra/start"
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
      window.open(data.authorizeUrl, "_blank", "noopener,width=720,height=780");
    }
    setTimeout(refreshTenantList, 1600);
    return data;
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

      if (params.get("form") === "1") {
        await sendMessage("I submitted a demo form", {
          formSubmitted: true,
          campaignSource: params.get("campaign") || "demo-form",
          companyDomainHint: params.get("domain") || undefined
        });
      }
    } catch (err) {
      appendMessage("assistant", "I couldn't start the session. Please refresh and try again.");
      console.error(err);
    } finally {
      setTyping(false);
    }
  }

  async function sendMessage(text, extras = {}) {
    if (!started) await boot();
    if (text.toLowerCase() === "open connect guide") {
      window.open("/connect-guide.html", "_blank", "noopener");
      appendMessage("user", text);
      appendMessage("assistant", "Opened the **connect guide** in a new tab. Use it for Salesforce Gmail trial + Planview steps, then come back here to connect.", "tenant", {
        GuideUrl: "/connect-guide.html",
        connectActions: [
          { provider: "Salesforce", label: "Connect Salesforce (admin consent)", customerKey: "gmail.com", startPath: "/api/connections/salesforce/start" },
          { provider: "Planview", label: "Connect Planview (admin consent)", customerKey: "my-org", startPath: "/api/connections/planview/start" }
        ]
      });
      renderQuickReplies(["Connect Salesforce", "Connect Planview", "What is Agentforce?"]);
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
    const vip = data.vipAlert ? " · VIP" : "";
    statusPill.textContent = `${goal} · ${qual}${vip}`;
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
        btn.addEventListener("click", () => {
          openConnectDialog(action.provider || "Salesforce", {
            customerKey: action.customerKey,
            customerName: action.customerName,
            loginHint: action.loginHint
          });
        });
        wrap.appendChild(btn);
      });
      el.appendChild(wrap);
    }

    if (data?.guideUrl || data?.GuideUrl) {
      const link = document.createElement("p");
      link.style.margin = "10px 0 0";
      link.innerHTML = `<a href="${escapeHtml(data.guideUrl || data.GuideUrl)}" target="_blank" rel="noopener">Open full connect guide →</a>`;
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
        if (label.toLowerCase() === "connect salesforce") {
          openConnectDialog("Salesforce");
          return;
        }
        if (label.toLowerCase() === "connect planview") {
          openConnectDialog("Planview");
          return;
        }
        sendMessage(label);
      });
      quickReplies.appendChild(btn);
    });
    scrollMessagesToEnd();
  }

  function scrollMessagesToEnd() {
    requestAnimationFrame(() => {
      messages.scrollTop = messages.scrollHeight;
    });
  }

  function setTyping(on) {
    typing.hidden = !on;
  }

  function formatMarkdown(text) {
    return escapeHtml(text || "")
      .replace(/\[([^\]]+)\]\(([^)]+)\)/g, '<a href="$2" target="_blank" rel="noopener">$1</a>')
      .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
      .replace(/_(.+?)_/g, "<em>$1</em>")
      .replace(/`([^`]+)`/g, "<code>$1</code>")
      .replace(/\n/g, "<br/>");
  }

  function escapeHtml(text) {
    return String(text)
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;");
  }

  async function refreshIntegrationStatus() {
    if (!integrationStatus) return;
    try {
      const res = await fetch("/api/health");
      const data = await res.json();
      const i = data.integrations || {};
      integrationStatus.textContent =
        `Live — OpenAI ${yn(i.azureOpenAi)} · Search ${yn(i.azureSearch)} · SF app ${yn(i.salesforceOAuthApp)} · Planview app ${yn(i.planviewOAuthApp)} · Graph ${yn(i.graphCalendar)}. Sample data fills gaps.`;
    } catch {
      integrationStatus.textContent = "Integration status unavailable.";
    }
  }

  function yn(v) { return v ? "on" : "sample"; }

  async function refreshTenantList() {
    if (!tenantList) return;
    try {
      const res = await fetch("/api/connections");
      const data = await res.json();
      tenantList.innerHTML = "";
      (data || []).forEach((c) => {
        const li = document.createElement("li");
        li.textContent = `${c.provider} · ${c.customerName || c.customerKey} · ${c.status}`;
        tenantList.appendChild(li);
      });
      if (!data?.length) {
        tenantList.innerHTML = "<li>None yet — connect from chat.</li>";
      }
    } catch {
      tenantList.innerHTML = "<li>Could not load connections.</li>";
    }
  }

  window.addEventListener("message", (ev) => {
    if (ev.data?.type === "salesbasic-connected") {
      refreshTenantList();
      appendMessage(
        "assistant",
        `**${ev.data.provider || "Tenant"}** connected for \`${ev.data.customerKey || "org"}\`. Ask me about accounts, licenses, health, or products — I'll use the linked tenant when relevant.`,
        "tenant"
      );
      renderQuickReplies(["What licenses do we have?", "What is Agentforce?", "Book a meeting"]);
    }
  });

  refreshIntegrationStatus();
  refreshTenantList();
  boot();
})();
