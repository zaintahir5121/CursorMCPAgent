# AGONEAdvisor — Solution Design Pack

**Initiative:** Automated discovery & license advisor for Planview and Salesforce  
**Stack:** Microsoft Azure AI Foundry · .NET 8 · Azure AI Search · MCP · IIS  
**Audience:** CTIO, Planview / Salesforce directors, architecture board  

## Documents

| Document | Purpose |
|----------|---------|
| [SDD-Product-Advisor-Agent-Planview-Salesforce.docx](./SDD-Product-Advisor-Agent-Planview-Salesforce.docx) | Word SDD handout |
| [01-SOLUTION_DESIGN_DOCUMENT.md](./01-SOLUTION_DESIGN_DOCUMENT.md) | Full SDD (source) |
| [02-BOM-DEV-QA-PROD.md](./02-BOM-DEV-QA-PROD.md) | Dev / QA / Prod BOM |
| [03-MANAGEMENT_PRESENTATION_GUIDE.md](./03-MANAGEMENT_PRESENTATION_GUIDE.md) | Leadership narrative |
| [04-RECOMMENDATION_RESPONSE_SCHEMA.md](./04-RECOMMENDATION_RESPONSE_SCHEMA.md) | Compact recommendation card |
| [../architecture/AI-SEARCH-KB.md](../architecture/AI-SEARCH-KB.md) | **How to populate one AI Search index for both KBs** |
| [../architecture/FOUNDRY-HYBRID-RAG.md](../architecture/FOUNDRY-HYBRID-RAG.md) | Foundry + hybrid RAG + MCP |
| [diagrams/](./diagrams/) | Draw.io diagrams |

## Draw.io diagrams

| File | Shows |
|------|--------|
| `01-high-level-architecture.drawio` | MVP end-to-end |
| `02-domain-routing-context-switch.drawio` | Planview vs Salesforce lock |
| `03-mvp-vs-agentic-roadmap.drawio` | Advisory → agentic |
| `04-knowledge-ingestion.drawio` | KB ingest |
| `05-sequence-advisory-flow.drawio` | Chat → advise → CTA |
| `06-env-topology-dev-qa-prod.drawio` | Environments |
| `07-layered-architecture-mcp.drawio` | **Layered MCP / Foundry target (matches architecture board)** |
| `08-partner-oauth-healthcheck.drawio` | **Phase 2 OAuth 2.0 + PKCE tenant health check** |
| `09-single-index-dual-kb.drawio` | **One AI Search index, domain filter** |

Open in [diagrams.net](https://app.diagrams.net) → File → Open from → Device.

## Index decision (short)

**One Azure AI Search index** (`agone-advisor-kb`) holds Planview and Salesforce.  
Every query filters `domain eq 'planview'` or `domain eq 'salesforce'`.  
You do **not** need two indexes for clean answers.

Populate: update `data/knowledge` → `POST /api/admin/kb/reload` → `POST /api/admin/kb/sync-search`.

## Pitch

> Customers describe a need; AGONEAdvisor returns a short Planview or Salesforce card with sources and a sales / Aventra handoff — on Microsoft Foundry, one Search index, MCP-ready.
