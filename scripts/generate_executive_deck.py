#!/usr/bin/env python3
"""
Generates an executive 10-slide management pitch deck (.pptx) complementing the
Word Solution Proposal, Draw.io diagrams, and working .NET 8 Blazor MCP Demo.
"""

from pathlib import Path
from pptx import Presentation
from pptx.util import Inches, Pt
from pptx.dml.color import RGBColor
from pptx.enum.text import PP_ALIGN
from pptx.enum.shapes import MSO_SHAPE

ROOT = Path(__file__).resolve().parent.parent
DOCS_DIR = ROOT / "docs"
RENDERED_DIR = ROOT / "diagrams" / "rendered"
DOCS_DIR.mkdir(parents=True, exist_ok=True)

NAVY = RGBColor(0x0F, 0x17, 0x2A)
DARK_BLUE = RGBColor(0x1E, 0x3A, 0x8A)
BLUE = RGBColor(0x25, 0x63, 0xEB)
TEAL = RGBColor(0x05, 0x96, 0x69)
PURPLE = RGBColor(0x7C, 0x3A, 0xED)
ORANGE = RGBColor(0xEA, 0x58, 0x0C)
SLATE = RGBColor(0x33, 0x41, 0x55)
LIGHT_BG = RGBColor(0xF8, 0xFA, 0xFC)
WHITE = RGBColor(0xFF, 0xFF, 0xFF)
SOFT_BLUE = RGBColor(0xEF, 0xF6, 0xFF)


def put_run(paragraph, text, size, color, bold=False):
    run = paragraph.add_run()
    run.text = text
    run.font.size = Pt(size)
    run.font.bold = bold
    run.font.color.rgb = color
    return run


def add_bg(slide, color):
    fill = slide.background.fill
    fill.solid()
    fill.fore_color.rgb = color


def add_header(slide, tag, title, slide_num):
    bar = slide.shapes.add_shape(MSO_SHAPE.RECTANGLE, Inches(0), Inches(0), Inches(13.333), Inches(1.05))
    bar.fill.solid()
    bar.fill.fore_color.rgb = NAVY
    bar.line.fill.background()

    tb = slide.shapes.add_textbox(Inches(0.55), Inches(0.12), Inches(11.2), Inches(0.85))
    tf = tb.text_frame
    tf.word_wrap = True
    put_run(tf.paragraphs[0], tag.upper(), 10, RGBColor(0x60, 0xA5, 0xFA), bold=True)
    put_run(tf.add_paragraph(), title, 22, WHITE, bold=True)

    nb = slide.shapes.add_textbox(Inches(12.2), Inches(0.32), Inches(0.8), Inches(0.4))
    np = nb.text_frame.paragraphs[0]
    np.alignment = PP_ALIGN.RIGHT
    put_run(np, f"{slide_num} / 10", 11, RGBColor(0x94, 0xA3, 0xB8), bold=True)


def add_card(slide, left, top, width, height, title, bullets, accent=BLUE, bg=WHITE):
    shape = slide.shapes.add_shape(MSO_SHAPE.ROUNDED_RECTANGLE, Inches(left), Inches(top), Inches(width), Inches(height))
    shape.fill.solid()
    shape.fill.fore_color.rgb = bg
    shape.line.color.rgb = RGBColor(0xCB, 0xD5, 0xE1)
    shape.line.width = Pt(1)

    strip = slide.shapes.add_shape(MSO_SHAPE.RECTANGLE, Inches(left), Inches(top), Inches(width), Inches(0.08))
    strip.fill.solid()
    strip.fill.fore_color.rgb = accent
    strip.line.fill.background()

    tb = slide.shapes.add_textbox(Inches(left + 0.18), Inches(top + 0.16), Inches(width - 0.36), Inches(height - 0.24))
    tf = tb.text_frame
    tf.word_wrap = True
    put_run(tf.paragraphs[0], title, 14, NAVY, bold=True)

    for b in bullets:
        pb = tf.add_paragraph()
        pb.space_before = Pt(5)
        put_run(pb, f"• {b}", 11.5, SLATE)


