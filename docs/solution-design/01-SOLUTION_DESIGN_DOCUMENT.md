# Solution Design Document  
## Product Discovery & License Advisor Agent (Planview + Salesforce)

| Field | Value |
|-------|--------|
| Document ID | SDD-ADV-001 |
| Version | 1.0 (MVP Ideation) |
| Status | Ready for Architecture / Leadership Review |
| Platform | Microsoft Azure AI Foundry + .NET 8 |
| Classification | Internal – Solution Ideation |

---

## 1. Executive Summary

We will build a **single, simple advisory chatbot** that helps Planview and Salesforce customers (new or existing) describe requirements in plain language and receive:

1. **Recommended products**  
2. **Suggested subscription / license tier (and role mix where relevant)**  
3. **Short, useful tips** (fit, pitfalls, next questions)  
4. **One-click handoff** to a human sales agent (mailto / call)

The UI stays intentionally thin (one page). Intelligence lives in a **strong .NET backend** on **Azure AI Foundry**, with **domain routing** so Planview and Salesforce never contaminate each other’s answers.

**MVP = Advisory only** (read knowledge, recommend, hand off).  
**Later = Agentic** (call Planview / Salesforce APIs to look up, quote, create opportunity, automate work).

---

## 2. Business Problem

| Stakeholder | Need |
|-------------|------|
| CTIO | Agentic Microsoft platform pattern that can expand across product lines |
| Planview Director | Customers guided to the right Planview product + license model from curated knowledge |
| Salesforce Director | Same pattern using marketplace / public + approved knowledge scraped and curated from the web |
| Sales | Warm, structured leads instead of unstructured chat dumps |
| Customer | Fast, clear advice — not a long report |

Pain today: product portfolios are broad; licensing units differ (users/roles vs flows/volume); customers and even internal staff struggle to map “I need X” → product + tier.

---

## 3. Solution Concept (What we demosay)

> “Tell us what you need. Our Advisor Agent picks Planview or Salesforce context, recommends what to subscribe to and at which tier, gives a few tips, and connects you to sales.”

Demo narrative (honest):

- **Now:** grounded RAG advisor + structured output + sales CTA  
- **Next:** same UX, but agents call product APIs (lookup seats, create SF Opportunity, etc.)

Do **not** oversell API automation in MVP. Position MVP as the **brain + channel**; APIs as **Phase 2 hands**.

---

## 4. Scope

### 4.1 In scope (MVP)

- One-page chat UI (Blazor Server or ASP.NET + minimal static front end)
- Domain Intent Router: Planview | Salesforce | Clarify | Sales Handoff
- Two specialist advisor agents (Foundry Agents + Semantic Kernel orchestration)
- Separate Azure AI Search indexes (Planview KB, Salesforce KB)
- Structured recommendation cards (JSON schema → UI)
- Mailto / tel sales contact button
- Entra ID for internal demo; anonymous + rate limit for public pilot (configurable)
- Logging, evaluation prompts, citation of knowledge sources in answers

### 4.2 Out of scope (MVP)

- Writing to Planview or Salesforce systems of record  
- Full CPQ / exact list price guarantees (Planview is quote-based)  
- Multi-language (can add later)  
- Mobile native apps  

### 4.3 Future (Agentic)

- Planview commercial / entitlement APIs (where available) for seat estimates  
- Salesforce: AppExchange catalog sync, Opportunity / Lead create, Case assist  
- Human-in-the-loop approval before CRM writes  
- Multi-turn quoting workflows  

---

## 5. Users & Primary Journeys

### 5.1 Personas

| Persona | Example ask |
|---------|-------------|
| New prospect (PMO) | “We need strategy-to-delivery portfolio planning for 200 planners and 500 viewers” |
| Existing Planview customer | “We have AdaptiveWork; should we add Viz / Hub?” |
| Salesforce buyer | “We need field service + CPQ; which editions and AppExchange apps?” |
| Partner / sales SE | Uses agent as pre-call discovery assistant |

