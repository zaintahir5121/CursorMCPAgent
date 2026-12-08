# Management Presentation Guide  
## Product Advisor Agent (Planview + Salesforce)

**Audience:** CTIO, Planview Director, Salesforce Director, Sales leadership  
**Length:** 15–20 minutes + 10 minutes Q&A  
**Goal:** Approve MVP build on Microsoft Azure AI Foundry + .NET  

---

## Slide Storyboard

### Slide 1 — Title
**Product Discovery Advisor Agent**  
Microsoft Foundry · .NET · Planview + Salesforce  
*Solution Ideation — Solution Architect*

### Slide 2 — The Ask (from CTIO)
We need an agent that helps customers find the **right product and license**, starting as **advisory**, evolving to **agentic automation**.

### Slide 3 — What the customer experiences
Show the one-page mock (`ui-mock/advisor-chat.html`):

1. Type a need  
2. Get a **recommendation card** (product + tier/roles + tips)  
3. Click **Talk to Sales**

**Say:** “UI is deliberately simple. Backend does the hard work.”

### Slide 4 — Why two domains, one agent door
- Planview knowledge comes from **Director pack** (curated)  
- Salesforce knowledge comes from **web / marketplace scrape** (approved)  
- Same experience, different expert brains  

**Visual:** `02-domain-routing-context-switch.drawio`

**One liner:** *One front door. Two expert rooms. One sales exit.*

### Slide 5 — How context switching works (the technical clarity slide)
1. User chip or intent router picks domain  
2. Session **locks** to that domain  
3. Retrieval hits **only that index**  
4. If unsure → ask one clarifying question  
5. Never mix Planview licensing rules into Salesforce answers  

This is how we protect quality.

### Slide 6 — High-level architecture
Export PNG from `01-high-level-architecture.drawio`  

Call out Microsoft stack only: Foundry Agents, Semantic Kernel (.NET), Azure AI Search, App Service, Entra, Key Vault.

### Slide 7 — MVP vs Agentic (honesty slide)
| Now (MVP) | Next |
|-----------|------|
| Advise from knowledge | Call Planview / SF APIs |
| Structured cards | Create Opportunity / Lead |
| Mailto sales | In-product handoff + CRM write with approval |

**Say:** “We demo an agent that already behaves as the channel; Phase 2 gives it hands.”

### Slide 8 — Sample Planview outcome
Requirement: “200 planners, exec dashboards, Jira sync, flow metrics”  

Card:
- **Portfolios** (full + viewer roles)  
- **Hub** for Jira sync  
- **Viz** for flow metrics  
- Tips: don’t buy AdaptiveWork + PPM Pro together without a clear reason; prices are quote-based  

### Slide 9 — Sample Salesforce outcome
Requirement: “Need CPQ + field service apps”  

Card:
- Sales / Service / Revenue direction  
- Matching **AppExchange** apps from catalog  
- Tips + Talk to Sales  

### Slide 10 — BOM & environments
Show Dev / QA / Prod table from BOM (high level only).  
Emphasize Microsoft MVP, controllable cost, separate indexes.

### Slide 11 — Success metrics
- Domain routing accuracy ≥ 90%  
- Schema-valid answers ≥ 95%  
- Sales accepts ≥ 70% of handoff packets  

### Slide 12 — Ask / Decision
Approve:
1. Phase 1 MVP build  
2. Knowledge pack + scrape legal path  
3. Pilot users + sales CTA ownership  

---

## Anticipated Questions & Crisp Answers

**Q: How does it know Planview vs Salesforce?**  
A: Router agent + optional UI chip + session lock + separate search indexes.

**Q: Will it give exact prices?**  
A: No for quote-based Planview deals. It recommends product/role structure; sales quotes.

**Q: Is scraping Salesforce legal?**  
A: Scoped allow-list, prefer official sources/APIs, legal review before Prod.

**Q: Why Microsoft Foundry not a custom LLM stack?**  
A: Enterprise identity, Agent Service, Observability, and .NET alignment already in our estate.

**Q: When agentic?**  
A: After advisory quality gates pass; then read APIs, then approved writes.

**Q: Can we add another product line later?**  
A: Yes — same router pattern, new specialist agent + index (“domain pack”).

---

## Workshop Facilitation Tips

- Open diagrams in diagrams.net live; zoom to Router box when Directors ask about switching.  
- Keep the UI mock on a second screen during the meeting.  
- Do not deep-dive model names unless asked — stay on business outcomes.  
- End with a single decision slide; send the full SDD afterward.  