def build_deck():
    prs = Presentation()
    prs.slide_width = Inches(13.333)
    prs.slide_height = Inches(7.5)
    blank = prs.slide_layouts[6]

    # SLIDE 1: Cover
    s1 = prs.slides.add_slide(blank)
    add_bg(s1, NAVY)
    accent = s1.shapes.add_shape(MSO_SHAPE.RECTANGLE, Inches(0), Inches(0), Inches(0.28), Inches(7.5))
    accent.fill.solid()
    accent.fill.fore_color.rgb = BLUE
    accent.line.fill.background()

    tb = s1.shapes.add_textbox(Inches(0.9), Inches(1.4), Inches(11.5), Inches(4.8))
    tf = tb.text_frame
    tf.word_wrap = True
    put_run(tf.paragraphs[0], "EXECUTIVE SOLUTION PROPOSAL  •  CTIO & LEADERSHIP BRIEFING", 13, RGBColor(0x60, 0xA5, 0xFA), bold=True)

    p1 = tf.add_paragraph()
    p1.space_before = Pt(14)
    put_run(p1, "Enterprise MCP Agentic Advisory\n& Automation Platform", 40, WHITE, bold=True)

    p2 = tf.add_paragraph()
    p2.space_before = Pt(16)
    put_run(p2, "Microsoft Azure AI Foundry  |  Foundry IQ (Azure AI Search)  |  Model Context Protocol (MCP)  |  .NET 8 Blazor", 16, RGBColor(0xCB, 0xD5, 0xE1))

    p3 = tf.add_paragraph()
    p3.space_before = Pt(28)
    put_run(p3, "Flagship Launch: Planview Product & Licensing Advisor (Advisory → Agentic APIs & NV MSP)\nUnified Enterprise Scale: Salesforce Automation & OutSystems AI SDLC Connectors", 14, RGBColor(0x93, 0xC5, 0xFD))

    # SLIDE 2: Executive Mandate
    s2 = prs.slides.add_slide(blank)
    add_bg(s2, LIGHT_BG)
    add_header(s2, "Executive Context", "Why Build a Unified MCP Agentic Advisory Platform?", 2)
    add_card(s2, 0.55, 1.35, 3.85, 5.5, "The Customer Challenge", [
        "New & existing Planview customers face 9+ products & role/volume licensing models (FLEX, Hub flows, Viz volume, Anvi AAUs).",
        "Manual discovery takes weeks before identifying the right Tier (Basic / Advanced / Enterprise).",
        "Executives (CTO / CEO) demand unified visibility into portfolios, global resources, budgets & redos."
    ], accent=ORANGE)
    add_card(s2, 4.74, 1.35, 3.85, 5.5, "The Architectural Opportunity", [
        "Avoid building 3 siloed chatbots across Planview, Salesforce & OutSystems.",
        "Build ONE standards-based MCP Front-Door in .NET 8 that any client (Blazor, Copilot, Teams, IDEs) can call.",
        "Ground every advisory response in Microsoft Azure AI Search + Foundry models with verifiable citations."
    ], accent=BLUE)
    add_card(s2, 8.93, 1.35, 3.85, 5.5, "Advisory → Agentic Progression", [
        "Phase 1 (Today's Demo): Grounded Advisory Agent recommending products, tiers, discovery pricing & NV Fit Score.",
        "Phase 2 (API-Driven): Autonomous NV MSP user creation, live portfolio budget queries, Salesforce Flows & OutSystems AI SDLC.",
        "Immediate management demo built & running in .NET 8 Blazor."
    ], accent=TEAL)

    # SLIDE 3: Planview Director Discovery Framework
    s3 = prs.slides.add_slide(blank)
    add_bg(s3, LIGHT_BG)
    add_header(s3, "Planview Practice Insights", "Translating Director Discovery Insights into AI Logic", 3)
    add_card(s3, 0.55, 1.35, 6.0, 2.6, "Core Value Lifecycle Mapped in Advisor", [
        "PLANNING: Strategic priorities, OKRs, property/portfolio alignment & annual budgets.",
        "EXECUTION: Milestone workspaces (ProjectPlace), Agile/Kanban (AgilePlace) & AdaptiveWork.",
        "RESOURCES: Global resource visibility, capacity staffing, project financials & redos.",
        "OUTCOME: CTO & CEO executive visibility via Planview.Me dashboards, Viz Flow ROI & Anvi AI."
    ], accent=BLUE)
    add_card(s3, 6.78, 1.35, 6.0, 2.6, "Customer Qualification ('Which Customer Gives Best Value')", [
        "CAPABILITY (25%): Portfolio complexity, PMO maturity & integration readiness.",
        "ATTENTION (25%): CTO/CEO executive sponsorship & dashboard visibility urgency.",
        "FOCUS (25%): Alignment across Planning → Execution → Resources → Outcome.",
        "NV AI AGENT (25%): Readiness for Planview Anvi AI, MCP Agentic APIs & NV MSP user creation."
    ], accent=PURPLE)
    add_card(s3, 0.55, 4.2, 3.85, 2.7, "Tier 1 — Basic ($15K–$55K/yr)", [
        "10–50 users, departmental PMOs.",
        "ProjectPlace & AgilePlace.",
        "Gantt milestones, Kanban boards, simple per-user licensing & standard NV MSP setup."
    ], accent=BLUE, bg=SOFT_BLUE)
    add_card(s3, 4.74, 4.2, 3.85, 2.7, "Tier 2 — Advanced ($60K–$220K/yr)", [
        "50–150 users, IT PMOs & PSA teams.",
        "AdaptiveWork, PPM Pro, Planview.Me, Hub.",
        "Global capacity planning, project financials, budgets/redos & automated NV MSP roles."
    ], accent=TEAL, bg=WHITE)
    add_card(s3, 8.93, 4.2, 3.85, 2.7, "Tier 3 — Enterprise ($250K–$1.2M+/yr)", [
        "100–5,000+ users, Global Enterprises.",
        "Portfolios (FLEX), Viz, Hub, Anvi AI.",
        "CTO/CEO strategic dashboards, what-if scenarios, Flow ROI & full NV AI Agent + NV MSP."
    ], accent=PURPLE, bg=WHITE)

    # SLIDE 4–7: Embedded Diagrams
    s4 = prs.slides.add_slide(blank)
    add_bg(s4, LIGHT_BG)
    add_header(s4, "High-Level Design (HLD)", "Unified MCP Front-Door with 3 Enterprise Connectors", 4)
    s4.shapes.add_picture(str(RENDERED_DIR / "01-High-Level-Architecture.png"), Inches(0.65), Inches(1.18), height=Inches(6.08))

    s5 = prs.slides.add_slide(blank)
    add_bg(s5, LIGHT_BG)
    add_header(s5, "Knowledge Base Architecture", "5-Stage Planview Public Knowledge Base Pipeline (Foundry IQ)", 5)
    s5.shapes.add_picture(str(RENDERED_DIR / "03-Knowledge-Base-Pipeline.png"), Inches(0.48), Inches(1.18), width=Inches(12.35))

    s6 = prs.slides.add_slide(blank)
    add_bg(s6, LIGHT_BG)
    add_header(s6, "Low-Level Design (LLD)", ".NET 8 Monolithic Blazor SPA + Embedded MCP JSON-RPC Server", 6)
    s6.shapes.add_picture(str(RENDERED_DIR / "02-Low-Level-Design.png"), Inches(0.65), Inches(1.18), height=Inches(6.08))

    s7 = prs.slides.add_slide(blank)
    add_bg(s7, LIGHT_BG)
    add_header(s7, "Evolution Roadmap", "From Advisory MVP to Autonomous Multi-Connector Execution", 7)
    s7.shapes.add_picture(str(RENDERED_DIR / "04-Advisory-to-Agentic-Journey.png"), Inches(0.65), Inches(1.18), height=Inches(6.08))

    # SLIDE 8: 3-Connector Synergy
    s8 = prs.slides.add_slide(blank)
    add_bg(s8, LIGHT_BG)
    add_header(s8, "Multi-Practice Reuse", "One MCP Front-Door Powering Planview, Salesforce & OutSystems", 8)
    add_card(s8, 0.55, 1.35, 3.85, 5.5, "1. Planview Connector", [
        "Discovery & Tier 1/2/3 Licensing Advisor grounded in verified public Planview catalog.",
        "Customer Fit Scorecard: Capability, Attention, Focus & NV AI Agent.",
        "Agentic APIs: NV MSP auto user creation (SCIM), live budgets/redos & global resource lookup.",
        "Complements Planview Anvi AI with cross-enterprise orchestration."
    ], accent=ORANGE)
    add_card(s8, 4.74, 1.35, 3.85, 5.5, "2. Salesforce Connector", [
        "CRM Cloud & Agentforce edition advisory and automation ROI discovery.",
        "Federates directly with Salesforce Hosted MCP Servers (GA) preserving native permissions.",
        "Executes autonomous Lead, Opportunity & Case Flows.",
        "Cross-Connector Magic: Closed-Won Deal automatically creates a Planview Project."
    ], accent=BLUE)
    add_card(s8, 8.93, 1.35, 3.85, 5.5, "3. OutSystems Connector (AI SDLC)", [
        "Assesses ODC/O11 readiness & AI SDLC maturity via custom .NET 8 MCP bridge.",
        "Generates OutSystems App Specs (Entities, Screens, Server Actions, Tests) aligned with Mentor.",
        "Runs Enterprise Context Graph & Agent Guardrails compliance audits before deployment.",
        "Accelerates governed low-code delivery across enterprise squads."
    ], accent=RGBColor(0xDC, 0x26, 0x26))

    # SLIDE 9: Timeline & Resource Plan
    s9 = prs.slides.add_slide(blank)
    add_bg(s9, LIGHT_BG)
    add_header(s9, "Delivery Plan", "18-Week Phased Roadmap, Team Allocation & Azure Estimate", 9)
    add_card(s9, 0.55, 1.35, 6.0, 5.5, "Phased Execution Schedule", [
        "Phase 0 (Completed Now): Public KB, 4 Draw.io Diagrams, Word Proposal & Working .NET 8 Blazor + MCP Demo.",
        "Phase 1 (Weeks 1–6): Production Planview Advisory MVP on Azure AI Foundry + Foundry IQ + Entra ID.",
        "Phase 2 (Weeks 7–10): Planview Agentic APIs, Live Portfolio Budgets/Resources & NV MSP User Provisioning.",
        "Phase 3 (Weeks 11–14): Salesforce Advisory + Hosted MCP Server Flow Automation + Deal-to-Planview Sync.",
        "Phase 4 (Weeks 15–18): OutSystems AI SDLC MCP Bridge, Guardrails, Teams/Copilot Rollout & FinOps."
    ], accent=DARK_BLUE)
    add_card(s9, 6.78, 1.35, 6.0, 5.5, "Core Team & Cloud Budget", [
        "Solution Architect (Lead): 0.5–1.0 FTE across Phases 0–4.",
        "Senior .NET 8 / MCP Engineer: 1.0 FTE (MCP Server, Blazor, Adapters).",
        "Azure AI / RAG Engineer: 1.0 FTE (Foundry, Azure AI Search, Evals).",
        "Practice SMEs (Planview, Salesforce, OutSystems): 0.5 FTE per phase.",
        "DevOps & AI QA Engineer: 0.5 FTE (Bicep IaC, Security, CI/CD).",
        "Azure Cloud Run-Rate: ~$300–$585/mo Pilot  |  ~$1.3K–$3.2K/mo Prod."
    ], accent=TEAL)

    # SLIDE 10: Live Demo & Next Steps
    s10 = prs.slides.add_slide(blank)
    add_bg(s10, NAVY)
    add_header(s10, "Live Demonstration & Decision Ask", "Ready to Demo Now — Next Steps for CTIO Approval", 10)
    add_card(s10, 0.55, 1.45, 6.0, 5.2, "What We Are Demonstrating Live Today (.NET 8)", [
        "Interactive Planview Licensing & Tier Advisor (New & Existing Customers).",
        "Live 4-Pillar NV Fit Scorecard (Capability, Attention, Focus, NV AI Agent).",
        "Advisory → Agentic Switch: NV MSP User Provisioning & Portfolio Snapshot.",
        "Real Embedded MCP JSON-RPC 2.0 Server (/mcp) with Live Inspector across Planview, Salesforce & OutSystems.",
        "Interactive 5-Stage Knowledge Base Ingestion Pipeline & Grounded Search."
    ], accent=BLUE)
    add_card(s10, 6.78, 1.45, 6.0, 5.2, "Immediate CTIO Decisions Requested", [
        "Approve Phase 1 (6-Week Planview Advisory MVP) Azure Subscription & Foundry Quota.",
        "Assign Planview Practice SME & NV MSP Admin for Phase 1–2 API credentials.",
        "Endorse Unified .NET 8 MCP Front-Door as the enterprise standard across Planview, Salesforce & OutSystems.",
        "Schedule Pilot Customer Showcase using the delivered .NET 8 Blazor demo."
    ], accent=TEAL)

    out_path = DOCS_DIR / "Executive-Presentation-Enterprise-MCP-Advisor.pptx"
    prs.save(str(out_path))
    print(f"Generated Executive Deck: {out_path} ({out_path.stat().st_size:,} bytes)")


if __name__ == "__main__":
    build_deck()
