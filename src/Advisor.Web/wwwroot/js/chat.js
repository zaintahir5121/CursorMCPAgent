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
    });
  });

  function addBubble(text, who) {
    const el = document.createElement("div");
    el.className = "bubble " + who;
    el.textContent = text;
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

  function handoffLabel(intent) {
    if (intent === "pricing") return "Request pricing";
    if (intent === "workshop") return "Request a workshop";
    return "Book a discovery session";
  }

  function sourceLine(citations) {
    const list = (citations || []).slice(0, 3);
    if (!list.length) return "";
    const links = list
      .map((c) => (c.url
        ? `<a href="${escapeHtml(c.url)}" target="_blank" rel="noopener">${escapeHtml(c.title)}</a>`
        : escapeHtml(c.title)))
      .join(" · ");
    return `<div class="sources">Sources: ${links}</div>`;
  }

  function renderClarification(data) {
    const q = (data.clarifyingQuestions || [])[0];
    addBubble((data.summary || "Need a bit more detail.") + (q ? " " + q : ""), "bot");
  }

  function renderDiscovery(data) {
    const d = data.discovery;
    const el = document.createElement("div");
    el.className = "card tight";
    const title = d.hypothesis === "Both"
      ? "AdaptiveWork + Portfolios"
      : d.hypothesis === "NeedMoreEvidence"
        ? "Need more evidence"
        : d.hypothesis === "Portfolios"
          ? "Planview Portfolios"
          : "AdaptiveWork";
    const products = (d.productsToValidate || []).slice(0, 3).join(", ");
    const question = (d.openQuestions || [])[0];
    const mail = data.salesHandoff?.mailtoUrl || "#";
    const tel = data.salesHandoff?.telUrl || "#";
    el.innerHTML = `
      <div class="domain">Planview · hypothesis</div>
      <h2>${escapeHtml(title)}</h2>
      <p class="why">${escapeHtml(data.primary?.why || "")}</p>
      ${products ? `<p class="line"><strong>Validate:</strong> ${escapeHtml(products)}</p>` : ""}
      <p class="line"><strong>Service:</strong> ${escapeHtml(d.serviceName || "PortfolioNow Advisory")}</p>
      ${question ? `<p class="line ask">${escapeHtml(question)}</p>` : ""}
      ${d.note ? `<p class="note">${escapeHtml(d.note)}</p>` : ""}
      ${sourceLine(data.citations)}
      <div class="actions">
        ${data.salesHandoff?.enabled ? `<a class="btn primary" href="${mail}">${escapeHtml(handoffLabel(d.handoffIntent))}</a>` : ""}
        ${data.salesHandoff?.telUrl ? `<a class="btn ghost" href="${tel}">Call</a>` : ""}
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
    el.className = "card tight";
    const tip = (data.tips || [])[0];
    const license = data.primary?.licenseGuidance?.recommendation || "";
    const mail = data.salesHandoff?.mailtoUrl || "#";
    const tel = data.salesHandoff?.telUrl || "#";
    el.innerHTML = `
      <div class="domain">${escapeHtml(data.domain || "")}</div>
      <h2>${escapeHtml(data.primary?.productName || "Recommendation")}</h2>
      <p class="why">${escapeHtml(data.primary?.why || data.summary || "")}</p>
      ${license ? `<p class="line"><strong>License:</strong> ${escapeHtml(license)}</p>` : ""}
      ${tip ? `<p class="line"><strong>Tip:</strong> ${escapeHtml(tip)}</p>` : ""}
      ${sourceLine(data.citations)}
      <div class="actions">
        ${data.salesHandoff?.enabled ? `<a class="btn primary" href="${mail}">Talk to Sales</a>` : ""}
        ${data.salesHandoff?.telUrl ? `<a class="btn ghost" href="${tel}">Call</a>` : ""}
      </div>`;
    chat.appendChild(el);
    el.scrollIntoView({ behavior: "smooth", block: "nearest" });
  }

  addBubble("Ask a Planview or Salesforce need. Keep it short — I’ll answer short.", "bot");

  form.addEventListener("submit", async (e) => {
    e.preventDefault();
    const text = input.value.trim();
    if (!text) return;
    addBubble(text, "user");
    input.value = "";
    addBubble("…", "bot");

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
      const bots = [...chat.querySelectorAll(".bubble.bot")];
      const last = bots[bots.length - 1];
      if (last && last.textContent === "…") last.remove();

      if (data.type === "clarification") renderClarification(data);
      else renderCard(data);
    } catch (err) {
      addBubble("Advisor failed. Check IIS / API logs.", "bot");
      console.error(err);
    }
  });
})();
