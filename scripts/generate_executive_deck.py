#!/usr/bin/env python3
"""
Generates a concise 8-slide executive presentation (.pptx) aligned to the updated
Client Agent -> Central MCP Agent -> Public KB -> Govern & Build -> Validate ->
Approval -> Publish to VM/Agent architecture and embedded Draw.io diagrams with logos.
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
BLUE = RGBColor(0x25, 0x63, 0xEB)
TEAL = RGBColor(0x05, 0x96, 0x69)
PURPLE = RGBColor(0x7C, 0x3A, 0xED)
ORANGE = RGBColor(0xEA, 0x58, 0x0C)
SLATE = RGBColor(0x33, 0x41, 0x55)
LIGHT_BG = RGBColor(0xF8, 0xFA, 0xFC)
WHITE = RGBColor(0xFF, 0xFF, 0xFF)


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


def add_header(slide, tag, title, slide_num, total=8):
    bar = slide.shapes.add_shape(MSO_SHAPE.RECTANGLE, Inches(0), Inches(0), Inches(13.333), Inches(1.02))
    bar.fill.solid()
    bar.fill.fore_color.rgb = NAVY
    bar.line.fill.background()

    tb = slide.shapes.add_textbox(Inches(0.55), Inches(0.12), Inches(11.3), Inches(0.82))
    tf = tb.text_frame
    tf.word_wrap = True
    put_run(tf.paragraphs[0], tag.upper(), 10, RGBColor(0x60, 0xA5, 0xFA), bold=True)
    put_run(tf.add_paragraph(), title, 21, WHITE, bold=True)

    nb = slide.shapes.add_textbox(Inches(12.2), Inches(0.32), Inches(0.8), Inches(0.4))
    np = nb.text_frame.paragraphs[0]
    np.alignment = PP_ALIGN.RIGHT
    put_run(np, f"{slide_num} / {total}", 11, RGBColor(0x94, 0xA3, 0xB8), bold=True)


def add_card(slide, left, top, width, height, title, bullets, accent=BLUE):
    shape = slide.shapes.add_shape(MSO_SHAPE.ROUNDED_RECTANGLE, Inches(left), Inches(top), Inches(width), Inches(height))
    shape.fill.solid()
    shape.fill.fore_color.rgb = WHITE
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
        pb.space_before = Pt(6)
        put_run(pb, f"• {b}", 11.5, SLATE)


def add_diagram_slide(prs, blank, tag, title, png_name, num):
    s = prs.slides.add_slide(blank)
    add_bg(s, LIGHT_BG)
    add_header(s, tag, title, num)
    img = RENDERED_DIR / png_name
    if img.exists():
        s.shapes.add_picture(str(img), Inches(0.45), Inches(1.18), width=Inches(12.43))


def build_deck():
    prs = Presentation()
    prs.slide_width = Inches(13.333)
    prs.slide_height = Inches(7.5)
    blank = prs.slide_layouts[6]

    # 1. Cover
    s1 = prs.slides.add_slide(blank)
    add_bg(s1, NAVY)
    accent = s1.shapes.add_shape(MSO_SHAPE.RECTANGLE, Inches(0), Inches(0), Inches(0.26), Inches(7.5))
    accent.fill.solid()
    accent.fill.fore_color.rgb = BLUE
    accent.line.fill.background()

    tb = s1.shapes.add_textbox(Inches(0.9), Inches(1.35), Inches(11.6), Inches(5.0))
    tf = tb.text_frame
    tf.word_wrap = True
    put_run(tf.paragraphs[0], "EXECUTIVE SOLUTION PROPOSAL  •  CTIO BRIEFING", 13, RGBColor(0x60, 0xA5, 0xFA), bold=True)
    p1 = tf.add_paragraph()
    p1.space_before = Pt(14)
    put_run(p1, "Central MCP Agent &\nPlanview AI Advisor", 42, WHITE, bold=True)
    p2 = tf.add_paragraph()
    p2.space_before = Pt(16)
    put_run(p2, "Microsoft Azure AI Foundry (GPT-4.1)  •  Foundry IQ (Azure AI Search)  •  .NET 8 Blazor & MCP", 16, RGBColor(0xCB, 0xD5, 0xE1))
    p3 = tf.add_paragraph()
    p3.space_before = Pt(24)
    put_run(p3, "Client Agent (Copilot / Custom / AMA Chatbot) -> Central MCP -> Public KB -> Govern & Build -> Validate -> Approve -> Publish to VM/Agent", 14.5, RGBColor(0x93, 0xC5, 0xFD), bold=True)

    # 2. Executive Summary
    s2 = prs.slides.add_slide(blank)
    add_bg(s2, LIGHT_BG)
    add_header(s2, "Overview", "Solution Vision & Core Value", 2)
    add_card(s2, 0.5, 1.35, 3.9, 5.6, "Simple 1-Page AMA Chatbot", [
        "Ask Me Anything about Planview",
        "Grounded directly in public Planview listings",
        "Covers all 9 products, Tiers 1–3 & pricing",
        "Instant clickable Planview source citations",
        "Zero clutter — executive demo ready"
    ], BLUE)
    add_card(s2, 4.7, 1.35, 3.9, 5.6, "Central MCP + Governed Pipeline", [
        "Serves GitHub Copilot, Custom & Chat agents",
        "Built on .NET 8 + Azure AI Foundry (GPT-4.1)",
        "Builds tailored blueprints from KB facts",
        "Automated Validation + Human Approval Gate",
        "Publishes approved artifacts to Azure VM / Agent"
    ], TEAL)
    add_card(s2, 8.9, 1.35, 3.9, 5.6, "Enterprise Scale (3 Connectors)", [
        "Priority #1: Planview + NV MSP Provisioning",
        "Connector #2: Salesforce Hosted MCP & CRM",
        "Connector #3: OutSystems AI SDLC & Mentor",
        "Planning -> Execution -> Resources -> Outcome",
        "12-week delivery | $665–$1.2K/mo Azure pilot"
    ], PURPLE)

    # 3-6. Embedded Draw.io Diagrams (with Service Logos)
    add_diagram_slide(prs, blank, "High-Level Design", "Client Agent -> Central MCP -> Public KB -> Govern, Validate, Approve & Publish", "01-High-Level-Architecture.png", 3)
    add_diagram_slide(prs, blank, "Knowledge Base", "5-Stage Public Listing Knowledge Base Pipeline (Planview -> Foundry IQ)", "03-Knowledge-Base-Pipeline.png", 4)
    add_diagram_slide(prs, blank, "Low-Level Design", ".NET 8 Blazor AMA Chatbot, Central MCP Server & Azure Cloud Layer", "02-Low-Level-Design.png", 5)
    add_diagram_slide(prs, blank, "Governance & Tiers", "Govern -> Validate -> Approval -> Publish Flow & Planview 3-Tier Matrix", "04-Govern-Validate-Approve-Publish-Flow.png", 6)

    # 7. Roadmap & Resources
    s7 = prs.slides.add_slide(blank)
    add_bg(s7, LIGHT_BG)
    add_header(s7, "Execution Plan", "12-Week Delivery Schedule & Resource Plan", 7)
    add_card(s7, 0.5, 1.35, 6.0, 5.6, "Phased 12-Week Delivery", [
        "Phase 1 (Weeks 1–4): Azure AI Search Public KB + .NET 8 1-Page AMA Chatbot + Central MCP v1",
        "Phase 2 (Weeks 5–8): GitHub Copilot MCP + Automated Validator + Human Approval + Azure VM Publishing",
        "Phase 3 (Weeks 9–12): Planview NV MSP SCIM APIs + Salesforce & OutSystems MCP Connectors",
        "Exit Gate: >=95% KB citation accuracy & 100% approval-gated publishing"
    ], BLUE)
    add_card(s7, 6.8, 1.35, 6.0, 5.6, "Team & Monthly Azure Run-Rate", [
        "Core Team: 2.25 FTE (0.5 Architect, 1.0 .NET 8/AI Dev, 0.5 Azure DevOps, 0.25 Planview SME)",
        "Azure AI Foundry (GPT-4.1 + Embeddings): $180 – $450/mo",
        "Azure AI Search (Foundry IQ S1): $250 – $350/mo",
        "App Service (.NET 8) + Showcase VM + Key Vault: $235 – $400/mo",
        "Total Production Pilot Run-Rate: $665 – $1,200 / month"
    ], ORANGE)

    # 8. Live Demo Call to Action
    s8 = prs.slides.add_slide(blank)
    add_bg(s8, NAVY)
    tb8 = s8.shapes.add_textbox(Inches(0.9), Inches(1.8), Inches(11.5), Inches(4.0))
    tf8 = tb8.text_frame
    tf8.word_wrap = True
    put_run(tf8.paragraphs[0], "LIVE DEMONSTRATION", 14, RGBColor(0x60, 0xA5, 0xFA), bold=True)
    p = tf8.add_paragraph()
    p.space_before = Pt(14)
    put_run(p, "One-Page .NET 8 Planview AMA Chatbot\n& Live Govern -> Validate -> Approve -> Publish Flow", 34, WHITE, bold=True)
    p2 = tf8.add_paragraph()
    p2.space_before = Pt(18)
    put_run(p2, "Ask anything about Planview  •  Inspect cited KB answers  •  Build, Validate, Approve & Publish to VM/Agent live", 16, RGBColor(0xCB, 0xD5, 0xE1))

    out = DOCS_DIR / "Executive-Presentation-Enterprise-MCP-Advisor.pptx"
    prs.save(str(out))
    print(f"Generated concise Executive Deck: {out}")


if __name__ == "__main__":
    build_deck()
