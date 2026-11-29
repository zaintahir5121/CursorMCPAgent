#!/usr/bin/env python3
"""
Generates a boardroom-ready, 13-slide widescreen Executive Presentation (.pptx) featuring:
- Sleek consulting-grade visual hierarchy (16:9 widescreen 13.333" x 7.5")
- Aspect-ratio-locked image placement (ZERO clipping or slide overflow!)
- Embedded service logo strip on Cover Slide
- Updated 4-Layer & Grouped High-Level Architecture diagram + supporting Draw.io diagrams
- Live .NET 8 Planview Advisor Showcase + Live Partner Tenant License Health Check Portal (OAuth 2.0 + PKCE dummy data demo)
- Native KPI cards, 3-Tier Planview Matrix, 12-Week Visual Roadmap, Team & Azure Run-Rate
"""

from pathlib import Path
from PIL import Image
from pptx import Presentation
from pptx.util import Inches, Pt
from pptx.dml.color import RGBColor
from pptx.enum.text import PP_ALIGN, MSO_ANCHOR
from pptx.enum.shapes import MSO_SHAPE

ROOT = Path(__file__).resolve().parent.parent
DOCS_DIR = ROOT / "docs"
RENDERED_DIR = ROOT / "diagrams" / "rendered"
DOCS_DIR.mkdir(parents=True, exist_ok=True)

NAVY = RGBColor(0x0F, 0x17, 0x2A)
DARK_SLATE = RGBColor(0x1E, 0x29, 0x3B)
DARK_BLUE = RGBColor(0x1E, 0x3A, 0x8A)
BLUE = RGBColor(0x25, 0x63, 0xEB)
SKY = RGBColor(0x60, 0xA5, 0xFA)
TEAL = RGBColor(0x04, 0x78, 0x57)
MINT_BG = RGBColor(0xEC, 0xFD, 0xF5)
AMBER = RGBColor(0xB4, 0x53, 0x09)
AMBER_BG = RGBColor(0xFF, 0xFB, 0xEB)
PURPLE = RGBColor(0x6D, 0x28, 0xD9)
PURPLE_BG = RGBColor(0xF5, 0xF3, 0xFF)
BLUE_BG = RGBColor(0xEF, 0xF6, 0xFF)
LIGHT_BG = RGBColor(0xF8, 0xFA, 0xFC)
BORDER = RGBColor(0xCB, 0xD5, 0xE1)
BORDER_SOFT = RGBColor(0xE2, 0xE8, 0xF0)
SLATE = RGBColor(0x33, 0x41, 0x55)
MUTED = RGBColor(0x64, 0x74, 0x8B)
WHITE = RGBColor(0xFF, 0xFF, 0xFF)

TOTAL_SLIDES = 13


def add_rect(slide, x, y, w, h, fill=None, line=None, line_pt=1.0, rounded=False):
    shape_type = MSO_SHAPE.ROUNDED_RECTANGLE if rounded else MSO_SHAPE.RECTANGLE
    s = slide.shapes.add_shape(shape_type, Inches(x), Inches(y), Inches(w), Inches(h))
    if rounded:
        s.adjustments[0] = 0.04
    if fill:
        s.fill.solid()
        s.fill.fore_color.rgb = fill
    else:
        s.fill.background()
    if line:
        s.line.color.rgb = line
        s.line.width = Pt(line_pt)
    else:
        s.line.fill.background()
    return s


def add_textbox(slide, x, y, w, h, text, size=12, bold=False, color=SLATE,
                align=PP_ALIGN.LEFT, font_name="Calibri", valign=MSO_ANCHOR.TOP):
    tb = slide.shapes.add_textbox(Inches(x), Inches(y), Inches(w), Inches(h))
    tf = tb.text_frame
    tf.word_wrap = True
    tf.vertical_anchor = valign
    tf.margin_left = Inches(0.03)
    tf.margin_right = Inches(0.03)
    tf.margin_top = Inches(0.02)
    tf.margin_bottom = Inches(0.02)
    p = tf.paragraphs[0]
    p.alignment = align
    r = p.add_run()
    r.text = text
    r.font.name = font_name
    r.font.size = Pt(size)
    r.font.bold = bold
    r.font.color.rgb = color
    return tb


