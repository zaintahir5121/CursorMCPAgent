(() => {
  const launcher = document.getElementById("chatLauncher");
  const heroOpen = document.getElementById("openChatHero");
  const widget = document.getElementById("chatWidget");
  const closeBtn = document.getElementById("closeChat");
  const form = document.getElementById("chatForm");
  const input = document.getElementById("chatInput");
  const messages = document.getElementById("messages");
  const quickReplies = document.getElementById("quickReplies");
  const typing = document.getElementById("typing");
  const statusPill = document.getElementById("sdrStatus");

  let sessionId = localStorage.getItem("salesbasic.sessionId") || null;
  let started = false;
  const params = new URLSearchParams(window.location.search);

  function openWidget() {
    widget.hidden = false;
    input.focus();
    if (!started) {
      started = true;
      startConversation();
    }
  }

  function closeWidget() {
    widget.hidden = true;
  }

  launcher.addEventListener("click", openWidget);
  heroOpen?.addEventListener("click", openWidget);
  closeBtn.addEventListener("click", closeWidget);

  form.addEventListener("submit", async (e) => {
    e.preventDefault();
    const text = input.value.trim();
    if (!text) return;
    input.value = "";
    await sendMessage(text);
  });

  async function startConversation() {
    setTyping(true);
    try {
      const res = await fetch("/api/chat/start", { method: "POST" });
      const data = await res.json();
      sessionId = data.sessionId;
      localStorage.setItem("salesbasic.sessionId", sessionId);
      updateStatus(data);
      appendMessage("assistant", data.reply, data.agent);
      renderQuickReplies(data.quickReplies || []);

      // Auto form-follow-up / campaign plays from URL (?form=1&campaign=linkedin&domain=helixops.example)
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
    statusPill.dataset.goal = goal;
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

    messages.appendChild(el);
    scrollMessagesToEnd();
  }

  function renderQuickReplies(items) {
    quickReplies.innerHTML = "";
    items.forEach((label) => {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.textContent = label;
      btn.addEventListener("click", () => sendMessage(label));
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
    return escapeHtml(text)
      .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
      .replace(/_(.+?)_/g, "<em>$1</em>")
      .replace(/`([^`]+)`/g, "<code>$1</code>")
      .replace(/\n/g, "<br/>");
  }

  function escapeHtml(text) {
    return text
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;");
  }

  const uploadForm = document.getElementById("uploadForm");
  const uploadStatus = document.getElementById("uploadStatus");
  const integrationStatus = document.getElementById("integrationStatus");

  async function refreshIntegrationStatus() {
    if (!integrationStatus) return;
    try {
      const res = await fetch("/api/documents/status");
      const data = await res.json();
      integrationStatus.textContent =
        `Integrations — OpenAI: ${data.azureOpenAi ? "on" : "local fallback"} · Search: ${data.azureSearch ? "on" : "local vectors"} · Salesforce: ${data.salesforce ? "on" : "sample CRM"} · Graph calendar: ${data.graphCalendar ? "on" : "local slots"} · model ${data.chatDeployment} / ${data.embeddingDeployment}`;
    } catch {
      integrationStatus.textContent = "Integration status unavailable.";
    }
  }

  uploadForm?.addEventListener("submit", async (e) => {
    e.preventDefault();
    const fileInput = document.getElementById("uploadFile");
    const file = fileInput?.files?.[0];
    if (!file) return;
    const body = new FormData();
    body.append("file", file);
    body.append("vendor", document.getElementById("uploadVendor")?.value || "handbook");
    const title = document.getElementById("uploadTitle")?.value?.trim();
    if (title) body.append("title", title);
    const headers = {};
    const adminKey = document.getElementById("uploadAdminKey")?.value?.trim();
    if (adminKey) headers["X-Admin-Key"] = adminKey;
    uploadStatus.textContent = "Indexing…";
    try {
      const res = await fetch("/api/documents/upload", { method: "POST", body, headers });
      const data = await res.json();
      if (!res.ok) {
        uploadStatus.textContent = data.message || "Upload failed.";
        return;
      }
      uploadStatus.textContent = data.message || `Indexed ${data.chunkCount} chunks (${data.indexMode}).`;
      fileInput.value = "";
    } catch (err) {
      console.error(err);
      uploadStatus.textContent = "Upload failed — check the API is running.";
    }
  });

  refreshIntegrationStatus();
})();
