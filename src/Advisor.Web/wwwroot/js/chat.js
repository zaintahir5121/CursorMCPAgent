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

  function handoffLabel(intent) {
    if (intent === "pricing") return "Request pricing";
    if (intent === "workshop") return "Request a workshop";
    return "Book a discovery session";
  }

  function renderDiscovery(data) {
    const d = data.discovery;
    const el = document.createElement("div");
    el.className = "card";
    const triggers = (d.triggerPhrases || []).map((t) => `<li>${escapeHtml(t)}</li>`).join("");
    const caps = (d.capabilities || []).map((t) => `<li>${escapeHtml(t)}</li>`).join("");
    const products = (d.productsToValidate || []).map((t) => `<li>${escapeHtml(t)}</li>`).join("");
    const questions = (d.openQuestions || []).slice(0, 2).map((t) => `<li>${escapeHtml(t)}</li>`).join("");
    const citations = (data.citations || []).map((c) => `<li>${escapeHtml(c.title)}${c.url ? ` — <a href="${escapeHtml(c.url)}" target="_blank" rel="noopener">source</a>` : ""}</li>`).join("");
    const mail = data.salesHandoff?.mailtoUrl || "#";
    const tel = data.salesHandoff?.telUrl || "#";
    const title = d.hypothesis === "Both"
      ? "AdaptiveWork and Portfolios"
      : d.hypothesis === "NeedMoreEvidence"
        ? "Need more evidence"
        : d.hypothesis === "Portfolios"
          ? "Planview Portfolios"
          : "AdaptiveWork";
    el.innerHTML = `
      <div class="domain">Planview · first-pass hypothesis · ${escapeHtml(data.confidence || "medium")}</div>
      <h2>${escapeHtml(title)}</h2>
      <p class="why">${escapeHtml(d.problemRestatement || data.summary || "")}</p>
      <p>${escapeHtml(data.primary?.why || "")}</p>
      ${d.note ? `<p class="note">${escapeHtml(d.note)}</p>` : ""}
      <strong>What you said</strong>
      ${triggers ? `<ul>${triggers}</ul>` : "<p>No delivery or investment signal yet.</p>"}
      ${caps ? `<strong>Capabilities</strong><ul>${caps}</ul>` : ""}
      ${products ? `<strong>Products to validate</strong><ul>${products}</ul>` : ""}
      <strong>Aventra service</strong>
      <p><strong>${escapeHtml(d.serviceName || "")}</strong> — ${escapeHtml(d.serviceWhy || "")}</p>
      ${questions ? `<strong>Open questions</strong><ul>${questions}</ul>` : ""}
      <p class="disclaimer">${escapeHtml(data.disclaimer || "")}</p>
      ${citations ? `<details><summary>Sources</summary><ul>${citations}</ul></details>` : ""}
      <div class="actions">
        ${data.salesHandoff?.enabled ? `<a class="btn primary" href="${mail}">${escapeHtml(handoffLabel(d.handoffIntent))}</a>` : ""}
        ${data.salesHandoff?.telUrl ? `<a class="btn ghost" href="${tel}">Call Aventra</a>` : ""}
      </div>`;
    chat.appendChild(el);
    el.scrollIntoView({ behavior: "smooth", block: "nearest" });
  }

  function renderCard(data) {
    if (data.discovery) {
      renderDiscovery(data);
      return;
    }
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

  addBubble("Tell me the business challenge. On Planview I return a first-pass hypothesis for a consultant to validate, not an automatic product selection.", "bot");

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