def add_fitted_picture(slide, img_path: Path, box_x, box_y, box_w, box_h, frame=True):
    """Centers an image inside (box_x, box_y, box_w, box_h) preserving exact aspect ratio."""
    if not img_path.exists():
        return
    if frame:
        add_rect(slide, box_x, box_y, box_w, box_h, fill=WHITE, line=BORDER, line_pt=1.0, rounded=True)
    pad = 0.08 if frame else 0.0
    avail_w = box_w - 2 * pad
    avail_h = box_h - 2 * pad
    with Image.open(img_path) as im:
        iw, ih = im.size
    ratio = iw / ih
    if avail_w / avail_h > ratio:
        draw_h = avail_h
        draw_w = draw_h * ratio
    else:
        draw_w = avail_w
        draw_h = draw_w / ratio
    cx = box_x + (box_w - draw_w) / 2.0
    cy = box_y + (box_h - draw_h) / 2.0
    slide.shapes.add_picture(str(img_path), Inches(cx), Inches(cy), width=Inches(draw_w), height=Inches(draw_h))


def style_content_slide(prs, kicker: str, title: str, slide_num: int):
    slide = prs.slides.add_slide(prs.slide_layouts[6])
    # Clean crisp white/off-white background
    add_rect(slide, 0, 0, 13.333, 7.5, fill=LIGHT_BG)
    # Top header zone
    add_rect(slide, 0, 0, 13.333, 0.96, fill=WHITE)
    add_rect(slide, 0, 0, 13.333, 0.07, fill=BLUE)
    add_rect(slide, 0, 0.96, 13.333, 0.015, fill=BORDER_SOFT)

    add_textbox(slide, 0.55, 0.14, 9.0, 0.24, kicker.upper(), size=9.5, bold=True, color=BLUE)
    add_textbox(slide, 0.55, 0.36, 11.4, 0.50, title, size=22, bold=True, color=NAVY)

    # Bottom subtle footer
    add_rect(slide, 0.55, 7.12, 12.23, 0.012, fill=BORDER_SOFT)
    add_textbox(
        slide, 0.55, 7.16, 9.2, 0.26,
        "Enterprise Central MCP Agent & Planview AI Advisor  •  Azure AI Foundry (GPT-4.1)  •  .NET 8",
        size=8.5, color=MUTED
    )
    add_textbox(
        slide, 11.5, 7.16, 1.28, 0.26,
        f"{slide_num:02d} / {TOTAL_SLIDES:02d}",
        size=8.8, bold=True, color=DARK_BLUE, align=PP_ALIGN.RIGHT
    )
    return slide


def add_bottom_pills(slide, items, y=6.42, h=0.60):
    """3-column bottom takeaway pills."""
    n = len(items)
    gap = 0.22
    total_w = 12.23
    card_w = (total_w - gap * (n - 1)) / n
    for i, (accent, heading, body) in enumerate(items):
        x = 0.55 + i * (card_w + gap)
        add_rect(slide, x, y, card_w, h, fill=WHITE, line=BORDER_SOFT, line_pt=1.0, rounded=True)
        add_rect(slide, x, y, 0.08, h, fill=accent)
        add_textbox(slide, x + 0.18, y + 0.06, card_w - 0.26, 0.22, heading, size=10.5, bold=True, color=NAVY)
        add_textbox(slide, x + 0.18, y + 0.28, card_w - 0.26, 0.28, body, size=9.2, color=SLATE)


def add_native_table(slide, x, y, w, h, headers, rows, col_widths, header_rgb=NAVY, font_pt=10.0):
    tbl_shape = slide.shapes.add_table(1 + len(rows), len(headers), Inches(x), Inches(y), Inches(w), Inches(h))
    tbl = tbl_shape.table
    for idx, cw in enumerate(col_widths):
        tbl.columns[idx].width = Inches(cw)

    for c, h_text in enumerate(headers):
        cell = tbl.cell(0, c)
        cell.fill.solid()
        cell.fill.fore_color.rgb = header_rgb
        cell.vertical_anchor = MSO_ANCHOR.MIDDLE
        p = cell.text_frame.paragraphs[0]
        r = p.add_run()
        r.text = h_text
        r.font.name = "Calibri"
        r.font.size = Pt(font_pt)
        r.font.bold = True
        r.font.color.rgb = WHITE

    for r_idx, row_vals in enumerate(rows):
        is_total = str(row_vals[0]).startswith("Total")
        row_bg = BLUE_BG if is_total else (WHITE if r_idx % 2 == 0 else LIGHT_BG)
        for c_idx, val in enumerate(row_vals):
            cell = tbl.cell(r_idx + 1, c_idx)
            cell.fill.solid()
            cell.fill.fore_color.rgb = row_bg
            cell.vertical_anchor = MSO_ANCHOR.MIDDLE
            p = cell.text_frame.paragraphs[0]
            r = p.add_run()
            r.text = str(val)
            r.font.name = "Calibri"
            r.font.size = Pt(font_pt - 0.3)
            r.font.bold = (c_idx == 0 or is_total)
            r.font.color.rgb = NAVY if (c_idx == 0 or is_total) else SLATE


