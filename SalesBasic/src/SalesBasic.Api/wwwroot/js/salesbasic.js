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

  let sessionId = localStorage.getItem("salesbasic.sessionId") || null;
  let started = false;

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
      appendMessage("assistant", data.reply, data.agent);
      renderQuickReplies(data.quickReplies || []);
    } catch (err) {
      appendMessage("assistant", "I couldn't start the session. Please refresh and try again.");
      console.error(err);
    } finally {
      setTyping(false);
    }
  }

  async function sendMessage(text) {
    appendMessage("user", text);
    renderQuickReplies([]);
    setTyping(true);
    try {
      const res = await fetch("/api/chat/message", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ sessionId, message: text, channel: "web" })
      });
      const data = await res.json();
      sessionId = data.sessionId;
      localStorage.setItem("salesbasic.sessionId", sessionId);
      appendMessage("assistant", data.reply, data.agent);
      renderQuickReplies(data.quickReplies || []);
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

  function appendMessage(role, content, agent) {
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
})();
