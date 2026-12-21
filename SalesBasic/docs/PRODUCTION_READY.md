# SalesBasic — Production MCP bridge guide

SalesBasic is your company’s **multi-customer agent** for Salesforce and Planview:

1. Any existing or new customer admin signs in with username/password (or SSO) **on Salesforce or Planview** and grants admin consent  
2. That connects their tenant to **SalesBasic MCP** (OAuth refresh token stored — **never** the password)  
3. Whatever the user asks in chat is routed to the right **Salesforce / Planview MCP tool**  
4. MCP returns data → your **company LLM** (Azure OpenAI) processes it → answer shown in chat  

---

## 1. Architecture

```text
Customer admin                 Salesforce / Planview              SalesBasic
──────────────                 ─────────────────────              ──────────
Connect  ──authorize──►        Login (email/password or SSO)
                               Allow (admin consent)        ──►  Store refresh token
                                                                   for CustomerKey

End user chat question
        │
        ▼
┌───────────────────┐     ┌──────────────────────────┐     ┌─────────────────┐
│ SalesBasic agent  │────►│ Salesforce / Planview MCP│────►│ Company LLM     │
│ (tenant bridge)   │     │ tools (/mcp + internal)  │     │ (Azure OpenAI)  │
└───────────────────┘     └──────────────────────────┘     └────────┬────────┘
                                                                    │
                                                                    ▼
                                                              Chat reply
```

| Do | Don’t |
|----|--------|
| Sign in on **Salesforce’s / Planview’s** hosted login | Paste passwords into SalesBasic |
| One Connected App + many customers | Invent CRM rows when not connected |
| Route live org Q&A through **MCP tools** then **LLM** | Dump raw API JSON to end users without synthesis |
| PKCE S256 for Salesforce Connected Apps | Disable PKCE if the app requires it |

Until connected: **advisory RAG** only.

---

## 2. MCP tools (Salesforce & Planview)

Exposed at `http(s)://{host}/mcp` and used internally by chat:

| Tool | Purpose |
|------|---------|
| `salesforce_ask` | **Ask anything** about a connected SF org (MCP → LLM; MCP direct if LLM down) |
| `planview_ask` | **Ask anything** about a connected Planview tenant (MCP → LLM; MCP direct if LLM down) |
| `tenant_mcp_ask` | Same for either/both providers |
| `salesforce_health` | Live userinfo + object counts |
| `salesforce_fetch` | accounts / contacts / opportunities / leads / users |
| `salesforce_snapshot` | health + sample CRM rows |
| `salesforce_lookup_customer` | Match account/contact by email/company |
| `planview_tenant_health` | Tenant health |
| `planview_tenant_snapshot` | Purchased + usage |
| `tenant_list_connections` | List connected customers (no secrets) |

SDR tools (`discovery_*`, `knowledge_*`, `advisory_*`) remain available for Copilot Studio / Nexa.

---

## 3. Prerequisites

1. .NET 9 SDK  
2. Public Base URL (e.g. `https://salesbasic.yourdomain.com` or `http://localhost:5283`)  
3. Salesforce Connected App (Consumer Key/Secret), scopes `api`, `refresh_token`, `offline_access`  
4. Optional Planview OAuth Client ID/Secret + Auth/Token/API URLs  
5. **Azure OpenAI** (recommended) — company LLM that turns MCP JSON into answers  
6. Optional: Azure AI Search, Graph, Key Vault  

---

## 4. One-time setup (your company)

### Salesforce Connected App
1. Setup → App Manager → New Connected App → Enable OAuth  
2. Callback: `{Public Base URL}/api/connections/salesforce/callback`  
3. Scopes: api + refresh_token / offline_access; enable PKCE if offered  
4. Put Consumer Key/Secret into `appsettings.json` → `SalesBasic:SalesforceClientId` / `SalesforceClientSecret` (or env vars)

### Planview
Register `{Public Base URL}/api/connections/planview/callback`, put Client ID/Secret + URLs into `appsettings.json`.

### Company LLM
Set Azure OpenAI endpoint + API key + chat deployment. If the company LLM is **not configured** or the call **fails**, chat still returns the **MCP tool result** and shows exactly why the LLM was skipped (no silent failure).

Keep **`AllowDemoIntegrations=false`** in production.

---

## 5. Per-customer connect (any SF / PV customer)

1. Chat → **Connect Salesforce** or **Connect Planview**  
2. Customer key (My Domain prefix) + admin email as **login hint only**  
3. Admin enters password on the **vendor page** → Allow  
4. Browser binds `boundCustomerKey`; chat now uses MCP for that org  

Repeat for each customer. Tokens are isolated by `CustomerKey`.

---

## 6. Chat examples (after connect)

| User says | MCP path |
|-----------|----------|
| Show my Accounts | `salesforce_fetch` → LLM |
| Show Opportunities / Contacts / Leads | `salesforce_fetch` → LLM |
| Run SF health check | `salesforce_health` → LLM |
| What did we buy / usage | `planview_tenant_snapshot` → LLM |
| What is Agentforce? | RAG knowledge (not CRM MCP) |

External clients can call `tenant_mcp_ask` on `/mcp` with the same flow. The caller must be signed in or send `X-Admin-Key`.

---

## 7. Security

- Passwords: only on Salesforce/Planview  
- Stored: your Connected App secret + per-customer refresh tokens (Key Vault in Azure)  
- MCP payloads: processed by your LLM; do not log tokens  
- Demo tokens: blocked when `AllowDemoIntegrations=false`  

---

## 8. Run locally

```bash
cd SalesBasic
dotnet restore SalesBasic.sln
dotnet build SalesBasic.sln
dotnet run --project src/SalesBasic.Api --urls http://0.0.0.0:5283
```

1. Edit `appsettings.json` → PublicBaseUrl + Client ID/Secret (+ Azure OpenAI) → restart API → open `http://localhost:5283`
   Development uses local SQL Server from `appsettings.Development.json` and creates the `SalesBasic` database if it is missing. Sign-in reads the seller from that database.
2. Connected App callback = `http://localhost:5283/api/connections/salesforce/callback`  
3. Connect → vendor login → Allow  
4. Ask `Show my Accounts` (MCP + LLM)  
5. Optional: Copilot / MCP client → `http://localhost:5283/mcp`  

In-product: [`/connect-guide.html`](../src/SalesBasic.Api/wwwroot/connect-guide.html)  
Flows & credentials: [`HOW_IT_WORKS.md`](HOW_IT_WORKS.md)

---

## 9. Deploy checklist

- [ ] `AllowDemoIntegrations=false`  
- [ ] Public Base URL = production HTTPS  
- [ ] Connected App callback matches production  
- [ ] Secrets in Key Vault / App Secrets  
- [ ] Azure OpenAI configured for company LLM  
- [ ] Persist connections store across deploys  
- [ ] Smoke: Connect trial org → chat “Show my Accounts” → MCP tools footnote in reply  
- [ ] `/mcp` reachable for approved clients  

---

## 10. Troubleshooting

| Symptom | Fix |
|---------|-----|
| `missing required code challenge` | Current build + PKCE; restart; Connect again |
| Connect not configured | Save Client ID/Secret + Public Base URL |
| Chat still advisory | Complete Allow; confirm connection list |
| “Company LLM not used” / MCP tool result only | Configure Azure OpenAI (endpoint, key, chat deployment) or fix failed LLM call |
| MCP tool FAILED in reply | Read **What is wrong** in the reply — reconnect tenant or fix OAuth/scopes |
| Empty Accounts | MCP OK but org empty — create sample data in Salesforce |
