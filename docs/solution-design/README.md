# Product Advisor Agent — Solution Design Pack

**Initiative:** Automated Discovery & Advisory Agent for Planview and Salesforce  
**Stack (MVP):** Microsoft Azure AI Foundry · .NET 8 · Semantic Kernel · Azure AI Search  
**Audience:** CTIO, Product Directors (Planview / Salesforce), Architecture Board  
**Author role:** Solution Architect  

## What’s in this pack

| Document | Purpose |
|----------|---------|
| [SDD-Product-Advisor-Agent-Planview-Salesforce.docx](./SDD-Product-Advisor-Agent-Planview-Salesforce.docx) | **Word SDD** for leadership / architecture review (recommended handout) |
| [01-SOLUTION_DESIGN_DOCUMENT.md](./01-SOLUTION_DESIGN_DOCUMENT.md) | Full solution design (Markdown source): problem, architecture, context routing, RAG, security, roadmap |
| [02-BOM-DEV-QA-PROD.md](./02-BOM-DEV-QA-PROD.md) | Bill of Materials for Dev, QA, Prod (Microsoft MVP first) |
| [03-MANAGEMENT_PRESENTATION_GUIDE.md](./03-MANAGEMENT_PRESENTATION_GUIDE.md) | How to present this to leadership in 15–20 minutes |
| [04-RECOMMENDATION_RESPONSE_SCHEMA.md](./04-RECOMMENDATION_RESPONSE_SCHEMA.md) | Predefined recommendation card format + tips + sales handoff |
| [diagrams/](./diagrams/) | Draw.io diagrams (open in [diagrams.net](https://app.diagrams.net)) |
| [../../ui-mock/advisor-chat.html](../../ui-mock/advisor-chat.html) | Simple one-page chatbot mock for demos |

## Draw.io diagrams

| File | Shows |
|------|--------|
| `01-high-level-architecture.drawio` | End-to-end system on Microsoft cloud |
| `02-domain-routing-context-switch.drawio` | How Planview vs Salesforce context is selected |
| `03-mvp-vs-agentic-roadmap.drawio` | Advisory MVP → Agentic automation phases |
| `04-knowledge-ingestion.drawio` | Planview curated KB + Salesforce marketplace scrape → indexes |
| `05-sequence-advisory-flow.drawio` | Request sequence from chat → recommendation → sales CTA |
| `06-env-topology-dev-qa-prod.drawio` | Environment separation and promotion |

## One-line pitch for management

> Customers describe a need in plain language; a Microsoft Foundry–hosted advisor routes to Planview or Salesforce knowledge, returns a structured product/license recommendation with tips, and hands them to a human sales contact in one click.

## How to open diagrams

1. Go to https://app.diagrams.net  
2. **File → Open from → Device**  
3. Select any `.drawio` file from `diagrams/`  
4. Export PNG/SVG/PDF for PowerPoint if needed  