### 5.2 Happy path

1. User opens one-page chat  
2. States requirement (or picks Planview / Salesforce chip)  
3. Router selects domain (or asks one clarifying question)  
4. Specialist agent retrieves from **that domain’s index only**  
5. Response rendered as **Recommendation Card** + tips  
6. User clicks **Talk to Sales** → mailto / Teams deep link with pre-filled summary  

---

## 6. Key Design Decision: How Context Switches (Planview ↔ Salesforce)

This is the question leadership usually asks first. Answer with a clear picture:

### 6.1 Pattern: **Router + Handoff (not one mega-prompt)**

We do **not** put Planview and Salesforce into one giant system prompt. That causes:

- Wrong product names  
- Mixed licensing advice  
- Weak retrieval quality  

Instead:

```
User utterance
      │
      ▼
┌─────────────────────┐
│  Orchestrator (.NET │
│  Semantic Kernel)   │
└──────────┬──────────┘
           │
           ▼
┌─────────────────────┐
│ Domain Router Agent │  ← classifies: planview | salesforce | unclear | sales
└──────────┬──────────┘
     ┌─────┴──────┐
     ▼            ▼
 Planview      Salesforce
 Advisor       Advisor
 + PV Index    + SF Index
     │            │
     └─────┬──────┘
           ▼
   Recommendation Schema
           ▼
   Sales Handoff Tool
```

### 6.2 Routing signals (priority order)

1. **Explicit UI chip** — user selects Planview or Salesforce (highest confidence)  
2. **Session domain lock** — once set, stay until user says “switch to …”  
3. **Intent classifier** — LLM + keyword/entity boost (product names, “AppExchange”, “Portfolios”, etc.)  
4. **Clarify** — if confidence &lt; threshold, ask: “Is this about Planview or Salesforce?”  
5. **Handoff orchestration** — Semantic Kernel `HandoffOrchestration` passes control to the specialist agent  

### 6.3 Why this gives better results

| Mechanism | Benefit |
|-----------|---------|
| Separate search indexes | No cross-contamination in RAG |
| Separate Foundry agents | Domain-specific instructions & tools |
| Session domain lock | Stable multi-turn advice |
| Structured output schema | Consistent cards for UI & sales |
| Citations | Trust + auditability |
| Evaluation set per domain | Measure answer quality independently |

### 6.4 Visualization for slides

Use diagram: `diagrams/02-domain-routing-context-switch.drawio`  
Talking point: **“One front door, two expert rooms, one sales exit.”**

---

## 7. High-Level Architecture (Microsoft MVP)

### 7.1 Logical layers

| Layer | Technology | Responsibility |
|-------|------------|----------------|
| Experience | Blazor / ASP.NET one-page chat | Capture need, show cards, sales CTA |
| API | ASP.NET Core Web API | Auth, session, rate limit, orchestration entry |
| Orchestration | Semantic Kernel (.NET) | Router, handoff, plugins, schema validation |
| Agents | Azure AI Foundry Agent Service | Planview Advisor, Salesforce Advisor, Router |
| Models | Azure OpenAI (via Foundry) | GPT-4.1 / 4o class for reason; smaller for classify |
| Knowledge | Azure AI Search + Blob | Vector + hybrid search per domain |
| Ingestion | Azure Functions / Container Apps jobs | Curate Planview docs; scrape & normalize SF catalog |
| Identity | Microsoft Entra ID | App + optional user auth |
| Observability | App Insights + Foundry tracing | Latency, token, quality |
| Secrets | Azure Key Vault | Keys, scrape credentials, sales mailbox |
| Hosting | Azure App Service / Container Apps | API + UI |

### 7.2 Component diagram

See `diagrams/01-high-level-architecture.drawio`.

### 7.3 Backend process (the “strong” part)

Even with a simple UI, every turn runs a disciplined pipeline:

