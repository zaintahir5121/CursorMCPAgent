# SalesBasic — Production-ready bridge guide

This is the **production** path for SalesBasic as a multi-customer Salesforce + Planview chat bridge: any customer admin signs in on the vendor login page, grants consent, and chat can read that org’s live data. SalesBasic never collects or stores Salesforce/Planview passwords.

---

## 1. What “bridge” means

```text
Customer admin                    Salesforce / Planview              SalesBasic
───────────────                   ─────────────────────              ──────────
Opens Connect  ──authorize──►     Login (email/password or SSO)  ──►
                                  Click Allow (admin consent)    ──►  Stores refresh token
                                                                      per CustomerKey only
Chat: “show my accounts”  ─────────────────────────────────────────►  REST with that token
```

| Do | Don’t |
|----|--------|
| Sign in on **Salesforce’s / Planview’s** hosted login | Paste passwords into SalesBasic Settings or chat |
| Store OAuth Client ID/Secret for *your* Connected App | Store customer passwords |
| One Connected App + many customers (each Connect = new refresh token) | Invent CRM rows when not connected |
| Use PKCE (S256) for Salesforce | Disable PKCE if the Connected App requires it |

Until a tenant is connected with **AdminConsentOAuth**, chat stays in **advisory (RAG)** mode and clearly says *not connected*.

---

## 2. Prerequisites

1. **.NET 9 SDK** (or compatible runtime for the published build)
2. A reachable **Public Base URL** (local: `http://localhost:5283` or `http://localhost:5088`; production: `https://salesbasic.yourdomain.com`)
3. Salesforce **Connected App** (Consumer Key + Secret) with OAuth scopes `api`, `refresh_token`, `offline_access`
4. Optional: Planview OAuth Client ID/Secret + Auth/Token/API URLs
5. Optional Azure: OpenAI, AI Search, Graph, Key Vault (see swap map in README)

---

## 3. One-time app setup (your team)

### 3.1 Salesforce Connected App

1. In any Salesforce org you control (or a partner hub org): Setup → App Manager → **New Connected App**
2. Enable OAuth; Callback URL = `{Public Base URL}/api/connections/salesforce/callback`
3. Selected OAuth Scopes: **Full access (api)** or API, **Perform requests at any time (refresh_token, offline_access)**
4. Enable **Require Proof Key for Code Exchange (PKCE)** if offered — SalesBasic always sends `code_challenge` / `code_verifier`
5. Copy **Consumer Key** and **Consumer Secret**

### 3.2 Paste into SalesBasic Settings (or secrets)

Open chat → **Settings**, or set environment / App Secrets:

| Setting / secret | Example |
|------------------|---------|
| Public Base URL | `https://salesbasic.yourdomain.com` |
| Salesforce Login URL | `https://login.salesforce.com` (prod/trial) or `https://test.salesforce.com` (sandbox) |
| Salesforce Client ID | Connected App Consumer Key |
| Salesforce Client Secret | Connected App Consumer Secret |
| AllowDemoIntegrations | **false** in production |

Callback shown in Settings must match the Connected App exactly (scheme, host, port, path).

### 3.3 Planview (optional)

Register redirect `{Public Base URL}/api/connections/planview/callback`, paste Client ID/Secret and Auth/Token/API base into Settings.

---

## 4. Per-customer connect (any Salesforce / Planview customer)

1. In SalesBasic chat, click **Connect Salesforce** (or ask “Connect Salesforce”)
2. Enter:
   - **Customer key** — usually Salesforce **My Domain** prefix (e.g. `acme-dev-ed`)
   - **Display name** — human label
   - **Admin email** — login *hint* only (password is entered on Salesforce)
3. Click **Open vendor login → Allow**
4. Popup opens Salesforce → customer admin enters **email + password (or SSO)** → **Allow**
5. Success page posts `salesbasic-connected` to the chat window; SalesBasic:
   - Saves the refresh token under that `CustomerKey`
   - Binds `BoundCustomerKey` into the chat session / browser
6. Ask live questions (examples below)

Repeat Connect for each customer org. Tokens are isolated by `CustomerKey`.

**Same flow for Planview**, using Planview’s authorize page.

---

## 5. Chat after connect (live Q&A)