def build_deck():
    prs = Presentation()
    prs.slide_width = Inches(13.333)
    prs.slide_height = Inches(7.5)

    # ==================== SLIDE 1: EXECUTIVE COVER ====================
    s1 = prs.slides.add_slide(prs.slide_layouts[6])
    add_rect(s1, 0, 0, 13.333, 7.5, fill=NAVY)
    # Left cobalt ribbon + subtle geometric accent block on right
    add_rect(s1, 0, 0, 0.24, 7.5, fill=BLUE)
    add_rect(s1, 9.65, 0, 3.683, 7.5, fill=DARK_SLATE)
    add_rect(s1, 9.65, 0, 0.04, 7.5, fill=BLUE)

    add_textbox(s1, 0.85, 0.85, 8.4, 0.36, "EXECUTIVE ARCHITECTURE BRIEFING  •  CTIO & LEADERSHIP", size=11.5, bold=True, color=SKY)
    add_textbox(s1, 0.85, 1.38, 8.4, 1.85, "Central MCP Agent &\nPlanview AI Advisor", size=42, bold=True, color=WHITE)
    add_textbox(
        s1, 0.85, 3.25, 8.3, 1.15,
        "A governed, 4-layer enterprise AI platform powered by Microsoft Azure AI Foundry (GPT-4.1), "
        "Foundry IQ (Azure AI Search), and .NET 8 — combining a frictionless 1-page customer advisor "
        "with reusable Central MCP automation across Planview, Salesforce, and OutSystems.",
        size=14.5, color=RGBColor(0xCB, 0xD5, 0xE1)
    )

    # Right-panel executive metadata highlights
    meta_items = [
        ("PRIORITY #1", "Planview Advisor + Partner Audit"),
        ("AUTH & SSO", "Planview ID (OAuth 2.0 + PKCE)"),
        ("CORE ENGINE", "Azure AI Foundry (GPT-4.1) & MCP"),
        ("APP & HUB", ".NET 8 Portal + 17 MCP Tools (/mcp)"),
        ("EST. PILOT", "12-Week Plan • $665–$1.2K/mo Azure"),
    ]
    for i, (k, v) in enumerate(meta_items):
        my = 1.05 + i * 0.92
        add_rect(s1, 10.0, my, 2.95, 0.76, fill=NAVY, line=RGBColor(0x33, 0x41, 0x55), line_pt=1.0, rounded=True)
        add_textbox(s1, 10.16, my + 0.08, 2.65, 0.24, k, size=8.5, bold=True, color=SKY)
        add_textbox(s1, 10.16, my + 0.32, 2.65, 0.36, v, size=11.0, bold=True, color=WHITE)

    # Embedded Dark Service Logo Strip across bottom left
    strip_dark = RENDERED_DIR / "service-logo-strip-dark.png"
    if strip_dark.exists():
        add_fitted_picture(s1, strip_dark, 0.85, 5.72, 8.4, 0.98, frame=False)

    add_textbox(s1, 0.85, 6.92, 8.4, 0.3, "Prepared for Executive Review  |  Confidential  |  November 2026", size=9.5, color=MUTED)

    # ==================== SLIDE 2: EXECUTIVE SUMMARY & VALUE PILLARS ====================
    s2 = style_content_slide(prs, "Executive Summary", "From Simple Customer Discovery to Governed Enterprise Delivery", 2)

    # Top 4 KPI Stat Cards
    kpis = [
        ("9 Products", "Planview Public Catalog Indexed", BLUE, BLUE_BG),
        ("OAuth + PKCE", "Zero-Trust Planview ID SSO", TEAL, MINT_BG),
        ("17 MCP Tools", "Advisor + Partner License Audit", PURPLE, PURPLE_BG),
        ("12 Weeks", "$665–$1.2K/mo Azure Pilot", AMBER, AMBER_BG),
    ]
    for i, (num, sub, accent, tint) in enumerate(kpis):
        x = 0.55 + i * 3.11
        add_rect(s2, x, 1.22, 2.90, 1.28, fill=WHITE, line=BORDER_SOFT, line_pt=1.0, rounded=True)
        add_rect(s2, x, 1.22, 2.90, 0.09, fill=accent)
        add_textbox(s2, x + 0.16, 1.42, 2.58, 0.52, num, size=25, bold=True, color=NAVY)
        add_textbox(s2, x + 0.16, 1.98, 2.58, 0.38, sub, size=10.5, color=SLATE)

    # 3 Strategic Value Pillar Cards
    pillars = [
        (BLUE, "1. Effortless 1-Page Planview Advisor", [
            "Zero UI friction: clean text box + 3 starter prompts.",
            "Handles natural, typo-prone discovery queries immediately.",
            "Extracts developer count & budget -> Tier 1/2/3 fit + estimate.",
            "Every claim backed by clickable official Planview URLs."
        ]),
        (TEAL, "2. Layered Central MCP Architecture", [
            "4 clean layers: Client/Edge -> Agents/AI Foundry -> MCP -> Data.",
            "Dedicated Governance, Observability, FinOps & PII Redaction.",
            "One .NET 8 Central /mcp hub serves Web UI & GitHub Copilot.",
            "Human Approval Gate blocks unreviewed Azure VM publishing."
        ]),
        (PURPLE, "3. Multi-Practice Enterprise Scale", [
            "Launches Planview-first (Priority #1 + NV MSP SCIM onboarding).",
            "Reuses same MCP server layer for Salesforce Hosted MCP.",
            "Extends cleanly to OutSystems AI SDLC & internal accelerators.",
            "Lean 2.25 FTE delivery pod reaches working MVP in 4 weeks."
        ]),
    ]
    for i, (accent, heading, bullets) in enumerate(pillars):
        x = 0.55 + i * 4.15
        add_rect(s2, x, 2.74, 3.93, 3.92, fill=WHITE, line=BORDER, line_pt=1.0, rounded=True)
        add_rect(s2, x, 2.74, 3.93, 0.48, fill=accent)
        add_textbox(s2, x + 0.18, 2.83, 3.58, 0.32, heading, size=12.5, bold=True, color=WHITE)
        for j, b in enumerate(bullets):
            by = 3.40 + j * 0.78
            add_rect(s2, x + 0.20, by + 0.10, 0.10, 0.10, fill=accent, rounded=True)
            add_textbox(s2, x + 0.40, by, 3.35, 0.68, b, size=11.0, color=SLATE)

    # ==================== SLIDE 3: LAYERED HIGH-LEVEL ARCHITECTURE ====================
    s3 = style_content_slide(prs, "Target Architecture", "High-Level Architecture — 4 Explicit Layers (Advisor + Partner Audit)", 3)
    add_fitted_picture(s3, RENDERED_DIR / "01-High-Level-Architecture.png", 0.55, 1.10, 12.23, 5.20, frame=True)
    add_bottom_pills(s3, [
        (BLUE, "Layer 1 & 2 — Edge, Agents & AI Foundry", "Preserves all 3 Advisor/Builder/Publish agents + adds Partner Audit Agent (OAuth 2.0 + PKCE) on GPT-4.1."),
        (PURPLE, "Layer 3 — 4 Central MCP Servers", "Planview KB MCP, Connectors MCP, Partner Audit & Anvi MCP, and Publish & Approval MCP."),
        (TEAL, "Layer 4 — KB, Connectors, Audit & Targets", "Foundry IQ KB + Tier Matrix, Salesforce/OutSystems, Partner 3a–3c -> Step 4 Report & Azure VM."),
    ], y=6.40, h=0.62)

    # ==================== SLIDE 4: LIVE APPLICATION SHOWCASE ====================
    s4 = style_content_slide(prs, "Working Prototype Proof", "Live .NET 8 Planview Advisor — Sizing & Budget Estimation in Action", 4)

    # Left Screen Card
    add_rect(s4, 0.55, 1.14, 5.98, 4.92, fill=WHITE, line=BORDER, line_pt=1.0, rounded=True)
    add_rect(s4, 0.55, 1.14, 5.98, 0.40, fill=NAVY)
    add_textbox(s4, 0.72, 1.21, 5.65, 0.28, "1. Minimal 1-Page Chat Interface (No Workflow Clutter)", size=11.0, bold=True, color=WHITE)
    add_fitted_picture(s4, RENDERED_DIR / "demo-welcome.png", 0.68, 1.62, 5.72, 4.32, frame=False)

    # Right Screen Card
    add_rect(s4, 6.80, 1.14, 5.98, 4.92, fill=WHITE, line=BORDER, line_pt=1.0, rounded=True)
    add_rect(s4, 6.80, 1.14, 5.98, 0.40, fill=BLUE)
    add_textbox(s4, 6.97, 1.21, 5.65, 0.28, "2. Live Query: \"14 Developers + $200K Budget — Which Product?\"", size=11.0, bold=True, color=WHITE)
    add_fitted_picture(s4, RENDERED_DIR / "demo-estimate.png", 6.93, 1.62, 5.72, 4.32, frame=False)

    add_bottom_pills(s4, [
        (BLUE, "Typo-Tolerant Natural Intake", "Understands casual prompts (\"14 develoeprs\", \"budget of 200\") without rigid intake forms."),
        (TEAL, "Actionable Product & Cost Fit", "Recommends AgilePlace + ProjectPlace (+ optional Hub) with Year-1 ballpark & budget clarity."),
        (PURPLE, "Verified Source Grounding", "Every answer cites clickable Planview URLs and serves the exact same KB over POST /mcp."),
    ], y=6.20, h=0.80)

    # ==================== SLIDE 5: KNOWLEDGE BASE PIPELINE ====================
    s5 = style_content_slide(prs, "Knowledge Engineering", "Public Listing Knowledge Base Construction & Delta Refresh Pipeline", 5)
    add_fitted_picture(s5, RENDERED_DIR / "03-Knowledge-Base-Pipeline.png", 0.55, 1.10, 12.23, 5.20, frame=True)
    add_bottom_pills(s5, [
        (BLUE, "100% Public Grounding", "Ingests official Planview product pages, FLEX/AAU licensing docs & leadership tiering matrix."),
        (TEAL, "Hybrid Foundry IQ Index", "Combines BM25 keyword precision with semantic vector search + text-embedding-3-large."),
        (AMBER, "Governed Weekly Refresh", "SHA-256 delta detection queues updated public pages for architect review prior to index promotion."),
    ], y=6.40, h=0.62)

    # ==================== SLIDE 6: PLANVIEW 3-TIER OFFERING & SIZING MATRIX ====================
    s6 = style_content_slide(prs, "Planview Catalog & Sizing", "3-Tier Offering Framework & Real-World Budget Alignment", 6)

    add_native_table(
        s6, 0.55, 1.18, 12.23, 3.55,
        headers=["Offering Tier", "Target Organization Profile", "Core Planview Products", "Indicative Annual Range"],
        rows=[
            ["Tier 1 — Basic\nTeam & Agile Delivery", "10–100 users / 1–3 delivery squads seeking fast Kanban, team planning & visibility", "Planview AgilePlace\nPlanview ProjectPlace", "$15K – $60K / yr\n(indicative discovery)"],
            ["Tier 2 — Advanced\nPMO & Value Stream", "100–500 users; cross-team PMO, resource capacity & Jira/ADO toolchain sync", "Planview AdaptiveWork\nPlanview Hub • Viz", "$60K – $250K / yr\n(indicative discovery)"],
            ["Tier 3 — Enterprise\nStrategic Portfolio & OKRs", "500+ users; enterprise capital funding, OKR alignment, roadmaps & Lean Portfolio", "Planview Portfolios • OKRs\nRoadmaps • Planview Copilot", "$250K+ / yr\n(custom FLEX / AAU quote)"],
        ],
        col_widths=[2.35, 3.95, 3.25, 2.68],
        header_rgb=DARK_BLUE,
        font_pt=10.8
    )

    # Highlight Callout Box for the 14-Developer / $200K Scenario
    add_rect(s6, 0.55, 5.00, 12.23, 1.88, fill=MINT_BG, line=TEAL, line_pt=1.5, rounded=True)
    add_rect(s6, 0.55, 5.00, 0.14, 1.88, fill=TEAL)
    add_textbox(s6, 0.88, 5.12, 11.6, 0.34, "LIVE SIZING EXAMPLE  •  14 Developers with $200K Annual Budget", size=12.5, bold=True, color=TEAL)
    add_textbox(
        s6, 0.88, 5.50, 11.6, 1.25,
        "• Best Fit: Tier 1 Core (Planview AgilePlace + Planview ProjectPlace) — fits 14 developers cleanly with fast rollout.\n"
        "• Optional Upgrade: Add Planview Hub (Tier 2 integration bridge) to sync Jira, Azure DevOps, or GitHub while staying well inside $200K.\n"
        "• Ballpark Year-1 Estimate: ~$15K–$45K subscription + ~$15K–$35K onboarding = ~$30K–$80K Year 1 (leaves generous runway under $200K).\n"
        "• Transparency Guardrail: If \"$200\" meant $200/month total, the advisor transparently notes Planview is an enterprise quote-based platform.",
        size=10.8, color=NAVY
    )

    # ==================== SLIDE 7: LOW-LEVEL DESIGN ====================
    s7 = style_content_slide(prs, "Engineering Blueprint", "Low-Level Design — Monolithic .NET 8 Service & Central MCP Hub", 7)
    add_fitted_picture(s7, RENDERED_DIR / "02-Low-Level-Design.png", 0.55, 1.10, 12.23, 5.20, frame=True)
    add_bottom_pills(s7, [
        (BLUE, "Single .NET 8 Deployable", "Blazor UI + ASP.NET Core Minimal APIs + MCP endpoint run cleanly in one managed container/service."),
        (PURPLE, "Standard JSON-RPC 2.0 MCP", "Exposes 17 tools (advisor, sizing, partner license audit, validate, publish) to Copilot, Claude & Agents."),
        (TEAL, "Pluggable Foundry Mode", "Runs deterministically offline for demos or switches seamlessly to live Azure AI Foundry GPT-4.1."),
    ], y=6.40, h=0.62)

    # ==================== SLIDE 8: GOVERNED DELIVERY LIFECYCLE ====================
    s8 = style_content_slide(prs, "Governance & Safety", "Govern -> Validate -> Approve -> Publish Delivery Pipeline", 8)
    add_fitted_picture(s8, RENDERED_DIR / "04-Govern-Validate-Approve-Publish-Flow.png", 0.55, 1.10, 12.23, 5.20, frame=True)
    add_bottom_pills(s8, [
        (BLUE, "Automated Policy Checks", "Enforces PII redaction, citation grounding & pricing guardrails before any output is approved."),
        (AMBER, "Mandatory Human Approval", "Solution Architect sign-off required before transitioning any package to production publishing."),
        (TEAL, "Auditable Azure VM Publish", "Publishes validated bundles to Azure VM / Live Agent with immutable Azure Monitor audit trail."),
    ], y=6.40, h=0.62)

    # ==================== SLIDE 9: 12-WEEK PHASED ROADMAP ====================
    s9 = style_content_slide(prs, "Delivery Schedule", "12-Week Phased Implementation Plan & Executive Exit Gates", 9)

    phases = [
        (
            "PHASE 1", "Weeks 1 – 4", "Foundation & Live Advisor", BLUE, BLUE_BG,
            [
                "Provision Azure AI Foundry (GPT-4.1) & Azure AI Search",
                "Ingest Planview 9-product Public KB + Tier 1–3 sizing rules",
                "Launch 1-page .NET 8 Blazor Planview Advisor & /mcp v1",
                "Validate team-sizing & budget estimation accuracy"
            ],
            "Exit Gate: Live CTIO demo; >=95% grounded citations."
        ),
        (
            "PHASE 2", "Weeks 5 – 8", "Governance & Azure VM Publish", TEAL, MINT_BG,
            [
                "Enable Entra ID SSO, APIM Edge & PII Redaction layer",
                "Wire Automated Agent Evaluation Suite & FinOps alerts",
                "Activate Human Approval Gate & Azure VM publish target",
                "Onboard GitHub Copilot Agents onto Central /mcp"
            ],
            "Exit Gate: Zero unapproved publishes; full audit logs."
        ),
        (
            "PHASE 3", "Weeks 9 – 12", "NV MSP & Multi-Connector Scale", PURPLE, PURPLE_BG,
            [
                "Integrate Planview NV MSP automated SCIM provisioning",
                "Plug in Salesforce Hosted MCP connector (Priority #2)",
                "Plug in OutSystems AI SDLC connector (Priority #3)",
                "Complete security pen-test, DR runbook & GA launch"
            ],
            "Exit Gate: Multi-practice production sign-off."
        ),
    ]
    for i, (tag, wks, title_p, accent, tint, items, gate) in enumerate(phases):
        x = 0.55 + i * 4.15
        add_rect(s9, x, 1.25, 3.93, 5.55, fill=WHITE, line=BORDER, line_pt=1.0, rounded=True)
        add_rect(s9, x, 1.25, 3.93, 0.92, fill=accent)
        add_textbox(s9, x + 0.18, 1.33, 2.0, 0.28, tag, size=10.5, bold=True, color=RGBColor(0xE0, 0xF2, 0xFE))
        add_textbox(s9, x + 2.18, 1.33, 1.56, 0.28, wks, size=10.5, bold=True, color=WHITE, align=PP_ALIGN.RIGHT)
        add_textbox(s9, x + 0.18, 1.66, 3.58, 0.40, title_p, size=14.0, bold=True, color=WHITE)

        for j, txt in enumerate(items):
            by = 2.38 + j * 0.84
            add_rect(s9, x + 0.20, by + 0.09, 0.10, 0.10, fill=accent, rounded=True)
            add_textbox(s9, x + 0.40, by, 3.35, 0.72, txt, size=11.0, color=SLATE)

        # Bottom Exit Gate box inside phase card
        add_rect(s9, x + 0.16, 5.88, 3.61, 0.76, fill=tint, line=accent, line_pt=1.0, rounded=True)
        add_textbox(s9, x + 0.28, 5.98, 3.38, 0.58, gate, size=10.2, bold=True, color=NAVY)

    # ==================== SLIDE 10: PARTNER LICENSE HEALTH AGENT (MULTI-TENANT) ====================
    s10a = style_content_slide(prs, "Partner Opportunity", "Partner License Health & Upsell Agent — Planview Malaysia (Multi-Tenant)", 10)
    add_fitted_picture(s10a, RENDERED_DIR / "05-Partner-License-Audit-Agent.png", 0.55, 1.10, 12.23, 5.20, frame=True)
    add_bottom_pills(s10a, [
        (PURPLE, "Why Not Anvi Alone?", "Anvi works inside one tenant on work data. It has no cross-customer view or license admin data."),
        (BLUE, "Three Evidence Sources", "Partner entitlements + per-tenant read-only admin APIs + optional Anvi MCP for AI Unit customers."),
        (TEAL, "Output: Upsell Report", "Over-licensed users, shelfware modules and wrong-fit tiers, flagged per customer on every run."),
    ], y=6.40, h=0.62)

    # ==================== SLIDE 11: PARTNER PLANVIEW TENANT HEALTH CHECK (OAUTH 2.0 + PKCE) ====================
    s10b = style_content_slide(prs, "Zero-Trust Auth Flow", "Partner Planview Tenant Health Check — OAuth 2.0 + PKCE 4-Step Flow", 11)
    add_fitted_picture(s10b, RENDERED_DIR / "06-Partner-OAuth-Health-Check-Flow.png", 0.55, 1.10, 12.23, 5.20, frame=True)
    add_bottom_pills(s10b, [
        (AMBER, "1–2. Zero-Trust Planview ID Auth", "Customer Admin signs in via Entra ID / Okta (OAuth 2.0 + PKCE) and approves auto-expiring read-only scopes."),
        (BLUE, "3a/3b/3c. Parallel MCP Orchestrator", "Fetches Admin REST roles/logins (3a), optional Anvi MCP maturity (3b) & Partner CRM/Billing SKUs (3c)."),
        (TEAL, "4. Bought vs. Used Optimization", "Outputs unused shelfware modules, over-licensed users & high-value Planview upsell signals per tenant."),
    ], y=6.40, h=0.62)

    # ==================== SLIDE 12: LIVE PARTNER PORTAL DEMO (DUMMY DATA) ====================
    s11 = style_content_slide(prs, "Live Partner Portal Demo", "Working .NET 8 Partner Health Check Portal — Dummy Customer Walkthrough", 12)

    # Left Screen Card: OAuth 2.0 + PKCE Consent Modal
    add_rect(s11, 0.55, 1.14, 5.98, 4.92, fill=WHITE, line=BORDER, line_pt=1.0, rounded=True)
    add_rect(s11, 0.55, 1.14, 5.98, 0.40, fill=NAVY)
    add_textbox(s11, 0.72, 1.21, 5.65, 0.28, "1. Planview ID (OAuth 2.0 + PKCE) Read-Only Consent", size=11.0, bold=True, color=WHITE)
    add_fitted_picture(s11, RENDERED_DIR / "demo-partner-oauth.png", 0.68, 1.62, 5.72, 4.32, frame=False)

    # Right Screen Card: Bought vs Used Optimization Report
    add_rect(s11, 6.80, 1.14, 5.98, 4.92, fill=WHITE, line=BORDER, line_pt=1.0, rounded=True)
    add_rect(s11, 6.80, 1.14, 5.98, 0.40, fill=TEAL)
    add_textbox(s11, 6.97, 1.21, 5.65, 0.28, "2. Live Bought vs. Used Report (Dummy Malaysian Bank)", size=11.0, bold=True, color=WHITE)
    add_fitted_picture(s11, RENDERED_DIR / "demo-partner-report.png", 6.93, 1.62, 5.72, 4.32, frame=False)

    add_bottom_pills(s11, [
        (BLUE, "3 Realistic Malaysian Demo Tenants", "Switch between Financial Services, Telecom & Energy dummy accounts with Entra ID / Okta & Anvi toggles."),
        (AMBER, "$92,780/yr Waste Uncovered (Demo)", "Flags 14% ProjectPlace & 12% Viz shelfware plus 23 over-licensed full FLEX seats on $318K ACV."),
        (TEAL, "$90,000/yr Qualified Upsell Signals", "Identifies Anvi AI Unit expansion & AdaptiveWork reinvestment funded directly from reclaimed waste."),
    ], y=6.20, h=0.80)

    # ==================== SLIDE 13: TEAM, AZURE COST & NEXT STEPS ====================
    s10 = style_content_slide(prs, "Investment & Decision", "Lean 2.25 FTE Pod, Azure Cloud Run-Rate & Next Steps", 13)

    # Left Column: Delivery Team
    add_textbox(s10, 0.55, 1.15, 5.9, 0.34, "Core Delivery Pod (2.25 FTE)", size=13.5, bold=True, color=NAVY)
    add_native_table(
        s10, 0.55, 1.54, 5.90, 3.15,
        headers=["Role", "FTE", "Core Responsibility"],
        rows=[
            ["Lead Solution Architect", "0.50", "4-Layer MCP design, governance & CTIO alignment"],
            ["Senior .NET 8 / AI Eng.", "1.00", "Blazor Advisor, MCP Hub, Foundry SDK & tests"],
            ["Azure Cloud & DevOps", "0.50", "Foundry IQ Search, APIM, Entra ID & Azure VM"],
            ["Planview SME / QA", "0.25", "Tier 1–3 rules, eval prompts & UAT sign-off"],
            ["Total Core Pod", "2.25", "MVP live Week 4 • Full scale Week 12"],
        ],
        col_widths=[1.95, 0.65, 3.30],
        header_rgb=DARK_BLUE,
        font_pt=10.0
    )

    # Right Column: Monthly Azure Run-Rate
    add_textbox(s10, 6.78, 1.15, 6.0, 0.34, "Estimated Monthly Azure Run-Rate (Pilot)", size=13.5, bold=True, color=NAVY)
    add_native_table(
        s10, 6.78, 1.54, 6.00, 3.15,
        headers=["Azure Service", "SKU / Profile", "Monthly USD"],
        rows=[
            ["Azure AI Foundry (GPT-4.1)", "5K–10K chats + embeddings", "$180 – $450"],
            ["Azure AI Search (Foundry IQ)", "Standard S1 + Semantic", "$250 – $350"],
            ["App Service / APIM (.NET 8)", "P1v3 + API Gateway", "$140 – $220"],
            ["Azure VM + Key Vault + Monitor", "B2ms/D2s_v5 + Telemetry", "$95 – $180"],
            ["Total Monthly Azure Pilot", "All-In Governed Run-Rate", "$665 – $1,200"],
        ],
        col_widths=[2.45, 2.05, 1.50],
        header_rgb=NAVY,
        font_pt=10.0
    )

    # Bottom Decision / Call-to-Action Banner
    add_rect(s10, 0.55, 5.02, 12.23, 1.88, fill=NAVY, rounded=True)
    add_rect(s10, 0.55, 5.02, 0.16, 1.88, fill=BLUE)
    add_textbox(s10, 0.92, 5.14, 11.5, 0.34, "RECOMMENDED IMMEDIATE ACTIONS TO LAUNCH WEEK 1", size=12.0, bold=True, color=SKY)
    add_textbox(
        s10, 0.92, 5.52, 11.5, 1.25,
        "1. Approve Phase 1 Kickoff (Weeks 1–4): Authorize the 2.25 FTE delivery pod and $665–$1,200/month Azure pilot budget.\n"
        "2. Provision Target Azure Subscription: Enable Azure AI Foundry (GPT-4.1), Azure AI Search (S1), Entra ID app registration & Key Vault.\n"
        "3. Confirm Practice Sign-Off: Validate Planview Tier 1–3 discovery ranges and golden evaluation prompts with Planview Leadership.",
        size=11.5, color=WHITE
    )

    out_path = DOCS_DIR / "Executive-Presentation-Enterprise-MCP-Advisor.pptx"
    prs.save(str(out_path))
    print(f"Generated polished 13-slide Executive Presentation: {out_path}")


if __name__ == "__main__":
    build_deck()