1. **Normalize** utterance + attach session state (domain, last products)  
2. **Route** with confidence score  
3. **Retrieve** top-k chunks from **only** the selected index (hybrid BM25 + vector)  
4. **Generate** recommendation constrained to JSON schema  
5. **Validate** schema in .NET (reject / repair if invalid)  
6. **Enrich** tips from rules (e.g., Hub often pairs with Viz)  
7. **Persist** turn for analytics + sales packet  
8. **Return** card + optional `mailto:` payload  

This validation step is what makes demos look reliable vs raw chatbots.

---

## 8. Knowledge Architecture

### 8.1 Planview knowledge (Director-provided)

Sources (curated, not public scrape as primary):

- Product portfolio briefs (Portfolios, AdaptiveWork, PPM Pro, ProjectAdvantage, AgilePlace, ProjectPlace, Advisor, Viz, Hub, Release, Verify, …)  
- Licensing models (role-based users vs flows/volume)  
- Fit criteria / buyer personas  
- Competitive positioning notes (internal only; mark sensitivity)  
- FAQ / objection handling from SE decks  

**Ingestion:** controlled upload → Blob → chunk → embed → `idx-planview-products`  
**Refresh:** when Director publishes new pack (manual or SharePoint sync).

### 8.2 Salesforce knowledge (Director: “get from web”)

Sources:

- Official product / edition pages  
- AppExchange listings (scrape + normalize name, category, rating, publisher)  
- Approved partner one-pagers  
- Internal discount / packaging notes (private index, never mixed into public answers)

**Ingestion job:** scheduled scraper (respect robots / ToS; prefer official APIs where available) → normalize to Product Catalog JSON → `idx-salesforce-catalog`  
**Meeting decision captured:** scrape marketplace products and recommend against available knowledge.

### 8.3 Shared catalog schema (both domains)

```json
{
  "domain": "planview|salesforce",
  "productId": "string",
  "name": "string",
  "category": "string",
  "summary": "string",
  "bestFor": ["..."],
  "notIdealFor": ["..."],
  "licensingUnit": "named_user_role|user|flow|data_volume|edition",
  "tiersOrRoles": [{ "name": "...", "whenToUse": "..." }],
  "addons": ["..."],
  "tips": ["..."],
  "sourceUrls": ["..."],
  "lastVerified": "ISO-8601"
}
```

Same schema → same UI card for both domains.

---

## 9. Recommendation Output (Predefined Format)

Every answer is a **card**, not a wall of text:

| Field | Example |
|-------|---------|
| Domain | Planview |
| Primary recommendation | Planview Portfolios |
| Why | Strategy-to-delivery SPM, OKRs, capacity, scenario planning |
| License guidance | Full users for planners; Viewer for executives; Time-capture if needed |
| Optional add-ons | Hub (tool sync), Viz (flow metrics) |
| Tips (2–4) | “Most customers pick one PPM core, not AdaptiveWork + PPM Pro together” |
| Confidence | High / Medium / Low |
| Sources | Chunk titles / URLs |
| Next step | Talk to Sales |

Full JSON schema: `04-RECOMMENDATION_RESPONSE_SCHEMA.md`.

Sales button builds:

```
mailto:sales@company.com
  ?subject=Advisor%20Lead%20-%20Planview
  &body=<structured summary of requirements + recommendation>
```

Optional: Microsoft Teams deep link or Dynamics / Salesforce Lead create in Phase 2.

---

## 10. Domain Content Snapshot (for demo realism)

### 10.1 Planview (illustrative product map)

| Need signal | Likely product |
|-------------|----------------|
| Enterprise strategy → delivery, OKRs, investment | Portfolios |
| Professional services / collaborative PPM | AdaptiveWork |
| IT PMO / resource-centric PPM | PPM Pro |
| Project-centric execution control | ProjectAdvantage |
| Team collaboration / light planning | ProjectPlace |
| Enterprise kanban / scaled agile | AgilePlace |
| Toolchain integration (Jira, ADO, ServiceNow) | Hub |
| Value stream / flow metrics | Viz |
| Release orchestration | Release |
| Test environments | Verify |
| Product / R&D portfolio decisions | Advisor |

