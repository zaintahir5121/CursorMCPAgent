(() => {
  const chat = document.getElementById("chat");
  const form = document.getElementById("form");
  const input = document.getElementById("input");
  let domainPref = "auto";
  let sessionId = localStorage.getItem("agone.sessionId") || crypto.randomUUID();
  localStorage.setItem("agone.sessionId", sessionId);

  document.querySelectorAll(".chip").forEach((btn) => {
    btn.addEventListener("click", () => {
      document.querySelectorAll(".chip").forEach((b) => b.classList.remove("active"));
      btn.classList.add("active");
      domainPref = btn.dataset.domain;
      if (domainPref === "auto") {
        // clear lock by rotating session when user returns to auto intentionally after explicit lock? keep session.
      }
    });
  });

  function addBubble(text, who) {
    const el = document.createElement("div");
    el.className = "bubble " + who;
    el.textContent = text;
    chat.appendChild(el);
    el.scrollIntoView({ behavior: "smooth", block: "nearest" });
  }

  function renderClarification(data) {
    addBubble(data.summary || "Need a bit more detail.", "bot");
    (data.clarifyingQuestions || []).forEach((q) => addBubble(q, "bot"));
  }

  function renderCard(data) {
    const el = document.createElement("div");
    el.className = "card";
    const roles = (data.primary?.licenseGuidance?.rolesOrTiers || [])
      .map((r) => `<li><strong>${escapeHtml(r.name)}</strong> — ${escapeHtml(r.whenToUse)}</li>`)
      .join("");
    const tips = (data.tips || []).map((t) => `<li>${escapeHtml(t)}</li>`).join("");
    const addons = (data.addons || []).map((a) => `<li><strong>${escapeHtml(a.productName)}</strong> — ${escapeHtml(a.why)}</li>`).join("");
    const citations = (data.citations || []).map((c) => `<li>${escapeHtml(c.title)}${c.url ? ` — <a href="${escapeHtml(c.url)}" target="_blank" rel="noopener">source</a>` : ""}</li>`).join("");
    const mail = data.salesHandoff?.mailtoUrl || "#";
    const tel = data.salesHandoff?.telUrl || "#";
    el.innerHTML = `
      <div class="domain">${escapeHtml(data.domain || "")} · ${escapeHtml(data.confidence || "")} confidence</div>
      <h2>${escapeHtml(data.primary?.productName || "Recommendation")}</h2>
      <p class="why">${escapeHtml(data.primary?.why || data.summary || "")}</p>
      <strong>License guidance</strong>
      <p>${escapeHtml(data.primary?.licenseGuidance?.recommendation || "")}</p>
      <ul>${roles}</ul>
      ${addons ? `<strong>Add-ons</strong><ul>${addons}</ul>` : ""}
      <div class="tips"><strong>Tips</strong><ul>${tips}</ul></div>
      ${citations ? `<details><summary>Sources</summary><ul>${citations}</ul></details>` : ""}
      <div class="actions">
        ${data.salesHandoff?.enabled ? `<a class="btn primary" href="${mail}">Email Sales</a>` : ""}
        ${data.salesHandoff?.telUrl ? `<a class="btn ghost" href="${tel}">Call Sales</a>` : ""}
      </div>`;
    chat.appendChild(el);
    el.scrollIntoView({ behavior: "smooth", block: "nearest" });
  }

  function escapeHtml(s) {
    return String(s ?? "")
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;")
      .replaceAll('"', "&quot;");
  }

  addBubble("Tell me what you need. I stay in Planview or Salesforce context — not both at once.", "bot");

  form.addEventListener("submit", async (e) => {
    e.preventDefault();
    const text = input.value.trim();
    if (!text) return;
    addBubble(text, "user");
    input.value = "";
    addBubble("Searching knowledge base…", "bot");

    try {
      const res = await fetch("/api/advise", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ message: text, domainPreference: domainPref, sessionId })
      });
      const data = await res.json();
      if (data.sessionId) {
        sessionId = data.sessionId;
        localStorage.setItem("agone.sessionId", sessionId);
      }
      // remove last "searching" bubble
      const bots = [...chat.querySelectorAll(".bubble.bot")];
      const last = bots[bots.length - 1];
      if (last && last.textContent === "Searching knowledge base…") last.remove();

      if (data.type === "clarification") renderClarification(data);
      else renderCard(data);
    } catch (err) {
      addBubble("Sorry — the advisor service failed. Check IIS / API logs.", "bot");
      console.error(err);
    }
  });
})();
