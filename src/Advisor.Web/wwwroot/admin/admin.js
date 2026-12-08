(() => {
  const keyEl = document.getElementById("adminKey");
  const logEl = document.getElementById("log");
  const statsEl = document.getElementById("stats");
  keyEl.value = localStorage.getItem("agone.adminKey") || "";

  function headers(json = false) {
    const h = { "X-AGONE-Admin-Key": keyEl.value || "" };
    if (json) h["Content-Type"] = "application/json";
    return h;
  }

  function log(msg) {
    logEl.textContent = typeof msg === "string" ? msg : JSON.stringify(msg, null, 2);
  }

  function renderStats(s) {
    statsEl.innerHTML = `
      <div class="stat"><b>${s.planviewProducts}</b>Planview</div>
      <div class="stat"><b>${s.salesforceProducts}</b>Salesforce</div>
      <div class="stat"><b>${s.totalChunks}</b>RAG chunks</div>
      <div class="stat"><b>${new Date(s.loadedAt).toLocaleString()}</b>Loaded</div>`;
  }

  keyEl.addEventListener("change", () => localStorage.setItem("agone.adminKey", keyEl.value));

  document.getElementById("btnStats").onclick = async () => {
    const res = await fetch("/api/kb/stats");
    const s = await res.json();
    renderStats(s);
    log(s);
  };

  document.getElementById("btnReload").onclick = async () => {
    const res = await fetch("/api/admin/kb/reload", { method: "POST", headers: headers() });
    const body = await res.json();
    if (!res.ok) return log(body);
    renderStats(body);
    log(body);
  };

  document.getElementById("btnImport").onclick = async () => {
    localStorage.setItem("agone.adminKey", keyEl.value);
    const replace = document.getElementById("replaceDomain").checked;
    const res = await fetch(`/api/admin/kb/import?replace=${replace}`, {
      method: "POST",
      headers: headers(true),
      body: document.getElementById("catalogJson").value
    });
    const body = await res.json();
    if (!res.ok) return log(body);
    renderStats(body);
    log(body);
  };

  document.getElementById("btnUpsert").onclick = async () => {
    localStorage.setItem("agone.adminKey", keyEl.value);
    const res = await fetch("/api/admin/kb/products", {
      method: "POST",
      headers: headers(true),
      body: document.getElementById("productJson").value
    });
    log(await res.json());
  };

  document.getElementById("btnDoc").onclick = async () => {
    localStorage.setItem("agone.adminKey", keyEl.value);
    const domain = document.getElementById("docDomain").value;
    const file = document.getElementById("docFile").files[0];
    if (!file) return log("Choose a file first");
    const fd = new FormData();
    fd.append("file", file);
    const res = await fetch(`/api/admin/kb/documents/${domain}`, {
      method: "POST",
      headers: { "X-AGONE-Admin-Key": keyEl.value },
      body: fd
    });
    const body = await res.json();
    if (res.ok) renderStats(body);
    log(body);
  };

  document.getElementById("btnStats").click();
})();