**License tip for demos:** stress that **product mix drives cost** more than a single “tier name”; Portfolios/AdaptiveWork are typically **role-based named users**; Hub/Viz often **flow/volume**. Exact prices are sales-quoted — agent gives **structure**, not fake SKUs.

### 10.2 Salesforce (illustrative)

| Need signal | Direction |
|-------------|-----------|
| Sales cloud / CRM core | Sales Cloud edition fit |
| Service / Field Service | Service Cloud / Field Service |
| Commerce / CPQ | Revenue Cloud / CPQ path |
| Industry clouds | Industry packs |
| Complementary apps | AppExchange catalog retrieval |

Agent recommends edition direction + relevant AppExchange apps from scraped catalog, then sales for commercial terms.

---

## 11. Agentic Evolution (Roadmap)

| Phase | Name | Capability |
|-------|------|------------|
| **0** | Ideation (this pack) | Architecture, BOM, diagrams, mock UI |
| **1 MVP** | Advisory Agent | Router + RAG + cards + mailto sales |
| **2** | Assisted Agentic | Read APIs (entitlements, catalog live), draft Opportunity |
| **3** | Agentic Automation | Approved write actions in SF / Planview with audit |
| **4** | Multi-domain platform | Add next product line with same router pattern |

Diagram: `03-mvp-vs-agentic-roadmap.drawio`.

**Important for CTIO:** the **platform pattern** (Router → Specialist → Schema → Handoff) is reusable; Planview and Salesforce are the first two **domain packs**.

---

## 12. Security, Compliance, Trust

- Entra ID + Managed Identity for Azure resources  
- Key Vault for secrets; no keys in code  
- Private endpoints for Search / OpenAI in Prod  
- Separate indexes; RBAC so SF scrape pipeline cannot write Planview index  
- PII minimization in logs; redact emails/phones in telemetry  
- Content safety filters on input/output (Azure AI Content Safety)  
- Human sales always available — agent never “closes” a deal alone in MVP  
- Mark internal competitive notes as `sensitivity: internal` and exclude from external-facing mode  

---

## 13. Quality Assurance — “Better Results” Plan

| Practice | How |
|----------|-----|
| Golden questions | 30 Planview + 30 Salesforce eval prompts from Directors |
| Retrieval metrics | Hit@k, citation presence |
| Answer metrics | Schema validity %, domain accuracy %, hallucination spot checks |
| Regression | CI eval job on index/model change |
| Feedback | Thumbs up/down on card → store for fine-tuning prompts |
| Domain lock tests | Force switch scenarios (“now ask about Salesforce”) |

Success criteria for MVP pilot:

- ≥ 90% correct domain routing on labeled set  
- ≥ 95% schema-valid responses  
- Sales team accepts ≥ 70% of handed-off packets as “usable”  

---

## 14. Non-Functional Requirements

| NFR | MVP target |
|-----|------------|
| Latency | p95 &lt; 8s per turn (including retrieval) |
| Availability | 99.5% (pilot); 99.9% Prod later |
| Concurrency | 50 concurrent chats (pilot) |
| Cost control | Token budgets + cache frequent FAQs |
| Localization | English first |

---

## 15. Environments

See BOM + `06-env-topology-dev-qa-prod.drawio`.

| Env | Purpose |
|-----|---------|
| Dev | Build, scrape experiments, prompt iteration |
| QA | Golden evals, UAT with Directors |
| Prod | Controlled pilot users → wider rollout |

Promotion: GitHub Actions → slot swap / Container Apps revision.

---

## 16. Team & RACI (lightweight)

