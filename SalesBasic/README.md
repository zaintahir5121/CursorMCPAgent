# SalesBasic AI SDR (Piper-style)

Production-shaped **inbound AI SDR chatbot** for Salesforce + Planview partners — a Reply.io-style widget that mirrors Piper’s core plays:

- ICP qualification & non-ICP deflection  
- Instant form follow-up → meeting booking  
- VIP / ABM target-account greeting + Slack-style AE alert  
- Interactive product pitch (stitched slides)  
- Abandoned meeting recovery  
- Nurture / PLG / webinar / closed-lost / upsell plays  
- Salesforce lead/opportunity + calendar handoff  

Prospects chat on the website → qualify → recommend → **book a meeting** or live handoff.

**Full guide (flows + where to get every credential):** [`docs/HOW_IT_WORKS.md`](docs/HOW_IT_WORKS.md)  
**Production MCP bridge (admin consent → SF/PV MCP → company LLM):** [`docs/PRODUCTION_READY.md`](docs/PRODUCTION_READY.md)  
**Speaking avatar (Azure Foundry speech and Azure Speech):** [`docs/SPEAKING_AVATAR.md`](docs/SPEAKING_AVATAR.md). The same steps are on `/avatar-guide.html`.

## Architecture (as designed)

| Layer | What SalesBasic implements |
|---|---|
| **1 Channels, edge & identity** | Reply.io-style web widget, REST API, MCP at `/mcp` (Copilot Studio / Nexa ready). Front Door / APIM / Entra hooks documented in `infra/`. |
| **2 Orchestration & AI** | .NET 9 App Service app: coordinator routes to Discovery, Knowledge Q&A, Recommendation, Licensing. Governance: content safety, price guard, cost monitor. Session store on disk (swap to Azure SQL). |
| **3 MCP server** | Tools: `discovery_start`, `discovery_capture`, `discovery_get_session`, `knowledge_search`, `advisory_recommend`, `advisory_handoff`, `ask_advisor` + REST under `/api`. |
| **4 Knowledge & hand-off** | Per-vendor public knowledge JSON (stand-in for Azure AI Search) + partner catalogue. Handoff writes CRM JSON, Teams notification archive, Power BI JSONL. |
| **Foundations** | Key Vault-ready config section, Dockerfile, GitHub Actions CI, Bicep skeleton for App Service slots. |

## Quick start

**Requirements:** .NET SDK **9.0** (Visual Studio 2022 17.12+). Production default: **no demo OAuth tokens** — configure Salesforce/Planview/Azure OpenAI in `src/SalesBasic.Api/appsettings.json` (SalesBasic section), then connect tenants with real admin consent. Until connected, the bot stays in **advisory (RAG)** mode.

```bash
export PATH="$HOME/.dotnet:$PATH"
cd SalesBasic
dotnet restore SalesBasic.sln
dotnet build SalesBasic.sln
dotnet run --project src/SalesBasic.Api --urls http://0.0.0.0:5088
```

Open `http://localhost:5283` — the home page **is** the chatbot. Put OAuth + LLM keys in `appsettings.json`, restart, then Connect Salesforce/Planview from the chat when a tenant is needed, or from Integrations. Guide: [`/connect-guide.html`](src/SalesBasic.Api/wwwroot/connect-guide.html) · [`docs/HOW_IT_WORKS.md`](docs/HOW_IT_WORKS.md) · [`docs/PRODUCTION_READY.md`](docs/PRODUCTION_READY.md).

### Useful endpoints

- `POST /api/chat/start`
- `POST /api/chat/message`
- `POST /api/chat/{sessionId}/handoff`
- `POST /api/connections/salesforce/start` · `POST /api/connections/planview/start`
- `GET /api/connections/{customer}/salesforce/health` · `/accounts` · `/contacts` · `/opportunities` · `/leads` · `/snapshot`
- `GET /api/catalogue`
- `GET /api/knowledge/search?q=Agentforce`
- `GET /api/health`
- Connect guide: `http://localhost:5088/connect-guide.html`
- MCP: `http://localhost:5088/mcp`
- Swagger: `http://localhost:5088/swagger`

## Sample conversations

**VIP ABM + book meeting**
1. Both Salesforce & Planview → `HelixOps` (named account) → pain → `elena.vogt@helixops.example`
2. **Book a meeting** → pick a slot → Salesforce lead + meeting + Slack briefing

**Form follow-up**
- Open `http://localhost:5088/?form=1&domain=northwind.example&campaign=linkedin`

**Deflection**
- Say `I'm a student doing homework on Salesforce` → self-serve path, no calendar

**Try plays**
- `Show interactive pitch` · `Maybe later` · `Recover meeting` · `We're on a free trial` · `Closed-lost revive`

## Brand UI

Reply.io-inspired floating widget using the platform gradient:

- Primary `#1F50AF` → mid `#3E6AC9` → accent `#6985E0` → periwinkle `#AFB9F4` → white

## Production swap map

| Local now | Azure production |
|---|---|
| File knowledge JSON + local vectors | Azure AI Search + OpenAI embeddings |
| appsettings.json / env secrets + admin-consent OAuth (demo off) | Live Salesforce / Planview / Entra OAuth apps |
| Sample Planview entitlements/usage | Customer Planview tenant APIs |
| Local meeting slots | Microsoft Graph calendar mailbox |
| File Salesforce connector | Per-customer Connected App tokens + lead sync |
| Archived Teams payload | Incoming webhook / Graph |
| Rule-based / retrieval replies | GPT-4.2 chat deployment |

## Solution layout

```
SalesBasic/
  data/                  # knowledge + catalogues + sample prospects
  infra/                 # bicep + GitHub Actions
  src/
    SalesBasic.Api/      # host, REST, MCP, wwwroot widget
    SalesBasic.Agents/   # coordinator + specialist agents
    SalesBasic.Core/     # models + contracts
    SalesBasic.Infrastructure/
```
