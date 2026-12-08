# AGONEAdvisor — IIS Deploy Guide

## Prerequisites (Windows Server)

- IIS with ASP.NET Core Hosting Bundle for **.NET 8**
- App pool: **No Managed Code**, Integrated pipeline
- Folder ACL: IIS AppPool identity can read site folder and write `data/knowledge` (for KB updates)

## Publish

From a machine with .NET 8 SDK:

```powershell
cd src
dotnet publish AGONEAdvisor.sln -c Release -o ..\publish\AGONEAdvisor
```

Or use `scripts/publish-iis.ps1` / `scripts/publish-iis.sh`.

## IIS site

1. Copy `publish/AGONEAdvisor` to e.g. `C:\inetpub\AGONEAdvisor`
2. Create site / application pointing at that folder
3. App pool: No Managed Code
4. Bind hostname/port
5. Edit `appsettings.Production.json` (or env vars):
   - `AGONEAdvisor:AdminApiKey`
   - `AGONEAdvisor:Sales:*`
   - Optional Azure OpenAI for vector RAG:
     - `AGONEAdvisor:AzureOpenAI:Enabled=true`
     - Endpoint, ApiKey, deployments

## Endpoints

| URL | Purpose |
|-----|---------|
| `/` | Chat advisor UI |
| `/admin/` | Knowledge base admin |
| `/api/advise` | Advisory API |
| `/api/rag/search?q=` | RAG search |
| `/api/kb/stats` | KB stats |
| `/api/admin/kb/*` | KB update APIs (admin key) |
| `/mcp` | MCP server for other AI clients |

## MCP client config (Cursor / Copilot)

```json
{
  "mcpServers": {
    "AGONEAdvisor": {
      "url": "https://your-host/mcp"
    }
  }
}
```

Tools exposed: `agone_advise`, `agone_rag_search`, `agone_list_products`, `agone_kb_stats`.

## Update knowledge base

1. Open `/admin/` and enter admin key, or
2. `POST /api/admin/kb/import` with catalog JSON header `X-AGONE-Admin-Key`, or
3. Drop files under `data/knowledge/documents/{planview|salesforce}/` and `POST /api/admin/kb/reload`, or
4. Replace `data/knowledge/planview/products.json` / `salesforce/products.json` and reload.