| Workstream | SA | .NET Eng | Data/ML | Planview Dir | SF Dir | Sales |
|------------|----|----------|---------|--------------|--------|-------|
| Architecture | A/R | C | C | I | I | I |
| PV knowledge pack | C | I | R | A | — | C |
| SF scrape + catalog | C | R | R | — | A | C |
| Orchestration code | C | A/R | C | I | I | I |
| UAT / golden Qs | C | C | R | A | A | C |
| Go-live pilot | A | R | C | C | C | A |

R=Responsible A=Accountable C=Consulted I=Informed

---

## 17. Risks & Mitigations

| Risk | Mitigation |
|------|------------|
| Wrong domain answer | Router + lock + clarify + separate indexes |
| Scraping ToS / breakage | Prefer APIs; cache; legal review; human curation |
| Hallucinated pricing | Never invent list prices; “sales will quote” tip |
| Directors’ content drift | Versioned knowledge packs + `lastVerified` |
| Over-agentic promises | Clear Phase 1 vs 2 narrative in every deck |
| Cost spikes | Smaller classifier model; cache; max tokens |

---

## 18. Management Visualization — How to Draw It

Three slides are enough for the architecture story:

1. **One front door** — simple chat UI  
2. **Router splits** — Planview room vs Salesforce room (two indexes)  
3. **Card + Sales CTA** — structured outcome, human close  

Then one slide for **MVP → Agentic** and one for **BOM / cost envelope**.

Detailed draw.io files are the source of truth for workshops; export PNG into PowerPoint.

---

## 19. Deliverables Checklist (this initiative pack)

- [x] Solution Design Document (this file)  
- [x] BOM Dev / QA / Prod  
- [x] Draw.io architecture set (6 diagrams)  
- [x] Recommendation schema  
- [x] Management presentation guide  
- [x] One-page UI mock  

**Pending from business (not blockers for ideation):**

- Official sales contact number / mailbox for CTA  
- Planview Director knowledge pack import  
- Salesforce scrape allow-list / legal sign-off  
- Exact Entra tenant and subscription IDs  

---

## 20. Recommendation to Proceed

Approve **Phase 1 MVP** on Microsoft Azure AI Foundry + .NET with:

1. Domain Router + two specialist advisors  
2. Dual Azure AI Search indexes  
3. Structured recommendation cards + sales mailto  
4. Golden-question evaluation owned by both Directors  

This gives CTIO a **repeatable agentic platform pattern** and gives Planview / Salesforce Directors a **demoable customer advisor** without waiting for full API automation.

---

## Appendix A — Suggested .NET Solution Shape

```
src/
  Advisor.Web/           # Blazor/chat UI
  Advisor.Api/           # ASP.NET Core endpoints
  Advisor.Orchestration/ # Semantic Kernel router + handoff
  Advisor.Agents/        # Foundry agent clients, prompts
  Advisor.Knowledge/     # Search, chunk contracts
  Advisor.Contracts/     # Recommendation DTOs / JSON schema
  Advisor.Ingestion/     # Functions: PV upload, SF scrape
tests/
  Advisor.Evals/         # Golden Q runner
```

NuGet (indicative): `Microsoft.SemanticKernel`, `Microsoft.SemanticKernel.Agents.*`, `Azure.AI.Projects`, `Azure.Search.Documents`, `Azure.Identity`.

## Appendix B — Sample Router Prompt (sketch)

> You are the Domain Router. Output only JSON: `{ "domain": "planview"|"salesforce"|"unclear"|"sales", "confidence": 0-1, "reason": "..." }`.  
> Prefer `unclear` over a wrong domain. Product names Portfolios, AdaptiveWork, Viz, Hub → planview. AppExchange, Sales Cloud, Service Cloud → salesforce.

## Appendix C — References (public patterns)

- Semantic Kernel Agent Orchestration (Handoff / Sequential / Group Chat) — Microsoft Learn  
- Azure AI Foundry Agent Service + .NET integration  
- Azure AI Search hybrid retrieval  
- Planview portfolio / licensing unit differences (role vs flow/volume)  
- Salesforce AppExchange as catalog source for complementary products  
