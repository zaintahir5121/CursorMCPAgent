# SalesBasic — How it works & where to get everything

This guide explains the **end-to-end flow**, what each integration does, and **where you obtain** each credential. Demo mode works without secrets (local/sample data). Live cloud features turn on when you add values under [Apps > App Secrets](https://cursor.com/dashboard/apps/security/secrets).

---

## 1. Big picture

```text
Visitor (web chat / REST / Copilot via /mcp)
        │
        ▼
┌───────────────────┐
│ Sales Coordinator │  routes to agents
└─────────┬─────────┘
          │
   ┌──────┼──────┬──────────┬──────────┬──────────┐
   ▼      ▼      ▼          ▼          ▼          ▼
Discovery Knowledge Tenant   Meeting  Recommend  Handoff
          (RAG)   MCP bridge (Graph)   / Pitch    (CRM)
                    │
                    ▼
           Salesforce / Planview MCP tools
                    │
                    ▼
           Company LLM (Azure OpenAI) → chat reply
           (tokens from admin-consent OAuth; no passwords stored)
```

| Piece | What it does | Works without secrets? |
|-------|--------------|------------------------|
| Chat SDR plays | Qualify, deflect, nurture, book, pitch | Yes (local) |
| RAG answers | Search knowledge + uploaded handbooks | Yes (local vectors); better with Azure OpenAI + Search |
| Salesforce CRM | Lookup account/opps; create lead on handoff | Yes (sample JSON); live with Connected App |
| Planview tenant | Health, purchased SKUs, usage | Yes (sample + demo consent); live with Planview OAuth |
| Calendar | Offer/book meetings | Yes (local slots); live with Microsoft Graph |
| Teams notify | Alert sales on handoff | Archives locally if webhook unset |

---

## 2. User flows

### A. Inbound chat (prospect)

1. Opens site → Reply.io-style widget → `POST /api/chat/start`
2. Shares interest / company / email → Discovery + ICP
3. Optional: VIP match (e.g. HelixOps) → ABM greeting
4. Asks product questions → **Knowledge/RAG** (public JSON + uploaded PDFs)
5. Existing customer signals → Salesforce enrich + Planview snapshot (if connected)
6. Books a meeting → Graph calendar (or local slots) → Salesforce lead + Teams/Slack briefing

**Try without cloud:**  
`dotnet run --project src/SalesBasic.Api` → open chat → `Both` → `HelixOps` → book a meeting.

### B. Connect a customer tenant (admin consent — no passwords in SalesBasic)

**In-product guide:** open [`/connect-guide.html`](/connect-guide.html). **Production checklist:** [`PRODUCTION_READY.md`](PRODUCTION_READY.md).

1. On the chat home, click **Connect Salesforce** or **Connect Planview** (or ask the bot “Connect Salesforce”)
2. Enter customer key (Salesforce **My Domain** prefix), display name, admin email as **login hint only**
3. **Open vendor login → Allow** → admin enters email/password (or SSO) **on Salesforce/Planview**, then consents
4. Callback stores a **per-customer** refresh token under `App_Data/connections/`; chat binds `boundCustomerKey`
5. Ask normally afterward (“show my accounts”, “run SF health check”) — live REST for that org; RAG for product Q&A

SalesBasic **never** stores Salesforce/Planview passwords. Production keeps `AllowDemoIntegrations=false`.

#### Example: Salesforce trial created with Gmail

1. Sign in at [login.salesforce.com](https://login.salesforce.com) with your Gmail trial user  
2. Setup → **My Domain** → note the prefix (customer key), or use `gmail.com` for demo  
3. Setup → App Manager → **New Connected App** → enable OAuth  
4. Callback: `{SALESBASIC_PUBLIC_BASE_URL}/api/connections/salesforce/callback`  
5. Put Consumer Key/Secret in App Secrets (`SALESFORCE_CLIENT_ID` / `SALESFORCE_CLIENT_SECRET`)  
6. In chat: Connect Salesforce → login hint = your `@gmail.com` → Allow  

Full screenshots-level steps: **connect-guide.html → Salesforce (Gmail trial)**.

### C. Handbook / PDF into RAG

1. `POST /api/documents/upload` (or wire an admin upload later) with PDF/DOCX/TXT  
2. Chunks → embeddings → local vectors (and Azure AI Search when configured)  
3. Chat: “What does the handbook say about …?”

### D. Planview trial, then health / bought / usage

Open a tenant first. Self-serve 30-day trials, no card, are listed on [planview.com/demos](https://www.planview.com/demos/): [AgilePlace](https://www.planview.com/products-solutions/products/agileplace/get-agileplace/) and [ProjectPlace](https://www.planview.com/products-solutions/products/projectplace/enterprise-trial/). AdaptiveWork is requested from Planview, then you sign in on the host they send. Full steps, including the next customer: [`/connect-guide.html#planview-trial`](/connect-guide.html#planview-trial).

1. Connect Planview for that customer key (one OAuth app, a new key per customer)  
2. UI buttons **Run Planview health check** / **Show purchased + usage**  
   or chat: *Run a Planview health check and show what they bought and usage*  
3. APIs:
   - `GET /api/connections/{customer}/planview/health`
   - `GET /api/connections/{customer}/planview/purchased`
   - `GET /api/connections/{customer}/planview/usage`
   - `GET /api/connections/{customer}/planview/snapshot`

---

## 3. OAuth flows (no username/password stored)

### Salesforce (per customer)

```text
SalesBasic → authorize URL (PKCE S256 + prompt=consent + login_hint)
    → Customer admin logs into Salesforce
    → Org grants Connected App scopes
    → callback /api/connections/salesforce/callback
    → store refresh_token keyed by customer domain
    → agent refreshes access_token and calls Salesforce REST
```

**Callback URL to register on the Connected App:**  
`{SALESBASIC_PUBLIC_BASE_URL}/api/connections/salesforce/callback`

### Planview (per customer)

```text
SalesBasic → Planview authorize (prompt=consent)
    → Customer Planview admin consents
    → callback /api/connections/planview/callback
    → store tokens per customer
    → GET health / entitlements / usage with Bearer token
```

### Entra admin consent (multi-tenant)

```text
SalesBasic → login.microsoftonline.com/{tenant|organizations}/adminconsent
    → Customer Entra admin approves Graph app
    → callback /api/connections/entra/callback
    → record tenant id + consent (calendar/API for that customer)
```

---

## 4. Where to get each credential

Put secrets only in [Apps > App Secrets](https://cursor.com/dashboard/apps/security/secrets) (not Cloud Agent secrets). Declined secrets stay optional — demo fallbacks keep working.

### Azure OpenAI / Foundry (RAG chat + embeddings)

| Secret | Where to get it |
|--------|-----------------|
| `AZURE_OPENAI_ENDPOINT` | [Azure Portal](https://portal.azure.com) → your Azure OpenAI / AI Foundry resource → **Keys and Endpoint** → Endpoint |
| `AZURE_OPENAI_API_KEY` | Same blade → Key 1 / Key 2 |
| `AZURE_OPENAI_CHAT_DEPLOYMENT` | Azure OpenAI → **Deployments** → create/deploy model (e.g. `gpt-4.2` or your chat model name) |
| `AZURE_OPENAI_EMBEDDING_DEPLOYMENT` | Same → deploy `text-embedding-3-large` (or compatible) |

Without these: local hash embeddings + keyword retrieval still answer from files/uploads.

### Azure Foundry speech (talking agent)

Full setup, including Foundry deployments, Azure Speech, memory, and the status check: [`SPEAKING_AVATAR.md`](SPEAKING_AVATAR.md).

| Secret | Where to get it |
|--------|-----------------|
| `AZURE_OPENAI_TTS_DEPLOYMENT` | Azure AI Foundry → **Deployments** → deploy `gpt-4o-mini-tts`. Name it `salesbasic-tts` or leave the app to find that name |
| `AZURE_OPENAI_STT_DEPLOYMENT` | Same → deploy `gpt-4o-mini-transcribe`. Name it `salesbasic-stt` |
| `AZURE_OPENAI_TTS_VOICE` | Optional. Default `marin` |
| `AZURE_SPEECH_KEY` / `AZURE_SPEECH_REGION` | Optional Azure AI Speech resource. Used for speak and listen when Foundry speech is not deployed. Voice default `en-US-Ava:DragonHDLatestNeural` |

The portrait sits beside the chat send button. **Speak with Sales Basic** calls `/api/speech/listen` and `/api/speech/speak` after sign-in. The mouth follows the neural audio. If speech is not deployed, the browser voice is used. Buyer memory is stored with the chat session and recalled on the next visit.

### Azure AI Search (vector index)

| Secret | Where to get it |
|--------|-----------------|
| `AZURE_SEARCH_ENDPOINT` | Azure Portal → AI Search service → Overview → URL |
| `AZURE_SEARCH_API_KEY` | AI Search → **Keys** → Primary admin key |
| `AZURE_SEARCH_INDEX_NAME` | You choose (default `salesbasic-knowledge`); app can create the index |

Without these: chunks stay in `App_Data/vectors/chunks.json`.

### Salesforce Connected App (admin-consent OAuth)

| Secret | Where to get it |
|--------|-----------------|
| `SALESFORCE_CLIENT_ID` | Salesforce Setup → **App Manager** → New Connected App → Consumer Key |
| `SALESFORCE_CLIENT_SECRET` | Same Connected App → Consumer Secret |
| `SALESFORCE_LOGIN_URL` | `https://login.salesforce.com` (prod) or `https://test.salesforce.com` (sandbox) |
| `SALESFORCE_INSTANCE_URL` | Optional; returned by token response (e.g. `https://yourorg.my.salesforce.com`) |
| `SALESFORCE_REFRESH_TOKEN` | Optional **global** fallback only; prefer per-customer consent from the chat **Connect Salesforce** flow |

**Connected App settings to enable:**
- Enable OAuth Settings  
- Callback URL = `{public-base}/api/connections/salesforce/callback`  
- Scopes: `api`, `refresh_token`, `offline_access` (or Full Access for admin testing)  
- Require admin approval / use **prompt=consent** (SalesBasic already sends this)

Docs: [Salesforce Connected Apps](https://help.salesforce.com/s/articleView?id=sf.connected_app_create.htm)

### Planview OAuth app (customer tenant APIs)

| Secret | Where to get it |
|--------|-----------------|
| `PLANVIEW_CLIENT_ID` | Planview / AdaptiveWork admin or partner portal → OAuth / API application |
| `PLANVIEW_CLIENT_SECRET` | Same app registration |
| `PLANVIEW_AUTH_URL` | From Planview OAuth docs for your product region (default placeholder in `appsettings.json`) |
| `PLANVIEW_TOKEN_URL` | Token endpoint from the same docs |
| `PLANVIEW_API_BASE_URL` | REST API base for entitlements/usage/health |

Ask your Planview partner/AE for **API / OAuth app** access for AdaptiveWork or Enterprise One. Register redirect:  
`{public-base}/api/connections/planview/callback`

Without these: demo consent + `data/samples/planview-tenants.json` (HelixOps / Northwind).

### Microsoft Entra + Graph (calendar + admin consent)

| Secret | Where to get it |
|--------|-----------------|
| `GRAPH_TENANT_ID` | [Entra admin center](https://entra.microsoft.com) → Overview → Tenant ID (partner home tenant) |
| `GRAPH_CLIENT_ID` | App registrations → New registration (multi-tenant “Accounts in any org”) → Application (client) ID |
| `GRAPH_CLIENT_SECRET` | App → Certificates & secrets → New client secret |
| `GRAPH_MAILBOX_USER` | UPN of the shared sales mailbox that owns the calendar |

**App permissions (application):** `Calendars.ReadWrite`, `OnlineMeetings.ReadWrite.All` (as needed) → **Grant admin consent** in your tenant.  
Redirect for customer admin consent: `{public-base}/api/connections/entra/callback`

Docs: [Microsoft Graph calendar](https://learn.microsoft.com/graph/api/resources/calendar) · [Admin consent](https://learn.microsoft.com/entra/identity/enterprise-apps/grant-admin-consent)

### Other

| Secret | Where to get it |
|--------|-----------------|
| `TEAMS_WEBHOOK_URL` | Teams channel → Connectors / Workflows → Incoming Webhook URL |
| `ADMIN_API_KEY` | **You invent any string** — send as `X-Admin-Key` for the session list and for `/mcp` when the caller is not signed in |
| `SALESBASIC_PUBLIC_BASE_URL` | Your public HTTPS origin (e.g. `https://salesbasic.yourdomain.com`) used in OAuth redirect URIs |
| `SALESBASIC_SQL_CONNECTION` | Optional. Overrides `SalesBasic:SqlConnectionString`. Development already points at local SQL Server: `Server=localhost,1433;Database=SalesBasic;User Id=sa;Password=SalesBasic_Local1!;TrustServerCertificate=True;Encrypt=False`. On startup the app creates the `SalesBasic` database when it is missing, creates the tables, and stores the Development seller in `AppUsers`. Sign-in then reads that user from the database. Production keeps the connection string empty until you set your own server. |

---

## 5. Sample data already in the repo (no secrets)

| File | Purpose |
|------|---------|
| `data/knowledge/salesforce/*.json` | Public SF knowledge snippets |
| `data/knowledge/planview/*.json` | Public Planview knowledge snippets |
| `data/catalogues/partner-catalogue.json` | Packages / list prices |
| `data/sdr/icp.json` | ICP rubric |
| `data/sdr/target-accounts.json` | VIP accounts (HelixOps, …) |
| `data/samples/salesforce-customers.json` | CRM enrich demo (`alex@helixops.example`) |
| `data/samples/planview-tenants.json` | Health / bought / usage demo |

---

## 6. Key API map

| Method | Path | Purpose |
|--------|------|---------|
| POST | `/api/chat/start` | Start or resume the SDR session. Pass `sessionId` to continue, and `buyerEmail` to recall that buyer |
| GET | `/api/speech/status` | Neural speak and listen readiness |
| POST | `/api/speech/speak` | Neural audio for the current answer |
| POST | `/api/speech/listen` | Transcript of the buyer's recorded question |
| POST | `/api/chat/message` | Continue conversation |
| POST | `/api/documents/upload` | Index handbook PDF |
| POST | `/api/connections/salesforce/start` | Begin SF admin consent |
| POST | `/api/connections/planview/start` | Begin Planview consent |
| POST | `/api/connections/entra/start` | Begin Entra admin consent |
| GET/POST | `/api/connections/demo` | Demo consent (no OAuth app) |
| GET | `/api/connections` | List connected customers (no raw tokens in UI view) |
| GET | `/api/connections/{customer}/planview/snapshot` | Health + bought + usage |
| GET | `/api/health` | App + integration flags |
| — | `/mcp` | MCP tools for Copilot Studio. Requires sign-in or `X-Admin-Key` |

---

## 7. Run locally

```bash
cd SalesBasic
dotnet restore SalesBasic.sln
dotnet build SalesBasic.sln
dotnet run --project src/SalesBasic.Api --urls http://0.0.0.0:5088
```

Open `http://localhost:5088` · Swagger `/swagger` · MCP `/mcp`.

Local SQL Server must be listening on port 1433 for Development. The default connection string is in `appsettings.Development.json`. If the `SalesBasic` database is missing, startup creates it.

For live OAuth on localhost, set `SALESBASIC_PUBLIC_BASE_URL=http://localhost:5283` (or your port) and register that host’s callback URLs in each provider.
