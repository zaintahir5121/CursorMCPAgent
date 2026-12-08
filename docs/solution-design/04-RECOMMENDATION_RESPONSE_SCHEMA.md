# Recommendation Response Schema  
## Predefined advisor output (Planview + Salesforce)

The backend **must** return this shape. The UI only renders cards — it does not free-form markdown dump.

## Compact UX (v2)

Chat shows a **tight card**: headline, ≤2-sentence why, one tip/service, at most one clarifying question, sources, one CTA. Planview may include a `discovery` object; the UI still keeps the card short.

---

## JSON Schema (draft 2020-12)

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://example.local/schemas/advisor-recommendation.json",
  "title": "AdvisorRecommendation",
  "type": "object",
  "additionalProperties": false,
  "required": [
    "domain",
    "confidence",
    "summary",
    "primary",
    "tips",
    "salesHandoff",
    "clarifyingQuestions"
  ],
  "properties": {
    "domain": {
      "type": "string",
      "enum": ["planview", "salesforce"]
    },
    "confidence": {
      "type": "string",
      "enum": ["high", "medium", "low"]
    },
    "summary": {
      "type": "string",
      "maxLength": 280,
      "description": "One short sentence restating the understood need."
    },
    "primary": {
      "type": "object",
      "required": ["productName", "why", "licenseGuidance"],
      "properties": {
        "productName": { "type": "string" },
        "productId": { "type": "string" },
        "why": { "type": "string", "maxLength": 400 },
        "licenseGuidance": {
          "type": "object",
          "required": ["model", "recommendation"],
          "properties": {
            "model": {
              "type": "string",
              "enum": [
                "named_user_role",
                "named_user",
                "edition",
                "flow_volume",
                "data_volume",
                "mixed",
                "sales_quoted"
              ]
            },
            "recommendation": { "type": "string" },
            "rolesOrTiers": {
              "type": "array",
              "maxItems": 6,
              "items": {
                "type": "object",
                "required": ["name", "whenToUse"],
                "properties": {
                  "name": { "type": "string" },
                  "whenToUse": { "type": "string" },
                  "estimatedCount": { "type": ["integer", "null"] }
                }
              }
            }
          }
        }
      }
    },
    "addons": {
      "type": "array",
      "maxItems": 5,
      "items": {
        "type": "object",
        "required": ["productName", "why"],
        "properties": {
          "productName": { "type": "string" },
          "why": { "type": "string" }
        }
      }
    },
    "tips": {
      "type": "array",
      "minItems": 1,
      "maxItems": 4,
      "items": { "type": "string", "maxLength": 200 }
    },
    "citations": {
      "type": "array",
      "items": {
        "type": "object",
        "required": ["title"],
        "properties": {
          "title": { "type": "string" },
          "url": { "type": "string" }
        }
      }
    },
    "clarifyingQuestions": {
      "type": "array",
      "maxItems": 2,
      "items": { "type": "string" }
    },
    "salesHandoff": {
      "type": "object",
      "required": ["enabled", "subject", "body"],
      "properties": {
        "enabled": { "type": "boolean" },
        "contactName": { "type": "string" },
        "phone": { "type": "string" },
        "email": { "type": "string", "format": "email" },
        "subject": { "type": "string" },
        "body": { "type": "string" }
      }
    },
    "disclaimer": {
      "type": "string",
      "default": "Recommendations are advisory. Commercial terms are confirmed by Sales."
    }
  }
}
```

---

## Example — Planview

```json
{
  "domain": "planview",
  "confidence": "high",
  "summary": "You need enterprise strategy-to-delivery planning with executive visibility and toolchain sync.",
  "primary": {
    "productName": "Planview Portfolios",
    "productId": "pv-portfolios",
    "why": "Fits strategic portfolio management: investment prioritization, capacity, OKRs, and scenario planning.",
    "licenseGuidance": {
      "model": "named_user_role",
      "recommendation": "License by role, not a single flat tier.",
      "rolesOrTiers": [
        { "name": "Full User", "whenToUse": "Planners and portfolio managers", "estimatedCount": 200 },
        { "name": "Viewer", "whenToUse": "Executives consuming dashboards", "estimatedCount": 50 }
      ]
    }
  },
  "addons": [
    { "productName": "Planview Hub", "why": "Near real-time sync with Jira / Azure DevOps / ServiceNow." },
    { "productName": "Planview Viz", "why": "Value-stream and flow metrics across the delivery toolchain." }
  ],
  "tips": [
    "Pick one core PPM/SPM product first; avoid stacking AdaptiveWork and PPM Pro without a clear split.",
    "Hub is usually licensed by integration flows; size flows early with Sales.",
    "Exact pricing is quote-based — this card is a packaging guide, not a price list."
  ],
  "citations": [
    { "title": "Planview Portfolios overview", "url": "https://www.planview.com/" }
  ],
  "clarifyingQuestions": [
    "Do you already standardize on Jira, Azure DevOps, or ServiceNow for team delivery?"
  ],
  "salesHandoff": {
    "enabled": true,
    "contactName": "Planview Sales Desk",
    "phone": "+1-555-0100",
    "email": "planview.sales@example.com",
    "subject": "Advisor Lead — Planview Portfolios",
    "body": "Customer need: enterprise SPM + Jira sync + flow metrics.\nRecommendation: Portfolios (Full+Viewer) + Hub + Viz.\nConfidence: high."
  },
  "disclaimer": "Recommendations are advisory. Commercial terms are confirmed by Sales."
}
```

---

## Example — Salesforce

```json
{
  "domain": "salesforce",
  "confidence": "medium",
  "summary": "You want CRM plus CPQ capabilities and complementary AppExchange apps.",
  "primary": {
    "productName": "Sales Cloud + Revenue/CPQ path",
    "productId": "sf-sales-revenue",
    "why": "Core CRM with quoting/CPQ direction matching your stated sales process needs.",
    "licenseGuidance": {
      "model": "edition",
      "recommendation": "Align edition to required automation and CPQ depth; confirm with Sales for entitlement bundling.",
      "rolesOrTiers": [
        { "name": "Sales users", "whenToUse": "AEs / AMs in CRM", "estimatedCount": null },
        { "name": "CPQ users", "whenToUse": "Users building complex quotes", "estimatedCount": null }
      ]
    }
  },
  "addons": [
    { "productName": "Relevant AppExchange apps (from catalog match)", "why": "Extend CPQ/field processes without custom build where a listed app fits." }
  ],
  "tips": [
    "Validate AppExchange apps against security review and your org’s integration standards.",
    "Edition choice should follow required features, not brand familiarity alone."
  ],
  "citations": [],
  "clarifyingQuestions": [
    "Is this a new Salesforce org or an existing edition upgrade?"
  ],
  "salesHandoff": {
    "enabled": true,
    "contactName": "Salesforce Sales Desk",
    "phone": "+1-555-0101",
    "email": "salesforce.sales@example.com",
    "subject": "Advisor Lead — Salesforce Sales/CPQ",
    "body": "Customer need: CRM + CPQ + marketplace apps.\nRecommendation: Sales Cloud + Revenue/CPQ path + catalog matches.\nConfidence: medium."
  },
  "disclaimer": "Recommendations are advisory. Commercial terms are confirmed by Sales."
}
```

---

## UI rendering rules

1. Show **summary** in one line.  
2. Show **primary product** as the hero of the card.  
3. Show **licenseGuidance** as bullets (max 6).  
4. Show **tips** as a short list (max 4).  
5. Always show **Talk to Sales** if `salesHandoff.enabled`.  
6. Hide citations behind “Sources” expander.  
7. No walls of prose — if model returns extra text, API strips it.  
