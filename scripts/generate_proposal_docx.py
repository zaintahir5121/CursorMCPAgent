#!/usr/bin/env python3
"""
Generates the comprehensive executive-ready Word Solution Proposal (.docx)
with embedded Draw.io diagram renders, structured tables from the real Planview KB JSON,
HLD, LLD, Knowledge Base build flow, Implementation Way, and Time & Resource plan.
"""

import json
from pathlib import Path
from docx import Document
from docx.shared import Inches, Pt, RGBColor
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.enum.table import WD_TABLE_ALIGNMENT, WD_ALIGN_VERTICAL
from docx.oxml import OxmlElement, parse_xml
from docx.oxml.ns import nsdecls, qn

ROOT = Path(__file__).resolve().parent.parent
DOCS_DIR = ROOT / "docs"
RENDERED_DIR = ROOT / "diagrams" / "rendered"
KB_PATH = ROOT / "knowledge-base" / "planview-public-kb.json"
CONN_PATH = ROOT / "knowledge-base" / "connectors-kb.json"
DOCS_DIR.mkdir(parents=True, exist_ok=True)

NAVY = RGBColor(0x0F, 0x17, 0x2A)
BLUE = RGBColor(0x1D, 0x4E, 0xD8)
TEAL = RGBColor(0x04, 0x78, 0x57)
SLATE = RGBColor(0x33, 0x41, 0x55)
MUTED = RGBColor(0x64, 0x74, 0x8B)
WHITE = RGBColor(0xFF, 0xFF, 0xFF)


def set_cell_bg(cell, hex_color: str):
    shading = parse_xml(f'<w:shd {nsdecls("w")} w:fill="{hex_color}"/>')
    cell._tc.get_or_add_tcPr().append(shading)


def set_cell_margins(cell, top=80, bottom=80, left=110, right=110):
    tcPr = cell._tc.get_or_add_tcPr()
    tcMar = OxmlElement('w:tcMar')
    for m, val in [('top', top), ('bottom', bottom), ('left', left), ('right', right)]:
        node = OxmlElement(f'w:{m}')
        node.set(qn('w:w'), str(val))
        node.set(qn('w:type'), 'dxa')
        tcMar.append(node)
    tcPr.append(tcMar)


def set_table_borders(table, color="CBD5E1"):
    tblPr = table._tbl.tblPr
    borders = parse_xml(
        f'<w:tblBorders {nsdecls("w")}>'
        f'<w:top w:val="single" w:sz="4" w:space="0" w:color="{color}"/>'
        f'<w:bottom w:val="single" w:sz="6" w:space="0" w:color="1D4ED8"/>'
        f'<w:insideH w:val="single" w:sz="4" w:space="0" w:color="{color}"/>'
        f'<w:left w:val="none"/><w:right w:val="none"/><w:insideV w:val="none"/>'
        f'</w:tblBorders>'
    )
    tblPr.append(borders)


def add_callout(doc, title: str, body: str, bg_hex="EFF6FF", border_hex="1D4ED8"):
    tbl = doc.add_table(rows=1, cols=1)
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    tbl.autofit = False
    tbl.columns[0].width = Inches(6.5)
    cell = tbl.cell(0, 0)
    cell.width = Inches(6.5)
    set_cell_bg(cell, bg_hex)
    set_cell_margins(cell, top=120, bottom=120, left=180, right=160)
    tcPr = cell._tc.get_or_add_tcPr()
    tcBorders = parse_xml(
        f'<w:tcBorders {nsdecls("w")}>'
        f'<w:left w:val="single" w:sz="24" w:space="0" w:color="{border_hex}"/>'
        f'<w:top w:val="none"/><w:right w:val="none"/><w:bottom w:val="none"/>'
        f'</w:tcBorders>'
    )
    tcPr.append(tcBorders)
    p = cell.paragraphs[0]
    p.paragraph_format.space_before = Pt(0)
    p.paragraph_format.space_after = Pt(3)
    r_title = p.add_run(title)
    r_title.bold = True
    r_title.font.size = Pt(10.5)
    r_title.font.color.rgb = NAVY
    p2 = cell.add_paragraph()
    p2.paragraph_format.space_before = Pt(0)
    p2.paragraph_format.space_after = Pt(0)
    r_body = p2.add_run(body)
    r_body.font.size = Pt(9.5)
    r_body.font.color.rgb = SLATE
    spacer = doc.add_paragraph()
    spacer.paragraph_format.space_before = Pt(0)
    spacer.paragraph_format.space_after = Pt(4)


def add_styled_table(doc, headers, rows, col_widths=None, header_bg="0F172A"):
    tbl = doc.add_table(rows=1 + len(rows), cols=len(headers))
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    tbl.autofit = False
    set_table_borders(tbl)

    # Header row
    hdr_row = tbl.rows[0]
    trPr = hdr_row._tr.get_or_add_trPr()
    trPr.append(parse_xml(f'<w:tblHeader {nsdecls("w")}/>'))
    for i, h in enumerate(headers):
        cell = hdr_row.cells[i]
        if col_widths:
            cell.width = Inches(col_widths[i])
        set_cell_bg(cell, header_bg)
        set_cell_margins(cell, top=90, bottom=90, left=100, right=100)
        cell.vertical_alignment = WD_ALIGN_VERTICAL.CENTER
        p = cell.paragraphs[0]
        p.paragraph_format.space_before = Pt(0)
        p.paragraph_format.space_after = Pt(0)
        run = p.add_run(h)
        run.bold = True
        run.font.size = Pt(9)
        run.font.color.rgb = WHITE

    # Data rows
    for r_idx, row_vals in enumerate(rows):
        row = tbl.rows[r_idx + 1]
        bg = "F8FAFC" if r_idx % 2 == 1 else "FFFFFF"
        for c_idx, val in enumerate(row_vals):
            cell = row.cells[c_idx]
            if col_widths:
                cell.width = Inches(col_widths[c_idx])
            set_cell_bg(cell, bg)
            set_cell_margins(cell, top=75, bottom=75, left=100, right=100)
            cell.vertical_alignment = WD_ALIGN_VERTICAL.TOP
            p = cell.paragraphs[0]
            p.paragraph_format.space_before = Pt(0)
            p.paragraph_format.space_after = Pt(0)
            run = p.add_run(str(val))
            run.font.size = Pt(8.8)
            run.font.color.rgb = NAVY if c_idx == 0 else SLATE
            if c_idx == 0:
                run.bold = True

    sp = doc.add_paragraph()
    sp.paragraph_format.space_before = Pt(0)
    sp.paragraph_format.space_after = Pt(6)


