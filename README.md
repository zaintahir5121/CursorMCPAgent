# AGONEAdvisor

Production-ready **Planview + Salesforce** product/license advisory agent.

- One-page chat UI + sales handoff  
- Hybrid **RAG**: local index, or **Azure AI Search** (keyword + vector) with local fallback  
- **Azure OpenAI / Foundry** grounded generation when configured; deterministic cards when it is not  
- **Customer** and **internal** channels; agentic tools stay off the customer channel  
- **Updatable KB** via Admin UI / API  
- **MCP server** at `/mcp` for other AI clients  
- **IIS** publish package included  

## Quick start (local)

```bash
export PATH="$HOME/.dotnet:$PATH"
dotnet run --project src/Advisor.Web/Advisor.Web.csproj --urls http://127.0.0.1:5088
```

Open http://127.0.0.1:5088

## Publish for IIS

```bash
./scripts/publish-iis.sh
# or PowerShell: .\scripts\publish-iis.ps1
```

Output: `publish/AGONEAdvisor/` — copy to Windows Server IIS site.  
See `docs/deploy/IIS-DEPLOY.md`.

## Knowledge base

Curated catalogs:

- `data/knowledge/planview/products.json`
- `data/knowledge/salesforce/products.json`

Update without redeploy:

1. UI: `/admin/` with header key `X-AGONE-Admin-Key`
2. API: `POST /api/admin/kb/import`, `/products`, `/documents/{domain}`, `/reload`
3. Drop docs into `data/knowledge/documents/{planview|salesforce}/` then reload

## MCP tools

Endpoint: `POST/GET` Streamable HTTP MCP at `/mcp`

| Tool | Description |
|------|-------------|
| `agone_advise` | Structured product/license recommendation (`channel`: customer or internal) |
| `agone_rag_search` | Hybrid RAG (Azure AI Search when configured, else local) |
| `agone_list_products` | List catalog products |
| `agone_kb_stats` | KB statistics |
| `agone_sync_ai_search` | Push the KB into Azure AI Search |

Architecture: `docs/architecture/FOUNDRY-HYBRID-RAG.md`

## Config

`appsettings.json` section `AGONEAdvisor`:

- `AdminApiKey` — protect KB admin APIs  
- `Sales.*` — mailto/tel handoff contacts  
- `AzureOpenAI.*` — optional vector embeddings (`Enabled: true`)  
- `KnowledgeRoot` — path to KB folder  

## Solution layout

```
src/AGONEAdvisor.sln
src/Advisor.Web        # AGONEAdvisor IIS host + UI + MCP
src/Advisor.Core       # Advisor orchestration models/services
src/Advisor.Knowledge  # RAG, file KB store, chunking
data/knowledge         # Production catalogs + uploads/documents
```
