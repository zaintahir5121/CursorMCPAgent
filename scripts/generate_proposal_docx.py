#!/usr/bin/env python3
"""
Generates a concise, executive-ready Word Solution Proposal (.docx) aligned to the
governed flow:
  Client Agent (GitHub Copilot / Custom Agent / AMA Chatbot)
  -> Central MCP Agent (.NET 8 + Microsoft Azure AI Foundry)
  -> Public Listing Knowledge Base (Foundry IQ / Azure AI Search)
  -> Govern & Build -> Validate -> Send for Approval -> Approved -> Publish to VM / Agent

Includes embedded high-res Draw.io diagrams (with Azure, Foundry, Model, MCP, .NET 8,
GitHub Copilot, Planview, Salesforce, OutSystems & Azure VM service logos).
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
DOCS_DIR.mkdir(parents=True, exist_ok=True)

NAVY = RGBColor(0x0F, 0x17, 0x2A)
BLUE = RGBColor(0x1D, 0x4E, 0xD8)
SLATE = RGBColor(0x33, 0x41, 0x55)
MUTED = RGBColor(0x64, 0x74, 0x8B)
WHITE = RGBColor(0xFF, 0xFF, 0xFF)


def set_cell_bg(cell, hex_color: str):
    shading = parse_xml(f'<w:shd {nsdecls("w")} w:fill="{hex_color}"/>')
    cell._tc.get_or_add_tcPr().append(shading)


def set_cell_margins(cell, top=65, bottom=65, left=95, right=95):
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
    tbl.columns[0].width = Inches(6.6)
    cell = tbl.cell(0, 0)
    cell.width = Inches(6.6)
    set_cell_bg(cell, bg_hex)
    set_cell_margins(cell, top=100, bottom=100, left=160, right=140)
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
    p.paragraph_format.space_after = Pt(2)
    r_title = p.add_run(title)
    r_title.bold = True
    r_title.font.size = Pt(10)
    r_title.font.color.rgb = NAVY
    p2 = cell.add_paragraph()
    p2.paragraph_format.space_before = Pt(0)
    p2.paragraph_format.space_after = Pt(0)
    r_body = p2.add_run(body)
    r_body.font.size = Pt(9.2)
    r_body.font.color.rgb = SLATE
    sp = doc.add_paragraph()
    sp.paragraph_format.space_before = Pt(0)
    sp.paragraph_format.space_after = Pt(3)


def add_styled_table(doc, headers, rows, col_widths=None, header_bg="0F172A"):
    tbl = doc.add_table(rows=1 + len(rows), cols=len(headers))
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    tbl.autofit = False
    set_table_borders(tbl)

    hdr_row = tbl.rows[0]
    hdr_row._tr.get_or_add_trPr().append(parse_xml(f'<w:tblHeader {nsdecls("w")}/>'))
    for i, h in enumerate(headers):
        cell = hdr_row.cells[i]
        if col_widths:
            cell.width = Inches(col_widths[i])
        set_cell_bg(cell, header_bg)
        set_cell_margins(cell, top=75, bottom=75, left=90, right=90)
        cell.vertical_alignment = WD_ALIGN_VERTICAL.CENTER
        p = cell.paragraphs[0]
        p.paragraph_format.space_before = Pt(0)
        p.paragraph_format.space_after = Pt(0)
        run = p.add_run(h)
        run.bold = True
        run.font.size = Pt(8.8)
        run.font.color.rgb = WHITE

    for r_idx, row_vals in enumerate(rows):
        row = tbl.rows[r_idx + 1]
        bg = "F8FAFC" if r_idx % 2 == 1 else "FFFFFF"
        for c_idx, val in enumerate(row_vals):
            cell = row.cells[c_idx]
            if col_widths:
                cell.width = Inches(col_widths[c_idx])
            set_cell_bg(cell, bg)
            set_cell_margins(cell, top=60, bottom=60, left=90, right=90)
            cell.vertical_alignment = WD_ALIGN_VERTICAL.TOP
            p = cell.paragraphs[0]
            p.paragraph_format.space_before = Pt(0)
            p.paragraph_format.space_after = Pt(0)
            run = p.add_run(str(val))
            run.font.size = Pt(8.6)
            run.font.color.rgb = NAVY if c_idx == 0 else SLATE
            if c_idx == 0:
                run.bold = True

    sp = doc.add_paragraph()
    sp.paragraph_format.space_before = Pt(0)
    sp.paragraph_format.space_after = Pt(4)


def add_section_heading(doc, number_str: str, title: str):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(12)
    p.paragraph_format.space_after = Pt(5)
    p.paragraph_format.keep_with_next = True
    pPr = p._p.get_or_add_pPr()
    pPr.append(parse_xml(
        f'<w:pBdr {nsdecls("w")}><w:bottom w:val="single" w:sz="12" w:space="3" w:color="1D4ED8"/></w:pBdr>'
    ))
    r1 = p.add_run(f"{number_str}  ")
    r1.bold = True
    r1.font.size = Pt(14)
    r1.font.color.rgb = BLUE
    r2 = p.add_run(title)
    r2.bold = True
    r2.font.size = Pt(14)
    r2.font.color.rgb = NAVY


def add_sub_heading(doc, title: str):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(8)
    p.paragraph_format.space_after = Pt(3)
    p.paragraph_format.keep_with_next = True
    r = p.add_run(title)
    r.bold = True
    r.font.size = Pt(11)
    r.font.color.rgb = BLUE


def add_body(doc, text: str, bold_prefix: str = ""):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(0)
    p.paragraph_format.space_after = Pt(4)
    p.paragraph_format.line_spacing = 1.13
    if bold_prefix:
        rb = p.add_run(bold_prefix)
        rb.bold = True
        rb.font.size = Pt(9.5)
        rb.font.color.rgb = NAVY
    r = p.add_run(text)
    r.font.size = Pt(9.5)
    r.font.color.rgb = SLATE


def add_bullet(doc, bold_prefix: str, text: str):
    p = doc.add_paragraph(style="List Bullet")
    p.paragraph_format.space_before = Pt(1)
    p.paragraph_format.space_after = Pt(2)
    p.paragraph_format.line_spacing = 1.1
    if bold_prefix:
        rb = p.add_run(bold_prefix)
        rb.bold = True
        rb.font.size = Pt(9.3)
        rb.font.color.rgb = NAVY
    r = p.add_run(text)
    r.font.size = Pt(9.3)
    r.font.color.rgb = SLATE


def add_diagram(doc, png_filename: str, caption: str, drawio_ref: str):
    img_path = RENDERED_DIR / png_filename
    if img_path.exists():
        p = doc.add_paragraph()
        p.alignment = WD_ALIGN_PARAGRAPH.CENTER
        p.paragraph_format.space_before = Pt(4)
        p.paragraph_format.space_after = Pt(2)
        p.paragraph_format.keep_with_next = True
        p.add_run().add_picture(str(img_path), width=Inches(6.6))

        cap = doc.add_paragraph()
        cap.alignment = WD_ALIGN_PARAGRAPH.CENTER
        cap.paragraph_format.space_before = Pt(0)
        cap.paragraph_format.space_after = Pt(6)
        rc = cap.add_run(f"{caption}  |  Editable Draw.io: diagrams/{drawio_ref}")
        rc.italic = True
        rc.font.size = Pt(8.2)
        rc.font.color.rgb = MUTED


def build_proposal():
    kb = json.loads(KB_PATH.read_text(encoding="utf-8"))
    doc = Document()

    for sec in doc.sections:
        sec.top_margin = Inches(0.65)
        sec.bottom_margin = Inches(0.65)
        sec.left_margin = Inches(0.8)
        sec.right_margin = Inches(0.8)
        sec.different_first_page_header_footer = True

        hdr = sec.header.paragraphs[0]
        hdr.alignment = WD_ALIGN_PARAGRAPH.RIGHT
        rh = hdr.add_run("Enterprise Central MCP Agent & Planview AI Advisor  |  Solution Proposal (.NET 8 + Azure AI Foundry)")
        rh.font.size = Pt(8)
        rh.font.color.rgb = MUTED

        ftr = sec.footer.paragraphs[0]
        ftr.alignment = WD_ALIGN_PARAGRAPH.CENTER
        rf = ftr.add_run("Solution Architecture Proposal  |  Planview • Salesforce • OutSystems  |  Confidential")
        rf.font.size = Pt(8)
        rf.font.color.rgb = MUTED

    # ================= COVER PAGE =================
    banner = doc.add_table(rows=1, cols=1)
    banner.alignment = WD_TABLE_ALIGNMENT.CENTER
    banner.autofit = False
    banner.columns[0].width = Inches(6.9)
    bcell = banner.cell(0, 0)
    bcell.width = Inches(6.9)
    set_cell_bg(bcell, "0F172A")
    set_cell_margins(bcell, top=320, bottom=320, left=260, right=260)

    p_tag = bcell.paragraphs[0]
    p_tag.paragraph_format.space_after = Pt(8)
    r_tag = p_tag.add_run("SOLUTION ARCHITECTURE PROPOSAL  •  CTIO & EXECUTIVE LEADERSHIP")
    r_tag.bold = True
    r_tag.font.size = Pt(9.5)
    r_tag.font.color.rgb = RGBColor(0x60, 0xA5, 0xFA)

    p_title = bcell.add_paragraph()
    p_title.paragraph_format.space_after = Pt(8)
    r_title = p_title.add_run("Central MCP Agent & Planview AI Advisor")
    r_title.bold = True
    r_title.font.size = Pt(25)
    r_title.font.color.rgb = WHITE

    p_sub = bcell.add_paragraph()
    p_sub.paragraph_format.space_after = Pt(4)
    r_sub = p_sub.add_run(
        "Microsoft Azure AI Foundry (GPT-4.1)  •  Foundry IQ (Azure AI Search)  •  .NET 8 Blazor & MCP\n"
        "Client Agent -> Central MCP -> Public KB -> Govern & Build -> Validate -> Approve -> Publish to VM/Agent"
    )
    r_sub.font.size = Pt(10.5)
    r_sub.font.color.rgb = RGBColor(0xCB, 0xD5, 0xE1)

    sp = doc.add_paragraph()
    sp.paragraph_format.space_after = Pt(10)

    add_styled_table(
        doc,
        ["Proposal Attribute", "Specification"],
        [
            ["Primary Use Case", "Planview Ask-Me-Anything (AMA) Chatbot & Governed Solution Builder (Tiers 1–3, Licensing, NV MSP)"],
            ["Core Flow", "Client Agent (Copilot / Custom / Chat) -> Central MCP -> Public KB -> Govern & Build -> Validate -> Approval -> Publish to VM/Agent"],
            ["Technology Stack", "Microsoft .NET 8 (Blazor + ASP.NET Core MCP Server), Azure AI Foundry (GPT-4.1 & text-embedding-3-large), Foundry IQ (Azure AI Search)"],
            ["Enterprise Extensibility", "Priority #1: Planview  |  Connector #2: Salesforce (CRM MCP)  |  Connector #3: OutSystems (AI SDLC)"],
            ["Deliverables Included", "Concise Word Proposal (.docx), 4 Native Draw.io Diagrams (.drawio + PNGs with Service Logos), Live 1-Page .NET 8 Blazor Chatbot"],
            ["Estimated Delivery", "12 Weeks (3 Focused Phases from MVP Chatbot to Governed VM/Agent Publishing & Multi-Connector Scale)"]
        ],
        col_widths=[2.0, 4.9],
        header_bg="1E3A8A"
    )

    add_callout(
        doc,
        "Executive Takeaway",
        "Any client agent (GitHub Copilot, custom agent, or our simple 1-page Planview AMA Chatbot) connects to one Central MCP Agent in .NET 8 + Azure AI Foundry. "
        "It answers questions directly from a curated Knowledge Base built from public Planview listings, then runs a governed Build -> Validate -> Approval -> Publish pipeline before deploying to a live Azure VM or showcase agent."
    )

    doc.add_page_break()

    # ================= 1. INTRODUCTION =================
    add_section_heading(doc, "1.", "Introduction & Business Objective")
    add_body(
        doc,
        "Following our Planview leadership discovery session, our goal is to deliver a fast, governed AI advisory platform on Microsoft Azure AI Foundry and .NET 8. "
        "Instead of static sales decks or unmanaged bots, users get a simple one-page 'Ask Me Anything' Planview chatbot backed by public Planview listings, "
        "while architects and GitHub Copilot agents use the same Central MCP Agent to build, validate, approve, and publish customer solutions safely."
    )
    add_bullet(doc, "Simple Customer Experience: ", "One-page Planview AMA Chatbot answering product, tier (Tier 1 Basic / Tier 2 Advanced / Tier 3 Enterprise), pricing discovery, CTO/CEO visibility, resource, financial, and NV MSP questions directly from the KB.")
    add_bullet(doc, "Central MCP Architecture: ", "A single .NET 8 MCP JSON-RPC 2.0 hub serves GitHub Copilot Agents, custom agents, and the web chatbot with zero duplicate connectors.")
    add_bullet(doc, "Governed Build-to-Publish Lifecycle: ", "Every generated solution passes automated validation and human approval before publishing to a target Azure VM or live agent endpoint.")
    add_bullet(doc, "Reusable Enterprise Pattern: ", "Built Planview-first, then extended using the exact same Central MCP pattern to Salesforce (CRM automation) and OutSystems (AI SDLC).")

    # ================= 2. HIGH-LEVEL DESIGN (HLD) =================
    add_section_heading(doc, "2.", "High-Level Design (HLD)")
    add_body(
        doc,
        "The architecture enforces a clean 7-step chain from any Client Agent through the Central MCP Agent, Public Listing Knowledge Base, Governance/Validation, Human Approval, and Publishing to an Azure VM or target Agent."
    )
    add_diagram(
        doc,
        "01-High-Level-Architecture.png",
        "Figure 1 — High-Level Architecture with Azure, Foundry, GPT-4.1 Model, Search, GitHub Copilot, MCP, .NET 8, Planview & VM Service Logos",
        "01-High-Level-Architecture.drawio"
    )

    add_styled_table(
        doc,
        ["Step", "Component", "Primary Responsibility"],
        [
            ["1. Client Agent", "GitHub Copilot / Custom Agent / AMA Chatbot", "Captures user questions or build requests and calls Central MCP via JSON-RPC 2.0 or Blazor UI."],
            ["2. Central MCP Agent", ".NET 8 ASP.NET Core (/mcp) + Azure AI Foundry", "Routes requests, orchestrates GPT-4.1 reasoning, enforces RBAC/Entra ID and tool policies."],
            ["3. Knowledge Base", "Foundry IQ (Azure AI Search) + Public Sites", "Retrieves cited facts from public Planview listings (9 products, 3 tiers, licensing, NV MSP)."],
            ["4. Govern & Build", "Foundry GPT-4.1 + Governance Rules", "Builds tailored solution blueprints, tier sizing, or demo configs grounded in KB facts."],
            ["5. Validate", "Automated Policy & Guardrail Engine", "Verifies KB citations, Tier 1/2/3 accuracy, PII redaction, and schema validity."],
            ["6. Send for Approval", "Human-in-the-Loop Approval Gate", "Routes validated artifacts to Solution Architect / Manager; blocks publish until approved."],
            ["7. Publish", "Azure VM / Target Showcase Agent", "Deploys approved artifact or live demo endpoint to target VM or Agent for customer showcase."]
        ],
        col_widths=[1.3, 2.0, 3.6]
    )

    doc.add_page_break()

    # ================= 3. KNOWLEDGE BASE CONSTRUCTION =================
    add_section_heading(doc, "3.", "Knowledge Base Construction Flow (Public Planview Listings)")
    add_body(
        doc,
        "The Knowledge Base is constructed automatically from verified Planview public product and pricing pages plus director tiering rules, ensuring zero hallucinations and clickable citations."
    )
    add_diagram(
        doc,
        "03-Knowledge-Base-Pipeline.png",
        "Figure 2 — 5-Stage Public Listing Knowledge Base Construction & Foundry IQ Indexing Pipeline",
        "03-Knowledge-Base-Pipeline.drawio"
    )

    add_sub_heading(doc, "Indexed Planview Product Catalog & 3-Tier Matrix")
    tier_rows = []
    for t in kb["offeringTiers"]:
        tier_rows.append([
            t["name"],
            t["targetSegment"],
            ", ".join(t["recommendedProducts"]).replace("pv-", "").title(),
            t["estimatedAnnualInvestmentRange"]
        ])
    add_styled_table(
        doc,
        ["Offering Tier", "Target Customer", "Core Planview Products", "Discovery Range"],
        tier_rows,
        col_widths=[1.35, 2.0, 1.85, 1.7],
        header_bg="047857"
    )

    prod_rows = []
    for p in kb["products"]:
        prod_rows.append([
            p["name"],
            p["category"],
            ", ".join(f"T{x}" for x in p["recommendedTiers"]),
            p["licensingModel"][:105] + ("..." if len(p["licensingModel"]) > 105 else "")
        ])
    add_styled_table(
        doc,
        ["Planview Product", "Category", "Tiers", "Licensing / Discovery Unit"],
        prod_rows,
        col_widths=[1.4, 1.55, 0.7, 3.25]
    )

    doc.add_page_break()

    # ================= 4. LOW-LEVEL DESIGN (LLD) & GOVERN-TO-PUBLISH =================
    add_section_heading(doc, "4.", "Low-Level Design (LLD) & Govern-to-Publish Pipeline")
    add_body(
        doc,
        "Implemented as a single-project .NET 8 monolithic web app (`EnterpriseMcpAdvisor`) hosting the one-page Blazor AMA Chatbot, embedded Central MCP Server (`POST /mcp`), Hybrid KB service, and Govern -> Validate -> Approve -> Publish workflow engine."
    )
    add_diagram(
        doc,
        "02-Low-Level-Design.png",
        "Figure 3 — Low-Level Design (.NET 8 Blazor AMA Chatbot, Central MCP Server, Azure AI Foundry & Publish Targets)",
        "02-Low-Level-Design.drawio"
    )

    add_styled_table(
        doc,
        [".NET 8 Component", "File / Endpoint", "Role"],
        [
            ["1-Page AMA Chatbot", "Home.razor", "Clean Ask-Me-Anything Planview chat UI with quick prompts, KB citations & inline Build-to-Publish gate."],
            ["Central MCP Server", "POST /mcp (McpServerService)", "JSON-RPC 2.0 tools for Copilot & Custom Agents: planview_ask_kb, workflow_build/validate/approve/publish."],
            ["AMA Chat Service", "PlanviewChatService.cs", "Answers any Planview query directly from KB (uses Azure AI Foundry GPT-4.1 when configured; deterministic fallback)."],
            ["Public KB Service", "KnowledgeBaseService.cs", "Loads planview-public-kb.json, executes hybrid BM25 + keyword ranking & 5-stage ingestion hashing."],
            ["Delivery Workflow", "DeliveryWorkflowService.cs", "State machine: Built -> Validated -> PendingApproval -> Approved & Published to Azure VM / Agent URL."]
        ],
        col_widths=[1.5, 1.85, 3.55]
    )

    add_diagram(
        doc,
        "04-Govern-Validate-Approve-Publish-Flow.png",
        "Figure 4 — End-to-End Govern -> Validate -> Approval -> Publish Flow & Planview Value Lifecycle",
        "04-Govern-Validate-Approve-Publish-Flow.drawio"
    )

    doc.add_page_break()

    # ================= 5. IMPLEMENTATION WAY =================
    add_section_heading(doc, "5.", "Implementation Approach")
    add_styled_table(
        doc,
        ["Stage", "Implementation Steps", "Key Output"],
        [
            ["1. Knowledge Base", "Crawl approved Planview public URLs, normalize to JSON, embed with text-embedding-3-large, index in Azure AI Search (Foundry IQ).", "Zero-hallucination hybrid search index with clickable citations."],
            ["2. Central MCP + AMA Chat", "Deploy .NET 8 Blazor 1-page AMA Chatbot and embedded POST /mcp endpoint connected to Azure AI Foundry (GPT-4.1).", "Live Planview chatbot + GitHub Copilot MCP integration."],
            ["3. Govern, Validate & Approve", "Add automated policy/citation validator and Human-in-the-Loop Approval Gate with Entra ID RBAC & audit logging.", "No artifact can publish without passing validation + approval."],
            ["4. Publish & Scale", "Connect automated publish hook to Azure VM / Container Showcase & extend connectors to Salesforce and OutSystems.", "One-click approved publishing + 3-connector enterprise scale."]
        ],
        col_widths=[1.4, 3.2, 2.3],
        header_bg="1E3A8A"
    )

    # ================= 6. TIME TO FINISH =================
    add_section_heading(doc, "6.", "Time to Finish (12-Week Delivery Plan)")
    add_styled_table(
        doc,
        ["Phase", "Timeline", "Core Deliverables", "Exit Gate"],
        [
            ["Phase 1: KB & Live AMA Chatbot", "Weeks 1 – 4", "Azure AI Foundry & Search setup, Planview Public KB ingestion, .NET 8 1-page AMA Chatbot, Central MCP v1.", "CTIO demo live; >=95% citation accuracy."],
            ["Phase 2: Govern, Validate & Publish", "Weeks 5 – 8", "GitHub Copilot MCP registration, Automated Validator, Human Approval workflow, Azure VM / Agent publish pipeline.", "Approved artifacts auto-publish to showcase VM."],
            ["Phase 3: Agentic APIs & Scale", "Weeks 9 – 12", "Planview NV MSP SCIM user creation, Salesforce Hosted MCP & OutSystems AI SDLC connector integration, prod hardening.", "Production sign-off & multi-connector go-live."]
        ],
        col_widths=[1.5, 0.95, 2.65, 1.8],
        header_bg="047857"
    )

    # ================= 7. RESOURCES REQUIRED & COST =================
    add_section_heading(doc, "7.", "Resources Required & Azure Run-Rate")
    add_sub_heading(doc, "Delivery Team")
    add_styled_table(
        doc,
        ["Role", "Allocation", "Primary Ownership"],
        [
            ["Solution Architect (Lead)", "0.5 FTE", "MCP architecture, governance gates, Planview/Salesforce/OutSystems design & executive sign-off."],
            ["Senior .NET 8 & AI Engineer", "1.0 FTE", "Blazor AMA Chatbot, Central MCP Server (/mcp), Foundry SDK & Approval/Publish workflow."],
            ["Azure Data / DevOps Engineer", "0.5 FTE", "Azure AI Search (Foundry IQ) ingestion pipeline, Key Vault, Entra ID & Azure VM publish target."],
            ["Planview SME / QA", "0.25 FTE", "Validate Tier 1/2/3 licensing rules, golden Q&A evaluation set & approval testing."]
        ],
        col_widths=[1.8, 0.9, 4.2]
    )

    add_sub_heading(doc, "Estimated Monthly Azure Cloud Run-Rate (Production Pilot)")
    add_styled_table(
        doc,
        ["Azure Service", "SKU / Tier", "Est. Monthly (USD)"],
        [
            ["Azure AI Foundry (GPT-4.1 + Embeddings)", "Pay-per-token (~5K–10K chats/mo)", "$180 – $450"],
            ["Azure AI Search (Foundry IQ)", "Standard S1 + Semantic Ranker", "$250 – $350"],
            ["Azure App Service / Container Apps (.NET 8)", "P1v3 / Dedicated Workload", "$140 – $220"],
            ["Target Showcase Azure VM + Key Vault + Monitor", "B2ms / D2s_v5 + App Insights", "$95 – $180"],
            ["Total Estimated Monthly Run-Rate", "All-in Managed Azure Platform", "$665 – $1,200 / mo"]
        ],
        col_widths=[2.6, 2.4, 1.9],
        header_bg="0F172A"
    )

    out_path = DOCS_DIR / "Solution-Proposal-Enterprise-MCP-Agentic-Advisor.docx"
    doc.save(str(out_path))
    print(f"Generated concise Word Solution Proposal: {out_path}")


if __name__ == "__main__":
    build_proposal()