def add_section_heading(doc, number_str: str, title: str):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(14)
    p.paragraph_format.space_after = Pt(6)
    p.paragraph_format.keep_with_next = True
    pPr = p._p.get_or_add_pPr()
    pPr.append(parse_xml(
        f'<w:pBdr {nsdecls("w")}><w:bottom w:val="single" w:sz="12" w:space="4" w:color="1D4ED8"/></w:pBdr>'
    ))
    r1 = p.add_run(f"{number_str}  ")
    r1.bold = True
    r1.font.size = Pt(15)
    r1.font.color.rgb = BLUE
    r2 = p.add_run(title)
    r2.bold = True
    r2.font.size = Pt(15)
    r2.font.color.rgb = NAVY


def add_sub_heading(doc, title: str):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(10)
    p.paragraph_format.space_after = Pt(4)
    p.paragraph_format.keep_with_next = True
    r = p.add_run(title)
    r.bold = True
    r.font.size = Pt(11.5)
    r.font.color.rgb = BLUE


def add_body(doc, text: str, bold_prefix: str = ""):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(0)
    p.paragraph_format.space_after = Pt(5)
    p.paragraph_format.line_spacing = 1.15
    if bold_prefix:
        rb = p.add_run(bold_prefix)
        rb.bold = True
        rb.font.size = Pt(9.8)
        rb.font.color.rgb = NAVY
    r = p.add_run(text)
    r.font.size = Pt(9.8)
    r.font.color.rgb = SLATE


def add_bullet(doc, bold_prefix: str, text: str):
    p = doc.add_paragraph(style="List Bullet")
    p.paragraph_format.space_before = Pt(1)
    p.paragraph_format.space_after = Pt(3)
    p.paragraph_format.line_spacing = 1.12
    if bold_prefix:
        rb = p.add_run(bold_prefix)
        rb.bold = True
        rb.font.size = Pt(9.5)
        rb.font.color.rgb = NAVY
    r = p.add_run(text)
    r.font.size = Pt(9.5)
    r.font.color.rgb = SLATE


def add_diagram(doc, png_filename: str, caption: str, drawio_ref: str):
    img_path = RENDERED_DIR / png_filename
    if img_path.exists():
        p = doc.add_paragraph()
        p.alignment = WD_ALIGN_PARAGRAPH.CENTER
        p.paragraph_format.space_before = Pt(6)
        p.paragraph_format.space_after = Pt(2)
        p.paragraph_format.keep_with_next = True
        p.add_run().add_picture(str(img_path), width=Inches(6.55))

        cap = doc.add_paragraph()
        cap.alignment = WD_ALIGN_PARAGRAPH.CENTER
        cap.paragraph_format.space_before = Pt(0)
        cap.paragraph_format.space_after = Pt(8)
        rc = cap.add_run(f"{caption}  (Editable Draw.io Source: diagrams/{drawio_ref})")
        rc.italic = True
        rc.font.size = Pt(8.5)
        rc.font.color.rgb = MUTED