With a bound connected tenant, the **tenant** agent uses live REST:

| Say in chat | What happens |
|-------------|--------------|
| `Show my Accounts` / `list contacts` / `Show Opportunities` / `list leads` | `FetchAsync` against that org |
| `Run SF health check` | Userinfo + object counts |
| `What did we buy` / Planview usage | Planview snapshot if connected |
| `What is Agentforce?` | Still RAG knowledge |

Sidebar **Salesforce live check** and REST:

- `GET /api/connections/{customerKey}/salesforce/health`
- `GET /api/connections/{customerKey}/salesforce/accounts` (also contacts, opportunities, leads, users, snapshot)

Healthy live responses use `source: "salesforce-api"`.

---

## 6. Security model (production)

- **Passwords**: only on Salesforce/Planview; never POSTed to SalesBasic APIs
- **Stored secrets**: your Connected App client secret + per-customer **refresh tokens** (encrypt at rest / Key Vault in Azure)
- **Scopes**: least privilege (`api` + refresh); review Connected App policies
- **Multi-tenant**: each `CustomerKey` has its own connection file; chat binds one key per session via `boundCustomerKey`
- **Demo**: `AllowDemoIntegrations=false` blocks demo tokens and sample Planview SKUs for unconnected orgs
- **PKCE**: required for public/native-style Connected Apps; SalesBasic always uses S256

---

## 7. Run locally (verify 100%)

```bash
export PATH="$HOME/.dotnet:$PATH"
cd SalesBasic
dotnet restore SalesBasic.sln
dotnet test SalesBasic.sln
dotnet run --project src/SalesBasic.Api --urls http://0.0.0.0:5283
```

1. Open `http://localhost:5283`
2. Settings → set Public Base URL to `http://localhost:5283` + Salesforce Client ID/Secret → Save
3. Connected App callback = `http://localhost:5283/api/connections/salesforce/callback`
4. Connect → sign in on Salesforce → Allow
5. Chat: `Run SF health check` then `Show my Accounts`
6. Optional: sidebar SF probe → Health / Fetch Accounts

In-product walkthrough: [`/connect-guide.html`](../src/SalesBasic.Api/wwwroot/connect-guide.html)  
Architecture & credential map: [`HOW_IT_WORKS.md`](HOW_IT_WORKS.md)

---

## 8. Deploy checklist

- [ ] `AllowDemoIntegrations=false`
- [ ] Public Base URL = production HTTPS origin
- [ ] Connected App callback matches production callback
- [ ] Client secrets in Key Vault / App Secrets (not committed)
- [ ] HTTPS only; cookies / CORS locked to your origin if you front the API
- [ ] Persist `App_Data/connections` (or swap to Azure SQL / Blob) across deploys
- [ ] Health: `GET /api/health`
- [ ] Smoke: Connect one trial org → health → fetch accounts via chat

---

## 9. Troubleshooting

| Symptom | Fix |
|---------|-----|
| `missing required code challenge` | Use current SalesBasic build (PKCE); restart; start Connect again |
| Connect says not configured | Save Client ID/Secret + Public Base URL in Settings |
| Callback mismatch | Public Base URL port/host must match Connected App callback |
| Chat still advisory | Complete Allow; confirm connection in sidebar list; ask “show my accounts” |
| Empty Accounts | Live API OK but org has no rows — create sample Account in Salesforce |
| Planview empty | Not connected or API returned no entitlements — Connect Planview with real OAuth |

---

## 10. API surface (bridge)

| Endpoint | Purpose |
|----------|---------|
| `POST /api/connections/salesforce/start` | Begin OAuth (returns authorize URL) |
| `GET /api/connections/salesforce/callback` | OAuth code exchange + store token |
| `POST /api/connections/planview/start` · `.../callback` | Same for Planview |
| `GET /api/connections` | List connected tenants (no secrets) |
| `GET /api/connections/{key}/salesforce/health` · `.../{resource}` · `.../snapshot` | Prove live REST |
| `POST /api/chat/message` with `boundCustomerKey` | Chat bound to that customer |

Chat payload (browser sends automatically after connect):

```json
{
  "sessionId": "...",
  "message": "Show my Accounts",
  "boundCustomerKey": "acme-dev-ed",
  "boundProvider": "Salesforce"
}
```
