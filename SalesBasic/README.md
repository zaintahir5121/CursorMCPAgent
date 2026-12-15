# SalesBasic

Production-shaped **inbound sales advisor** for Salesforce + Planview partners.

Prospects chat on the website → ask product questions → get catalogue recommendations → hand off to sales with a Salesforce lead/opportunity briefing.

## Architecture (as designed)

| Layer | What SalesBasic implements |
|---|---|
| **1 Channels, edge & identity** | Reply.io-style web widget, REST API, MCP at `/mcp` (Copilot Studio / Nexa ready). Front Door / APIM / Entra hooks documented in `infra/`. |
| **2 Orchestration & AI** | .NET 10 App Service app: coordinator routes to Discovery, Knowledge Q&A, Recommendation, Licensing. Governance: content safety, price guard, cost monitor. Session store on disk (swap to Azure SQL). |
| **3 MCP server** | Tools: `discovery_start`, `discovery_capture`, `discovery_get_session`, `knowledge_search`, `advisory_recommend`, `advisory_handoff`, `ask_advisor` + REST under `/api`. |
| **4 Knowledge & hand-off** | Per-vendor public knowledge JSON (stand-in for Azure AI Search) + partner catalogue. Handoff writes CRM JSON, Teams notification archive, Power BI JSONL. |
| **Foundations** | Key Vault-ready config section, Dockerfile, GitHub Actions CI, Bicep skeleton for App Service slots. |

## Quick start

```bash
export PATH="$HOME/.dotnet:$PATH"
cd SalesBasic
dotnet restore SalesBasic.sln
dotnet test SalesBasic.sln
dotnet run --project src/SalesBasic.Api --urls http://0.0.0.0:5088
```

Open `http://localhost:5088` and use the chat launcher.

### Useful endpoints

- `POST /api/chat/start`
- `POST /api/chat/message`
- `POST /api/chat/{sessionId}/handoff`
- `GET /api/catalogue`
- `GET /api/knowledge/search?q=Agentforce`
- `GET /api/health`
- MCP: `http://localhost:5088/mcp`
- Swagger: `http://localhost:5088/swagger`

## Sample conversation

1. Open chat → choose **Both Salesforce & Planview**
2. Company: `HelixOps`
3. Pain: `Integrating Salesforce with Planview`
4. Email: `elena.vogt@helixops.example`
5. **Recommend a package** → **Talk to sales**
6. Inspect `src/SalesBasic.Api/App_Data/crm/` for the created lead/opportunity JSON

## Brand UI

Reply.io-inspired floating widget using the platform gradient:

- Primary `#1F50AF` → mid `#3E6AC9` → accent `#6985E0` → periwinkle `#AFB9F4` → white

## Production swap map

| Local now | Azure production |
|---|---|
| File knowledge JSON | Azure AI Search indexes per vendor |
| File catalogue | Azure SQL / Cosmos catalogue + Key Vault |
| File session store | Azure SQL session tables |
| File Salesforce connector | Salesforce Connected App REST |
| Archived Teams payload | Incoming webhook / Graph |
| Rule-based replies | Azure AI Foundry deployment (`SalesBasic:UseFoundryModels`) |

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
  tests/SalesBasic.Tests/
```