def build_proposal():
    kb = json.loads(KB_PATH.read_text(encoding="utf-8"))
    conn_kb = json.loads(CONN_PATH.read_text(encoding="utf-8"))

    doc = Document()

    # Page setup
    for sec in doc.sections:
        sec.top_margin = Inches(0.75)
        sec.bottom_margin = Inches(0.75)
        sec.left_margin = Inches(0.85)
        sec.right_margin = Inches(0.85)
        sec.different_first_page_header_footer = True

        # Running header & footer
        hdr = sec.header.paragraphs[0]
        hdr.alignment = WD_ALIGN_PARAGRAPH.RIGHT
        rh = hdr.add_run("Enterprise MCP Agentic Advisory Platform  |  Microsoft Foundry & .NET 8 Solution Proposal")
        rh.font.size = Pt(8)
        rh.font.color.rgb = MUTED

        ftr = sec.footer.paragraphs[0]
        ftr.alignment = WD_ALIGN_PARAGRAPH.CENTER
        rf = ftr.add_run("Confidential — Solution Architecture Proposal  |  Planview • Salesforce • OutSystems MCP Platform")
        rf.font.size = Pt(8)
        rf.font.color.rgb = MUTED

    normal = doc.styles["Normal"]
    normal.font.name = "Calibri"
    normal.font.size = Pt(10)

    # ================= COVER PAGE =================
    banner_tbl = doc.add_table(rows=1, cols=1)
    banner_tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    banner_tbl.autofit = False
    banner_tbl.columns[0].width = Inches(6.8)
    bcell = banner_tbl.cell(0, 0)
    bcell.width = Inches(6.8)
    set_cell_bg(bcell, "0F172A")
    set_cell_margins(bcell, top=340, bottom=340, left=280, right=280)

    p0 = bcell.paragraphs[0]
    r0 = p0.add_run("SOLUTION ARCHITECTURE PROPOSAL & EXECUTIVE BLUEPRINT")
    r0.bold = True
    r0.font.size = Pt(10)
    r0.font.color.rgb = RGBColor(0x60, 0xA5, 0xFA)

    p1 = bcell.add_paragraph()
    p1.paragraph_format.space_before = Pt(10)
    r1 = p1.add_run("Enterprise MCP Agentic Advisory & Automation Platform")
    r1.bold = True
    r1.font.size = Pt(24)
    r1.font.color.rgb = WHITE

    p2 = bcell.add_paragraph()
    p2.paragraph_format.space_before = Pt(6)
    r2 = p2.add_run("Built on Microsoft Azure AI Foundry, Foundry IQ (Azure AI Search), Model Context Protocol (MCP), and Microsoft .NET 8")
    r2.font.size = Pt(12)
    r2.font.color.rgb = RGBColor(0xCB, 0xD5, 0xE1)

    p3 = bcell.add_paragraph()
    p3.paragraph_format.space_before = Pt(14)
    r3 = p3.add_run("Flagship Use Case: Planview Licensing & Solution Advisor (Advisory → Agentic APIs & NV MSP)\nEnterprise Expansion: Unified MCP Front-Door with Salesforce Automation & OutSystems AI SDLC Connectors")
    r3.font.size = Pt(10)
    r3.font.color.rgb = RGBColor(0x93, 0xC5, 0xFD)

    doc.add_paragraph()
    add_styled_table(
        doc,
        ["Document Attribute", "Details"],
        [
            ["Prepared For", "Chief Technology & Information Officer (CTIO), Executive Leadership & Practice Directors"],
            ["Prepared By", "Solution Architecture Practice (Ideation & Advisory Lead)"],
            ["Primary Target Platform", "Microsoft .NET 8 (Blazor Interactive Server + MCP Server), Microsoft Azure AI Foundry, Azure AI Search"],
            ["Unified Connector Scope", "Connector 1: Planview (Flagship MVP)  |  Connector 2: Salesforce  |  Connector 3: OutSystems (AI SDLC)"],
            ["Document Version & Date", "Version 1.0 — November 2026"],
            ["Companion Deliverables", "1) Live .NET 8 Blazor + MCP Demo App   2) 4 Native Draw.io Diagrams (.drawio)   3) Structured Planview Public KB JSON   4) Executive Pitch Deck (.pptx)"]
        ],
        col_widths=[2.2, 4.6],
        header_bg="1E3A8A"
    )

    add_callout(
        doc,
        "Executive Value Proposition",
        "Instead of building three isolated point-solution chatbots for Planview, Salesforce, and OutSystems, this architecture establishes ONE standards-compliant Model Context Protocol (MCP) Front-Door powered by .NET 8, Microsoft Azure AI Foundry, and Azure AI Search. Any client (our Blazor executive portal, Microsoft Copilot/Teams, VS Code/Cursor, or customer portals) connects once and seamlessly scales from Phase 1 Advisory intelligence (product & tier discovery) to Phase 2 Agentic API execution (automated NV MSP user provisioning, Salesforce CRM workflow execution, and OutSystems AI SDLC generation).",
        bg_hex="EFF6FF",
        border_hex="1D4ED8"
    )

    doc.add_page_break()

    # ================= SECTION 1: INTRODUCTION =================
    add_section_heading(doc, "1.", "Introduction & Executive Summary")
    add_sub_heading(doc, "1.1 Business Context & CTIO Mandate")
    add_body(
        doc,
        "Following the strategic knowledge-sharing session with the Planview Director and direction from the CTIO, our organization has an immediate opportunity to differentiate its advisory, managed services (NV MSP), and digital transformation practices by introducing an AI-powered Agentic Advisory Platform. New and existing enterprise customers frequently struggle to map complex portfolio, resource, financial, and delivery challenges onto the right Planview products, role-based license units, and offering tiers."
    )
    add_body(
        doc,
        "Our initial flagship objective is an intelligent Planview Product & Licensing Advisor that interviews new or existing customers about their requirements and recommends the optimal product mix, subscription tier (Tier 1 Basic, Tier 2 Advanced, or Tier 3 Enterprise), and discovery pricing structure—grounded in Planview's verified public product catalog and our internal qualification rubric. By designing this platform on a unified Model Context Protocol (MCP) architecture from day one, the exact same backbone immediately evolves from Advisory Mode into full Agentic API Mode for Planview, while reusing the front-door for Salesforce (Advisory + CRM Workflow Automation) and OutSystems (AI-Driven SDLC)."
    )

    add_sub_heading(doc, "1.2 Planview Director Discovery Framework — Core Inputs Captured")
    add_body(doc, "Every element from the Planview Director's briefing is codified directly into our Knowledge Base, scoring engine, and live .NET 8 Blazor demonstration:")
    add_bullet(doc, "Discovery & Pricing Intelligence: ", "Guide customers through structured pricing discovery based on user roles (FLEX, Full, Team Member, Viewer, Time-Capture), integration flows (Planview Hub), analytics volume (Planview Viz), and AI consumption (Planview Anvi AI Units / AAUs).")
    add_bullet(doc, "End-to-End Planview Value Lifecycle: ", "Planning → Execution → Resources → Outcome. Connects work planning, property/portfolio alignment, project financials, budget planning & re-forecasting ('redos'), and global resource visibility directly to CTO and CEO executive dashboards.")
    add_bullet(doc, "Three-Tier Offering Packaging: ", "Tier 1 — Basic (Essential work delivery), Tier 2 — Advanced (Portfolio, global resources & project financials), and Tier 3 — Enterprise (Strategic Portfolio Management, C-suite dashboards, Flow Analytics & Agentic AI).")
    add_bullet(doc, "Best-Fit Customer Qualification ('Which Customer Gives the Best Value'): ", "Evaluates every customer across four weighted dimensions: Capability, Attention (executive sponsorship), Focus (outcome clarity), and NV AI Agent readiness.")
    add_bullet(doc, "NV MSP Automated User Provisioning: ", "Enables our Managed Service Provider (NV MSP) practice to progress smoothly from advisory recommendations into API-driven tenant onboarding and automated role-based user creation.")

    add_sub_heading(doc, "1.3 Strategic Multi-Practice Vision (One MCP Front-Door, Three Connectors)")
    add_styled_table(
        doc,
        ["Enterprise Connector", "Phase 1: Advisory Mode (Immediate)", "Phase 2: Agentic API Mode (Autonomous)", "Integration Protocol"],
        [
            [
                "1. Planview\n(Flagship MVP)",
                "Product mix, Tier 1/2/3 recommendation, discovery pricing units, lifecycle gap analysis & NV Fit Scorecard.",
                "NV MSP automated user/role creation, live portfolio budget/redo queries, global resource capacity & Anvi AI insights.",
                "MCP Tools → Planview Cloud REST/OData APIs & Admin SCIM"
            ],
            [
                "2. Salesforce\n(CRM Automation)",
                "Sales/Service/Data Cloud & Agentforce edition sizing, license optimization & automation ROI discovery.",
                "Autonomous Opportunity/Lead/Case workflow automation + cross-connector Closed-Won Deal → Planview project creation.",
                "MCP Federation → Salesforce Hosted MCP Servers (GA) + Flow/Apex APIs"
            ],
            [
                "3. OutSystems\n(AI SDLC)",
                "OutSystems ODC vs O11 readiness, AI SDLC maturity assessment & Mentor / Agent Workbench blueprint.",
                "Requirement-to-App blueprint generation (Entities, Screens, Actions, Tests), Context Graph checks & Agent Guardrails audit.",
                "Custom .NET 8 MCP Adapter → OutSystems ODC REST APIs, Mentor & Data Fabric"
            ]
        ],
        col_widths=[1.25, 1.85, 2.0, 1.7],
        header_bg="0F172A"
    )

    # ================= SECTION 2: KNOWLEDGE BASE & BUILD FLOW =================
    add_section_heading(doc, "2.", "Planview Public Knowledge Base & Ingestion Pipeline")
    add_sub_heading(doc, "2.1 How the Knowledge Base is Built (5-Stage Automated Pipeline)")
    add_body(
        doc,
        "A core requirement for management confidence is zero-hallucination accuracy: every product recommendation, tier mapping, and licensing explanation must trace back to verified Planview public documentation or approved internal pricing discovery playbooks. Figure 1 illustrates the 5-stage automated Knowledge Base construction pipeline feeding Microsoft Foundry IQ (Azure AI Search)."
    )
    add_diagram(doc, "03-Knowledge-Base-Pipeline.png", "Figure 1: Planview Public Knowledge Base Ingestion, Vectorization & Continuous Governance Flow", "03-Knowledge-Base-Pipeline.drawio")

    add_bullet(doc, "Stage 1 — Approved Source Collection: ", "Collects public Planview product pages (planview.com/products-solutions), Planview Customer Success Center docs (Anvi AI overview, Planview.Me role-based use cases, Planview Hub supported cloud versions), authorized licensing guides, and internal Director/NV MSP tier rules.")
    add_bullet(doc, "Stage 2 — Automated Extraction & Audit Snapshotting: ", "A scheduled .NET 8 Azure Function / Worker extracts clean semantic text and pricing tables, strips navigation noise, and writes immutable raw snapshots with SHA-256 content hashes into Azure Blob Storage.")
    add_bullet(doc, "Stage 3 — Canonical Normalization & Taxonomy Enrichment: ", "Transforms raw content into our canonical JSON schema (knowledge-base/planview-public-kb.json), tagging each product with recommendedTiers (1/2/3), lifecycleStages (Planning/Execution/Resources/Outcome), licensingModel, discoveryQuestions, apiAndAgenticReadiness, and mandatory sourceUrl citations.")
    add_bullet(doc, "Stage 4 — Semantic Chunking & Foundry Vectorization: ", "Splits documents into 400–600 token chunks (80-token overlap) preserving tables and tier boundaries, then generates 3,072-dimensional embeddings using Azure AI Foundry's text-embedding-3-large deployment via Managed Identity.")
    add_bullet(doc, "Stage 5 — Hybrid Indexing & MCP Serving (Foundry IQ): ", "Upserts chunks into Azure AI Search index planview-enterprise-advisory-idx configured with HNSW Cosine Vector search, BM25 keyword scoring, and L2 Semantic Reranking—exposed natively to Microsoft Foundry Agents via the MCP knowledge_base_retrieve tool.")

    add_sub_heading(doc, "2.2 Curated Planview Public Product & Licensing Catalog (Indexed in KB)")
    prod_rows = []
    for p in kb["products"]:
        tiers_str = ", ".join(f"T{t}" for t in p["recommendedTiers"])
        lc_str = " → ".join(p["lifecycleStages"])
        prod_rows.append([
            f"{p['name']}\n({p['formerName']})",
            p["category"],
            tiers_str,
            lc_str,
            p["licensingModel"]
        ])
    add_styled_table(
        doc,
        ["Planview Product", "Category", "Tiers", "Lifecycle Coverage", "Public Licensing & Pricing Discovery Unit"],
        prod_rows,
        col_widths=[1.35, 1.3, 0.55, 1.25, 2.35],
        header_bg="1E3A8A"
    )

    add_sub_heading(doc, "2.3 Planview 3-Tier Offering Packaging Matrix")
    tier_rows = []
    for t in kb["offeringTiers"]:
        tier_rows.append([
            t["name"],
            t["targetSegment"],
            ", ".join(t["recommendedProducts"]).replace("pv-", "").title(),
            t["estimatedAnnualInvestmentRange"],
            t["nvMspSupport"]
        ])
    add_styled_table(
        doc,
        ["Offering Tier", "Target Customer Profile", "Core Products", "Indicative Discovery Range", "NV MSP Provisioning"],
        tier_rows,
        col_widths=[1.1, 1.55, 1.25, 1.3, 1.6],
        header_bg="047857"
    )

    doc.add_page_break()

    # ================= SECTION 3: HIGH-LEVEL DESIGN (HLD) =================
    add_section_heading(doc, "3.", "High-Level Design (HLD)")
    add_sub_heading(doc, "3.1 Target Enterprise Architecture — Unified MCP Front-Door")
    add_body(
        doc,
        "The High-Level Design separates client experiences, AI reasoning, knowledge retrieval, and system-of-record connectors through the open Model Context Protocol (MCP). Hosting the MCP Front-Door on Microsoft .NET 8 ensures enterprise-grade type safety, high throughput, native Microsoft Entra ID integration, and seamless compatibility with Microsoft Azure AI Foundry."
    )
    add_diagram(doc, "01-High-Level-Architecture.png", "Figure 2: High-Level Design — Unified MCP Front-Door on Microsoft .NET 8, Azure AI Foundry & 3 Enterprise Connectors", "01-High-Level-Architecture.drawio")

    add_sub_heading(doc, "3.2 Architectural Pillars")
    add_bullet(doc, "1. Client-Agnostic MCP Consumption: ", "Any MCP-compatible client—our .NET 8 Blazor executive portal, Microsoft Copilot/Teams, Cursor/VS Code IDEs, or customer web portals—connects to a single /mcp endpoint using standard JSON-RPC 2.0 over Streamable HTTP/SSE.")
    add_bullet(doc, "2. .NET 8 Unified MCP Front-Door & Governance Layer: ", "Enforces Entra ID OAuth2/OIDC authentication, NV MSP multi-tenant routing, tool schema validation, rate limiting, PII guardrails, and mandatory human-in-the-loop approval before mutating API calls (such as provisioning users or modifying Salesforce opportunities).")
    add_bullet(doc, "3. Microsoft Azure AI Foundry & Foundry IQ Intelligence Core: ", "Uses Azure AI Foundry Agent Service (gpt-4.1 for complex solution synthesis, gpt-4.1-mini for fast routing/classification) paired with Foundry IQ (Azure AI Search) hybrid retrieval to ground every response in verified citations.")
    add_bullet(doc, "4. Three Pluggable Enterprise Connectors: ", "Planview (Cloud REST/OData & Admin SCIM), Salesforce (federating directly with Salesforce Hosted MCP Servers GA + Flow/Apex APIs), and OutSystems (custom .NET 8 MCP bridge to OutSystems ODC APIs, Mentor, and Enterprise Context Graph).")

    add_sub_heading(doc, "3.3 Advisory-to-Agentic Evolution & Customer Qualification Flow")
    add_body(
        doc,
        "To minimize initial delivery risk while showcasing full strategic upside to executive leadership, the solution intentionally separates Phase 1 (Read-Only Grounded Advisory) from Phase 2 (Authenticated Agentic API Execution). Figure 3 details the Planview Value Lifecycle, Phase 1 → Phase 2 transition, and 3-Tier Matrix."
    )
    add_diagram(doc, "04-Advisory-to-Agentic-Journey.png", "Figure 3: Advisory-to-Agentic Evolution, Planview Value Lifecycle & 3-Tier Qualification Matrix", "04-Advisory-to-Agentic-Journey.drawio")

    doc.add_page_break()

    # ================= SECTION 4: LOW-LEVEL DESIGN (LLD) =================
    add_section_heading(doc, "4.", "Low-Level Design (LLD)")
    add_sub_heading(doc, "4.1 .NET 8 Monolithic Application & Internal Component Design")
    add_body(
        doc,
        "For rapid executive demonstration and clean future microservice extraction, the working application (src/EnterpriseMcpAdvisor) is engineered as a modular .NET 8 monolith. It combines an Interactive Server Blazor single-page executive UI, an embedded standards-compliant MCP JSON-RPC 2.0 Server (/mcp), REST advisory endpoints (/api/*), a hybrid local/Azure Search RAG engine, and three strongly-typed connector adapters inside a single deployable ASP.NET Core 8 process."
    )
    add_diagram(doc, "02-Low-Level-Design.png", "Figure 4: Low-Level Design — .NET 8 Component Architecture, DI Contracts & Connector Adapters", "02-Low-Level-Design.drawio")

    add_sub_heading(doc, "4.2 Core .NET 8 Service Contracts & Responsibilities")
    add_styled_table(
        doc,
        ["Component / File (.NET 8)", "Lifetime", "Core Responsibilities & Technical Mechanics"],
        [
            [
                "Program.cs",
                "Host Entry",
                "Configures Blazor Interactive Server, DI services, POST /mcp JSON-RPC endpoint, REST APIs (/api/advise, /api/kb/search, /api/kb/ingest, /api/downloads/{file}) & health telemetry."
            ],
            [
                "KnowledgeBaseService.cs",
                "Singleton",
                "Loads planview-public-kb.json & connectors-kb.json at startup; implements BM25 + semantic keyword weighted retrieval with source URLs; simulates 5-stage Azure AI Search ingestion pipeline with live chunk & vector metrics."
            ],
            [
                "AdvisoryEngineService.cs",
                "Scoped",
                "Executes weighted Tier 1/2/3 classification, maps Planning → Execution → Resources → Outcome coverage, calculates Customer Fit Scorecard (Capability, Attention, Focus, NV AI Agent), estimates discovery pricing, and optionally invokes Azure AI Foundry OpenAI chat completions when credentials are configured."
            ],
            [
                "ConnectorOrchestratorService.cs",
                "Singleton",
                "Unified strategy router across Planview, Salesforce, and OutSystems. Executes Advisory queries and Agentic API actions (NV MSP user creation, live portfolio budget/redo inspection, Salesforce opportunity automation, Deal-to-Planview sync, OutSystems AI SDLC blueprint & guardrail audit)."
            ],
            [
                "McpServerService.cs",
                "Singleton",
                "Implements MCP JSON-RPC 2.0 protocol: initialize, tools/list, tools/call, resources/list, resources/read. Exposes 10 live tools across all 3 connectors and maintains an in-memory trace log visible inside the Blazor MCP Inspector."
            ],
            [
                "Home.razor",
                "Interactive SPA",
                "Single-page monolithic executive workspace combining 4 seamlessly switchable studio panes: (1) Live Advisory & Agentic Copilot, (2) Live MCP Protocol Inspector & 3-Connector Playground, (3) Knowledge Base Explorer & Ingestion Simulator, (4) Executive Architecture Blueprint & Proposal Downloads."
            ]
        ],
        col_widths=[1.6, 0.9, 4.3],
        header_bg="5B21B6"
    )

    add_sub_heading(doc, "4.3 Exposed MCP Protocol Tool Catalog (JSON-RPC 2.0 /mcp)")
    tool_rows = [
        ["planview_search_kb", "Planview", "Advisory", "Hybrid search over Planview public products, FLEX/role licensing, Hub, Viz & Anvi AAUs."],
        ["planview_recommend_solution", "Planview", "Advisory", "Full requirement-to-tier recommendation (Tier 1/2/3), product mix, discovery quote & NV Fit Scorecard."],
        ["planview_provision_msp_user", "Planview", "Agentic API", "Simulates/invokes NV MSP SCIM user creation with FLEX/Admin/Viewer role & tenant assignment."],
        ["planview_get_portfolio_snapshot", "Planview", "Agentic API", "Retrieves live executive CTO/CEO portfolio health, planned-vs-actual budgets (redos) & global resource utilization."],
        ["salesforce_advise_architecture", "Salesforce", "Advisory", "Advises on Sales/Service/Data Cloud & Agentforce licensing, workflow automation & ROI."],
        ["salesforce_automate_opportunity_flow", "Salesforce", "Agentic API", "Triggers Salesforce Hosted MCP / Flow automation for lead scoring, quote prep & stage progression."],
        ["salesforce_sync_deal_to_planview", "Cross-Connector", "Agentic API", "Demonstrates cross-system orchestration: Closed-Won Salesforce deal automatically initializes Planview project & resources."],
        ["outsystems_advise_ai_sdlc", "OutSystems", "Advisory", "Assesses OutSystems ODC/O11 AI SDLC maturity, Mentor adoption & Agent Workbench governance."],
        ["outsystems_generate_sdlc_blueprint", "OutSystems", "Agentic API", "Converts business requirements into structured OutSystems Entities, Screens, Server Actions & Test Specs."],
        ["outsystems_run_guardrail_audit", "OutSystems", "Agentic API", "Runs PII, security, prompt-injection & Enterprise Context Graph architecture compliance audit."]
    ]
    add_styled_table(
        doc,
        ["MCP Tool Name", "Connector", "Mode", "Functional Behavior"],
        tool_rows,
        col_widths=[1.85, 0.95, 0.85, 3.15],
        header_bg="047857"
    )

    add_sub_heading(doc, "4.4 Customer Fit Scorecard & Tier Classification Formula")
    add_body(
        doc,
        "To directly answer the Planview Director's strategic question ('Which customer gives the best value?'), AdvisoryEngineService computes a transparent 0–100 score across four dimensions plus a composite NV Priority Rating:"
    )
    add_bullet(doc, "Capability Score (Weight 25%): ", "Evaluates seat scale, multi-portfolio complexity, existing delivery tools (Jira/ADO/ServiceNow/Salesforce), and API readiness.")
    add_bullet(doc, "Attention Score (Weight 25%): ", "Measures C-level sponsorship—specifically CTO, CEO, and CFO visibility demands, executive dashboards, and financial governance urgency.")
    add_bullet(doc, "Focus Score (Weight 25%): ", "Scores clarity across the four Planview value pillars: Planning, Execution, Resources (global visibility & budgets/redos), and measurable Outcome.")
    add_bullet(doc, "NV AI Agent Score (Weight 25%): ", "Measures openness to AI-assisted advisory, Planview Anvi AI, MCP cross-system automation, and NV MSP managed onboarding.")

    add_sub_heading(doc, "4.5 Azure AI Foundry & Foundry IQ Production Integration Pattern (.NET 8)")
    add_callout(
        doc,
        "Production Microsoft Foundry .NET 8 Pattern (Zero-Refactor Upgrade Path)",
        "In Demo Mode (zero API keys required), EnterpriseMcpAdvisor uses its deterministic local hybrid retriever and scoring engine so management demos never fail offline. Setting AzureFoundry:Endpoint, AzureFoundry:DeploymentName (e.g., gpt-4.1), and AzureSearch:Endpoint in appsettings.json activates live Azure AI Foundry reasoning and Azure AI Search vector queries using DefaultAzureCredential (Managed Identity)—plus external Foundry Agents can attach directly to our /mcp endpoint via ResponseTool.CreateMcpTool().",
        bg_hex="F5F3FF",
        border_hex="6D28D9"
    )

    doc.add_page_break()

    # ================= SECTION 5: IMPLEMENTATION WAY =================
    add_section_heading(doc, "5.", "Implementation Way & Execution Blueprint")
    add_sub_heading(doc, "5.1 Step-by-Step Production Engineering Methodology")
    add_bullet(doc, "Step 1 — Infrastructure as Code (Azure Bicep / Terraform): ", "Provision Microsoft Azure AI Foundry hub/project (gpt-4.1, gpt-4.1-mini, text-embedding-3-large), Azure AI Search (Standard S1 with Semantic Ranker), Azure Container Apps / App Service (.NET 8 Linux), Azure Key Vault, Blob Storage, and Application Insights with private endpoints and Managed Identities.")
    add_bullet(doc, "Step 2 — Knowledge Base Ingestion Automation: ", "Deploy the .NET 8 ingestion worker using knowledge-base/azure-ai-search-index-schema.json. Run initial crawl of approved Planview public listings + Director playbooks, validate citations via golden-set evaluations (≥95% citation accuracy), and schedule weekly delta syncs.")
    add_bullet(doc, "Step 3 — Hardening the .NET 8 MCP Front-Door: ", "Enable Entra ID OAuth 2.0 / OBO (On-Behalf-Of) token exchange, per-tenant NV MSP rate limiting, OpenTelemetry distributed tracing, and human-in-the-loop confirmation cards for all write/provisioning tools.")
    add_bullet(doc, "Step 4 — Planview Agentic API & NV MSP Integration: ", "Connect PlanviewAdapter to Planview Cloud REST/OData & Admin SCIM endpoints using client credentials stored in Azure Key Vault. Enable live portfolio health, budget variance (redos), global resource capacity lookups, and automated NV MSP user creation.")
    add_bullet(doc, "Step 5 — Salesforce & OutSystems Connector Rollout: ", "Register Salesforce Hosted MCP Server endpoints (preserving native Salesforce sharing rules and field-level security) and deploy the custom .NET 8 OutSystems MCP Bridge targeting OutSystems ODC REST APIs, Mentor generation workflows, and Agent Guardrails.")
    add_bullet(doc, "Step 6 — Enterprise Client Adoption & AI Evals: ", "Connect Microsoft Copilot Studio / Teams, internal sales/pre-sales portals, and IDE clients (Cursor / VS Code) to the single /mcp endpoint. Run continuous Foundry evaluation pipelines monitoring groundedness, latency, and conversion accuracy.")

    add_sub_heading(doc, "5.2 Executive Demo Walkthrough Script (Using the Delivered .NET 8 Blazor App)")
    add_body(doc, "Use this 8-minute live demo flow when presenting to the CTIO and management:")
    add_bullet(doc, "Minute 0–2 (Planview Advisory Live): ", "Open the one-page Blazor app, select the preset 'Enterprise Global Portfolio & CTO/CEO Visibility', click Run Advisory Analysis, and walk through the Tier 3 Enterprise recommendation, matched Planview products (Portfolios, Viz, Hub, Anvi AI, Planview.Me), discovery pricing range, Lifecycle bar, and 4-pillar Customer Fit Scorecard.")
    add_bullet(doc, "Minute 2–4 (Advisory → Agentic API Switch): ", "Click 'Execute NV MSP User Provisioning' and 'Fetch Live Executive Portfolio Snapshot' to show how the exact same advisor transitions from read-only recommendation to live API-driven NV MSP action.")
    add_bullet(doc, "Minute 4–6 (One MCP Front-Door — Salesforce & OutSystems): ", "Switch to the MCP Inspector & 3-Connector Playground tab. Invoke salesforce_sync_deal_to_planview and outsystems_generate_sdlc_blueprint live, displaying the raw JSON-RPC 2.0 MCP payloads proving any MCP client can invoke all three practices.")
    add_bullet(doc, "Minute 6–8 (Knowledge Base Pipeline & Architecture Blueprint): ", "Open the Knowledge Base tab, run the live 5-Stage KB Ingestion Pipeline simulation, search Planview Anvi / FLEX licensing with citations, and finish on the Architecture Blueprint tab displaying the Draw.io diagrams and downloadable Word proposal.")

    add_sub_heading(doc, "5.3 Key Architectural Risks & Mitigations")
    add_styled_table(
        doc,
        ["Risk Area", "Impact", "Concrete Architectural Mitigation"],
        [
            ["Stale Pricing or Hallucinated Licensing Claims", "High", "Strict RAG grounding in Azure AI Search with mandatory sourceUrl citations, weekly delta syncs, and SME approval gate before KB promotion."],
            ["Unauthorized API Mutations (NV MSP / Salesforce)", "High", "Clear separation of Read (Advisory) vs Write (Agentic) MCP tools; Entra ID RBAC + mandatory Human-in-the-Loop approval for write actions."],
            ["OutSystems Native MCP Server Maturity", "Medium", "OutSystems uses third-party Forge MCP components; our custom .NET 8 MCP Adapter insulates clients behind stable enterprise REST/ODC APIs."],
            ["LLM Cost & Latency Spikes", "Medium", "Model routing in Azure AI Foundry (gpt-4.1-mini for intake/routing, gpt-4.1 for executive synthesis), delta-only re-embedding, and semantic caching."],
            ["Multi-Tenant Data Isolation (NV MSP)", "High", "Tenant-scoped partition keys in Azure AI Search, per-tenant Key Vault secrets, and zero cross-tenant context retention."]
        ],
        col_widths=[1.7, 0.75, 4.35],
        header_bg="9A3412"
    )

    doc.add_page_break()

    # ================= SECTION 6: TIME TO FINISH & RESOURCES REQUIRED =================
    add_section_heading(doc, "6.", "Time to Finish & Resources Required")
    add_sub_heading(doc, "6.1 Phased Delivery Timeline (18-Week Full Multi-Connector Program)")
    add_body(
        doc,
        "The program is structured in value-releasing increments so leadership obtains a production-grade Planview Advisory Agent within the first 6 weeks, followed by Agentic Planview/NV MSP APIs and expansion to Salesforce and OutSystems."
    )
    add_styled_table(
        doc,
        ["Phase", "Duration", "Key Deliverables", "Business Exit Criteria"],
        [
            [
                "Phase 0: Ideation, KB & Working Demo",
                "Completed\n(Delivered Now)",
                "Planview Public KB JSON, 4 Draw.io Diagrams, Word Proposal, Pitch Deck & Working .NET 8 Blazor + MCP Monolith.",
                "CTIO & Practice Director sign-off on architecture & budget."
            ],
            [
                "Phase 1: Planview Advisory MVP (Production)",
                "Weeks 1 – 6\n(6 Weeks)",
                "Azure AI Foundry + Foundry IQ deployment, automated Planview KB pipeline, Entra ID SSO, Tier 1/2/3 Advisor & Fit Scorecard in production.",
                "Pre-sales & customers generate grounded Planview quotes with ≥95% citation accuracy."
            ],
            [
                "Phase 2: Planview Agentic APIs & NV MSP",
                "Weeks 7 – 10\n(4 Weeks)",
                "Live Planview Cloud REST/OData integration, NV MSP automated user creation (SCIM), live budget/redo & resource capacity tools, approval gates.",
                "End-to-end automated NV MSP user onboarding & live C-suite portfolio briefings."
            ],
            [
                "Phase 3: Salesforce Connector (Advisory + Automation)",
                "Weeks 11 – 14\n(4 Weeks)",
                "Salesforce KB partition, federation with Salesforce Hosted MCP Servers (GA), Opportunity/Case Flow automation, Deal-to-Planview auto-provisioning.",
                "Automated CRM workflow execution & zero-touch Closed-Won project handoff."
            ],
            [
                "Phase 4: OutSystems AI SDLC Connector & Scale",
                "Weeks 15 – 18\n(4 Weeks)",
                "Custom .NET 8 OutSystems MCP Bridge, AI SDLC spec/entity/test generator, Mentor/Context Graph guardrails, Teams/Copilot rollout & FinOps telemetry.",
                "All 3 enterprise practices live behind 1 governed MCP Front-Door."
            ]
        ],
        col_widths=[1.45, 0.95, 2.5, 1.9],
        header_bg="0F172A"
    )

    add_sub_heading(doc, "6.2 Resource & Team Composition Plan")
    add_styled_table(
        doc,
        ["Role", "Allocation", "Primary Phases", "Core Responsibilities"],
        [
            ["Solution Architect (Lead)", "0.5 – 1.0 FTE", "Phases 0 – 4", "Architecture governance, CTIO/stakeholder alignment, MCP contract design, security & connector standards."],
            ["Senior .NET 8 / MCP Engineer", "1.0 FTE", "Phases 1 – 4", "MCP Front-Door (.NET 8), Blazor UI, Connector Orchestrator, Entra ID auth, telemetry & API adapters."],
            ["Azure AI / RAG Engineer", "1.0 FTE", "Phases 1 – 4", "Azure AI Foundry Agent Service, Foundry IQ (Azure AI Search) hybrid indexing, chunking, embeddings & evals."],
            ["Planview Functional SME / Admin", "0.5 FTE", "Phases 1 – 2", "Curate licensing/tier rules, validate pricing discovery, configure Planview REST/OData & NV MSP SCIM scopes."],
            ["Salesforce Technical Specialist", "0.5 FTE", "Phase 3", "Configure Salesforce Hosted MCP Servers, Flow/Apex actions, sharing rules & Deal-to-Planview mappings."],
            ["OutSystems Architect / AI SDLC Lead", "0.5 FTE", "Phase 4", "Define ODC AI SDLC templates, Mentor/Context Graph integrations, guardrail policies & DevOps hooks."],
            ["Cloud DevOps & QA/AI Eval Engineer", "0.5 FTE", "Phases 1 – 4", "Azure Bicep IaC, CI/CD pipelines, Key Vault/Private Link security, automated xUnit & AI groundedness tests."]
        ],
        col_widths=[1.65, 0.85, 1.05, 3.25],
        header_bg="1E3A8A"
    )

    add_sub_heading(doc, "6.3 Indicative Azure Cloud Infrastructure & Run-Rate Estimate")
    add_styled_table(
        doc,
        ["Azure Service Component", "Demo / Pilot Tier (Monthly)", "Production Enterprise Tier (Monthly)", "Notes"],
        [
            ["Azure AI Foundry Models (gpt-4.1, gpt-4.1-mini, text-embedding-3-large)", "$120 – $300", "$650 – $1,800", "Pay-as-you-go token consumption; model routing keeps cost low."],
            ["Azure AI Search (Foundry IQ + Semantic Ranker)", "$75 (Basic)", "$250 – $550 (Standard S1)", "Hybrid HNSW vector + BM25 + L2 Semantic Reranker across 3 KBs."],
            ["Azure Container Apps / App Service (.NET 8 MCP + Blazor)", "$60 – $120", "$220 – $480 (Auto-scale, HA)", "Runs unified MCP Front-Door, Blazor SPA & ingestion worker."],
            ["Storage, Key Vault, Cosmos DB (Audit/Sessions) & App Insights", "$45 – $90", "$180 – $370", "Raw KB snapshots, OpenTelemetry traces, NV MSP audit history."],
            ["Total Estimated Azure Cloud Run-Rate", "$300 – $585 / mo", "$1,300 – $3,200 / mo", "Excludes customer's Planview, Salesforce & OutSystems SaaS licenses."]
        ],
        col_widths=[2.1, 1.25, 1.45, 2.0],
        header_bg="047857"
    )

    add_sub_heading(doc, "6.4 Verified Public References")
    for src in kb["metadata"]["sources"]:
        add_bullet(doc, f"{src['title']}: ", src["url"])

    out_path = DOCS_DIR / "Solution-Proposal-Enterprise-MCP-Agentic-Advisor.docx"
    doc.save(str(out_path))
    print(f"Generated Word Solution Proposal: {out_path} ({out_path.stat().st_size:,} bytes)")


if __name__ == "__main__":
    build_proposal()
