#!/usr/bin/env python3
"""
Generates a boardroom-ready, consulting-grade Word Solution Proposal (.docx) featuring:
- Modern executive cover page with navy hero panel, embedded service logo strip,
  4-column KPI snapshot cards, document control table, and executive takeaway callout
- Proper Segoe UI / Calibri typography, running header with rule, dynamic Page X of Y footer
- All 4 high-resolution Draw.io diagrams (including the layered & grouped High-Level Architecture)
- Live Application Showcase with real screenshots of the 1-page .NET 8 Planview Advisor
  answering a real "14 developers / $200K budget" estimate & product recommendation
- Structured Planview 3-Tier Matrix, 9-Product Catalog, Implementation Plan, 12-Week Roadmap,
  Team & Azure Run-Rate, Risk & Mitigation Matrix, and Executive Approval Sign-Off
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
DARK_BLUE = RGBColor(0x1E, 0x3A, 0x8A)
BLUE = RGBColor(0x1D, 0x4E, 0xD8)
TEAL = RGBColor(0x04, 0x78, 0x57)
AMBER = RGBColor(0xB4, 0x53, 0x09)
SLATE = RGBColor(0x33, 0x41, 0x55)
MUTED = RGBColor(0x64, 0x74, 0x8B)
WHITE = RGBColor(0xFF, 0xFF, 0xFF)


def set_cell_bg(cell, hex_color: str):
    shading = parse_xml(f'<w:shd {nsdecls("w")} w:fill="{hex_color}"/>')
    cell._tc.get_or_add_tcPr().append(shading)


def set_cell_margins(cell, top=75, bottom=75, left=110, right=110):
    tcPr = cell._tc.get_or_add_tcPr()
    tcMar = OxmlElement("w:tcMar")
    for m, val in [("top", top), ("bottom", bottom), ("left", left), ("right", right)]:
        node = OxmlElement(f"w:{m}")
        node.set(qn("w:w"), str(val))
        node.set(qn("w:type"), "dxa")
        tcMar.append(node)
    tcPr.append(tcMar)


def set_row_cant_split(row):
    trPr = row._tr.get_or_add_trPr()
    trPr.append(parse_xml(f'<w:cantSplit {nsdecls("w")}/>'))


def set_table_borders(table, color="CBD5E1", accent_bottom="1D4ED8"):
    tblPr = table._tbl.tblPr
    borders = parse_xml(
        f'<w:tblBorders {nsdecls("w")}>'
        f'<w:top w:val="single" w:sz="4" w:space="0" w:color="{color}"/>'
        f'<w:bottom w:val="single" w:sz="10" w:space="0" w:color="{accent_bottom}"/>'
        f'<w:insideH w:val="single" w:sz="4" w:space="0" w:color="{color}"/>'
        f'<w:left w:val="none"/><w:right w:val="none"/><w:insideV w:val="none"/>'
        f'</w:tblBorders>'
    )
    tblPr.append(borders)


def set_box_borders(cell, color="CBD5E1", sz="6"):
    tcPr = cell._tc.get_or_add_tcPr()
    tcPr.append(parse_xml(
        f'<w:tcBorders {nsdecls("w")}>'
        f'<w:top w:val="single" w:sz="{sz}" w:space="0" w:color="{color}"/>'
        f'<w:bottom w:val="single" w:sz="{sz}" w:space="0" w:color="{color}"/>'
        f'<w:left w:val="single" w:sz="{sz}" w:space="0" w:color="{color}"/>'
        f'<w:right w:val="single" w:sz="{sz}" w:space="0" w:color="{color}"/>'
        f'</w:tcBorders>'
    ))


def add_field(paragraph, field_name: str, font_size=8.0, color=MUTED):
    run = paragraph.add_run()
    run.font.size = Pt(font_size)
    run.font.color.rgb = color
    fld_begin = OxmlElement("w:fldChar")
    fld_begin.set(qn("w:fldCharType"), "begin")
    instr = OxmlElement("w:instrText")
    instr.set(qn("xml:space"), "preserve")
    instr.text = f" {field_name} "
    fld_sep = OxmlElement("w:fldChar")
    fld_sep.set(qn("w:fldCharType"), "separate")
    fld_end = OxmlElement("w:fldChar")
    fld_end.set(qn("w:fldCharType"), "end")
    run._r.append(fld_begin)
    run._r.append(instr)
    run._r.append(fld_sep)
    run._r.append(fld_end)


def add_kpi_strip(doc, items):
    """4-column executive metric highlight strip."""
    tbl = doc.add_table(rows=1, cols=len(items))
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    tbl.autofit = False
    set_row_cant_split(tbl.rows[0])
    w = 6.9 / len(items)
    for i, (value, label, bg, accent_hex) in enumerate(items):
        cell = tbl.cell(0, i)
        cell.width = Inches(w)
        set_cell_bg(cell, bg)
        set_cell_margins(cell, top=75, bottom=75, left=80, right=80)
        tcPr = cell._tc.get_or_add_tcPr()
        tcPr.append(parse_xml(
            f'<w:tcBorders {nsdecls("w")}>'
            f'<w:top w:val="single" w:sz="18" w:space="0" w:color="{accent_hex}"/>'
            f'<w:left w:val="single" w:sz="4" w:space="0" w:color="E2E8F0"/>'
            f'<w:right w:val="single" w:sz="4" w:space="0" w:color="E2E8F0"/>'
            f'<w:bottom w:val="single" w:sz="4" w:space="0" w:color="E2E8F0"/>'
            f'</w:tcBorders>'
        ))
        p1 = cell.paragraphs[0]
        p1.alignment = WD_ALIGN_PARAGRAPH.CENTER
        p1.paragraph_format.space_before = Pt(0)
        p1.paragraph_format.space_after = Pt(1)
        rv = p1.add_run(value)
        rv.bold = True
        rv.font.size = Pt(14)
        rv.font.color.rgb = NAVY

        p2 = cell.add_paragraph()
        p2.alignment = WD_ALIGN_PARAGRAPH.CENTER
        p2.paragraph_format.space_before = Pt(0)
        p2.paragraph_format.space_after = Pt(0)
        rl = p2.add_run(label)
        rl.font.size = Pt(8.0)
        rl.font.color.rgb = SLATE

    sp = doc.add_paragraph()
    sp.paragraph_format.space_before = Pt(0)
    sp.paragraph_format.space_after = Pt(4)


def add_callout(doc, title: str, body: str, bg_hex="EFF6FF", border_hex="1D4ED8"):
    tbl = doc.add_table(rows=1, cols=1)
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    tbl.autofit = False
    set_row_cant_split(tbl.rows[0])
    cell = tbl.cell(0, 0)
    cell.width = Inches(6.9)
    set_cell_bg(cell, bg_hex)
    set_cell_margins(cell, top=85, bottom=85, left=145, right=140)
    tcPr = cell._tc.get_or_add_tcPr()
    tcPr.append(parse_xml(
        f'<w:tcBorders {nsdecls("w")}>'
        f'<w:left w:val="single" w:sz="28" w:space="0" w:color="{border_hex}"/>'
        f'<w:top w:val="single" w:sz="4" w:space="0" w:color="DBEAFE"/>'
        f'<w:right w:val="single" w:sz="4" w:space="0" w:color="DBEAFE"/>'
        f'<w:bottom w:val="single" w:sz="4" w:space="0" w:color="DBEAFE"/>'
        f'</w:tcBorders>'
    ))
    p = cell.paragraphs[0]
    p.paragraph_format.space_before = Pt(0)
    p.paragraph_format.space_after = Pt(2)
    rt = p.add_run(title)
    rt.bold = True
    rt.font.size = Pt(9.8)
    rt.font.color.rgb = NAVY

    p2 = cell.add_paragraph()
    p2.paragraph_format.space_before = Pt(0)
    p2.paragraph_format.space_after = Pt(0)
    p2.paragraph_format.line_spacing = 1.12
    rb = p2.add_run(body)
    rb.font.size = Pt(8.9)
    rb.font.color.rgb = SLATE

    sp = doc.add_paragraph()
    sp.paragraph_format.space_before = Pt(0)
    sp.paragraph_format.space_after = Pt(4)


def add_styled_table(doc, headers, rows, col_widths=None, header_bg="0F172A"):
    tbl = doc.add_table(rows=1 + len(rows), cols=len(headers))
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    tbl.autofit = False
    set_table_borders(tbl, color="E2E8F0", accent_bottom=header_bg)

    hdr_row = tbl.rows[0]
    set_row_cant_split(hdr_row)
    hdr_row._tr.get_or_add_trPr().append(parse_xml(f'<w:tblHeader {nsdecls("w")}/>'))
    for i, h in enumerate(headers):
        cell = hdr_row.cells[i]
        if col_widths:
            cell.width = Inches(col_widths[i])
        set_cell_bg(cell, header_bg)
        set_cell_margins(cell, top=65, bottom=65, left=90, right=90)
        cell.vertical_alignment = WD_ALIGN_VERTICAL.CENTER
        p = cell.paragraphs[0]
        p.paragraph_format.space_before = Pt(0)
        p.paragraph_format.space_after = Pt(0)
        run = p.add_run(h)
        run.bold = True
        run.font.size = Pt(8.6)
        run.font.color.rgb = WHITE

    for r_idx, row_vals in enumerate(rows):
        row = tbl.rows[r_idx + 1]
        set_row_cant_split(row)
        is_total = str(row_vals[0]).startswith("Total")
        bg = "EFF6FF" if is_total else ("F8FAFC" if r_idx % 2 == 1 else "FFFFFF")
        for c_idx, val in enumerate(row_vals):
            cell = row.cells[c_idx]
            if col_widths:
                cell.width = Inches(col_widths[c_idx])
            set_cell_bg(cell, bg)
            set_cell_margins(cell, top=52, bottom=52, left=90, right=90)
            cell.vertical_alignment = WD_ALIGN_VERTICAL.TOP
            p = cell.paragraphs[0]
            p.paragraph_format.space_before = Pt(0)
            p.paragraph_format.space_after = Pt(0)
            p.paragraph_format.line_spacing = 1.10
            run = p.add_run(str(val))
            run.font.size = Pt(8.4)
            run.font.color.rgb = NAVY if (c_idx == 0 or is_total) else SLATE
            if c_idx == 0 or is_total:
                run.bold = True

    sp = doc.add_paragraph()
    sp.paragraph_format.space_before = Pt(0)
    sp.paragraph_format.space_after = Pt(4)


def add_section_heading(doc, number_str: str, title: str):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(10)
    p.paragraph_format.space_after = Pt(5)
    p.paragraph_format.keep_with_next = True
    pPr = p._p.get_or_add_pPr()
    pPr.append(parse_xml(
        f'<w:pBdr {nsdecls("w")}><w:bottom w:val="single" w:sz="14" w:space="4" w:color="1D4ED8"/></w:pBdr>'
    ))
    r1 = p.add_run(f"{number_str}  ")
    r1.bold = True
    r1.font.size = Pt(14.0)
    r1.font.color.rgb = BLUE
    r2 = p.add_run(title)
    r2.bold = True
    r2.font.size = Pt(14.0)
    r2.font.color.rgb = NAVY


def add_sub_heading(doc, title: str):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(7)
    p.paragraph_format.space_after = Pt(2)
    p.paragraph_format.keep_with_next = True
    r = p.add_run(title)
    r.bold = True
    r.font.size = Pt(10.5)
    r.font.color.rgb = DARK_BLUE


def add_body(doc, text: str, bold_prefix: str = ""):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(0)
    p.paragraph_format.space_after = Pt(5)
    p.paragraph_format.line_spacing = 1.16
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
    p.paragraph_format.space_after = Pt(3)
    p.paragraph_format.line_spacing = 1.14
    if bold_prefix:
        rb = p.add_run(bold_prefix)
        rb.bold = True
        rb.font.size = Pt(9.3)
        rb.font.color.rgb = NAVY
    r = p.add_run(text)
    r.font.size = Pt(9.3)
    r.font.color.rgb = SLATE


def add_framed_diagram(doc, png_filename: str, caption: str, drawio_ref: str, width_in=6.7):
    img_path = RENDERED_DIR / png_filename
    if not img_path.exists():
        return
    tbl = doc.add_table(rows=1, cols=1)
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    tbl.autofit = False
    set_row_cant_split(tbl.rows[0])
    cell = tbl.cell(0, 0)
    cell.width = Inches(6.9)
    set_cell_bg(cell, "FFFFFF")
    set_cell_margins(cell, top=80, bottom=70, left=80, right=80)
    set_box_borders(cell, color="CBD5E1", sz="6")

    p = cell.paragraphs[0]
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_before = Pt(0)
    p.paragraph_format.space_after = Pt(4)
    p.add_run().add_picture(str(img_path), width=Inches(width_in))

    cap = cell.add_paragraph()
    cap.alignment = WD_ALIGN_PARAGRAPH.CENTER
    cap.paragraph_format.space_before = Pt(0)
    cap.paragraph_format.space_after = Pt(0)
    rc = cap.add_run(f"{caption}  •  Source: diagrams/{drawio_ref}")
    rc.italic = True
    rc.font.size = Pt(8.0)
    rc.font.color.rgb = MUTED

    sp = doc.add_paragraph()
    sp.paragraph_format.space_before = Pt(0)
    sp.paragraph_format.space_after = Pt(6)


def add_screenshot_pair(doc, img1_name, label1, img2_name, label2):
    """Side-by-side framed screenshots of the live .NET 8 application."""
    img1 = RENDERED_DIR / img1_name
    img2 = RENDERED_DIR / img2_name
    if not (img1.exists() and img2.exists()):
        return

    tbl = doc.add_table(rows=1, cols=2)
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    tbl.autofit = False
    set_row_cant_split(tbl.rows[0])

    specs = [(img1, label1), (img2, label2)]
    for i, (img_path, label) in enumerate(specs):
        cell = tbl.cell(0, i)
        cell.width = Inches(3.45)
        set_cell_bg(cell, "F8FAFC")
        set_cell_margins(cell, top=80, bottom=75, left=80, right=80)
        set_box_borders(cell, color="CBD5E1", sz="6")

        p = cell.paragraphs[0]
        p.alignment = WD_ALIGN_PARAGRAPH.CENTER
        p.paragraph_format.space_before = Pt(0)
        p.paragraph_format.space_after = Pt(4)
        p.add_run().add_picture(str(img_path), width=Inches(3.22))

        cap = cell.add_paragraph()
        cap.alignment = WD_ALIGN_PARAGRAPH.CENTER
        cap.paragraph_format.space_before = Pt(0)
        cap.paragraph_format.space_after = Pt(0)
        r = cap.add_run(label)
        r.bold = True
        r.font.size = Pt(8.2)
        r.font.color.rgb = NAVY

    sp = doc.add_paragraph()
    sp.paragraph_format.space_before = Pt(0)
    sp.paragraph_format.space_after = Pt(6)


def add_demo_showcase_pair(doc):
    add_screenshot_pair(
        doc,
        "demo-welcome.png",
        "Screen 1 — Clean 1-Page Planview Advisor Landing",
        "demo-estimate.png",
        "Screen 2 — Live Estimate: 14 Developers & $200K Budget",
    )


def build_proposal():
    kb = json.loads(KB_PATH.read_text(encoding="utf-8"))
    doc = Document()

    # Set clean modern default sans-serif font across entire document
    normal_style = doc.styles["Normal"]
    normal_style.font.name = "Calibri"
    normal_style.font.size = Pt(9.5)
    normal_style.font.color.rgb = SLATE

    for sec in doc.sections:
        sec.top_margin = Inches(0.65)
        sec.bottom_margin = Inches(0.65)
        sec.left_margin = Inches(0.8)
        sec.right_margin = Inches(0.8)
        sec.different_first_page_header_footer = True

        # Running Header with subtle bottom border
        hdr = sec.header.paragraphs[0]
        hdr.alignment = WD_ALIGN_PARAGRAPH.RIGHT
        hdr._p.get_or_add_pPr().append(parse_xml(
            f'<w:pBdr {nsdecls("w")}><w:bottom w:val="single" w:sz="4" w:space="3" w:color="CBD5E1"/></w:pBdr>'
        ))
        rh = hdr.add_run("Enterprise Central MCP Agent & Planview AI Advisor  |  Solution Architecture Proposal")
        rh.font.size = Pt(8.0)
        rh.font.color.rgb = MUTED

        # Running Footer with dynamic Page X of Y
        ftr = sec.footer.paragraphs[0]
        ftr.alignment = WD_ALIGN_PARAGRAPH.RIGHT
        ftr._p.get_or_add_pPr().append(parse_xml(
            f'<w:pBdr {nsdecls("w")}><w:top w:val="single" w:sz="4" w:space="3" w:color="CBD5E1"/></w:pBdr>'
        ))
        rf1 = ftr.add_run("Microsoft Azure AI Foundry • .NET 8 • Central MCP   |   Confidential   |   Page ")
        rf1.font.size = Pt(8.0)
        rf1.font.color.rgb = MUTED
        add_field(ftr, "PAGE", 8.0, MUTED)
        rf2 = ftr.add_run(" of ")
        rf2.font.size = Pt(8.0)
        rf2.font.color.rgb = MUTED
        add_field(ftr, "NUMPAGES", 8.0, MUTED)

    # ==================== COVER PAGE ====================
    # Top accent strip + Navy Hero Card
    hero = doc.add_table(rows=1, cols=1)
    hero.alignment = WD_TABLE_ALIGNMENT.CENTER
    hero.autofit = False
    hcell = hero.cell(0, 0)
    hcell.width = Inches(6.9)
    set_cell_bg(hcell, "0F172A")
    set_cell_margins(hcell, top=210, bottom=200, left=240, right=240)
    hcell._tc.get_or_add_tcPr().append(parse_xml(
        f'<w:tcBorders {nsdecls("w")}>'
        f'<w:left w:val="single" w:sz="48" w:space="0" w:color="2563EB"/>'
        f'<w:top w:val="none"/><w:right w:val="none"/><w:bottom w:val="none"/>'
        f'</w:tcBorders>'
    ))

    p_kicker = hcell.paragraphs[0]
    p_kicker.paragraph_format.space_after = Pt(6)
    rk = p_kicker.add_run("EXECUTIVE SOLUTION ARCHITECTURE PROPOSAL  •  CTIO & LEADERSHIP BRIEFING")
    rk.bold = True
    rk.font.size = Pt(8.8)
    rk.font.color.rgb = RGBColor(0x60, 0xA5, 0xFA)

    p_title = hcell.add_paragraph()
    p_title.paragraph_format.space_after = Pt(7)
    rt = p_title.add_run("Central MCP Agent &\nPlanview AI Advisor Platform")
    rt.bold = True
    rt.font.size = Pt(24)
    rt.font.color.rgb = WHITE

    p_sub = hcell.add_paragraph()
    p_sub.paragraph_format.space_after = Pt(2)
    p_sub.paragraph_format.line_spacing = 1.15
    rs = p_sub.add_run(
        "A governed, layered AI platform built on Microsoft Azure AI Foundry (GPT-4.1), Foundry IQ (Azure AI Search), "
        "and .NET 8 — delivering instant Planview product sizing, budget estimation, and multi-connector MCP automation."
    )
    rs.font.size = Pt(9.8)
    rs.font.color.rgb = RGBColor(0xCB, 0xD5, 0xE1)

    sp = doc.add_paragraph()
    sp.paragraph_format.space_after = Pt(4)

    # Embedded Service Logo Strip right below cover hero
    logo_strip = RENDERED_DIR / "service-logo-strip-light.png"
    if logo_strip.exists():
        p_ls = doc.add_paragraph()
        p_ls.alignment = WD_ALIGN_PARAGRAPH.CENTER
        p_ls.paragraph_format.space_before = Pt(0)
        p_ls.paragraph_format.space_after = Pt(6)
        p_ls.add_run().add_picture(str(logo_strip), width=Inches(6.9))

    # 4-Column Executive KPI Strip
    add_kpi_strip(doc, [
        ("9 Products", "Planview Catalog Indexed", "EFF6FF", "1D4ED8"),
        ("3 Tiers", "Basic • Advanced • Enterprise", "F0FDF4", "059669"),
        ("12 Weeks", "3-Phase Enterprise Delivery", "FEFCE8", "D97706"),
        ("$665–$1.2K", "Est. Monthly Azure Pilot", "F5F3FF", "7C3AED"),
    ])

    # Document Control / Proposal Summary Table
    add_styled_table(
        doc,
        ["Proposal Attribute", "Specification"],
        [
            ["Target Audience", "CTIO, Practice Directors, Enterprise Architects & Pre-Sales Leadership"],
            ["Primary Experience", "Partner Tenant Health Check Portal (OAuth 2.0 + PKCE) & 1-Page Planview AI Advisor Chat"],
            ["Architecture Pattern", "4-Layer Central MCP Platform: Partner Portal & Planview ID -> Agent Core + AI Foundry -> MCP Servers -> Tenant APIs, Billing & Targets"],
            ["Technology Stack", "Microsoft .NET 8 (Blazor + ASP.NET Core MCP, 17 tools), Azure AI Foundry (GPT-4.1), Foundry IQ, Planview ID (Entra ID / Okta)"],
            ["Enterprise Scale", "Priority #1: Planview Advisor + Partner License Audit  |  Connector #2: Salesforce MCP  |  Connector #3: OutSystems AI SDLC"],
            ["Included Artifacts", "This Proposal (.docx), 13-Slide Executive Deck (.pptx), 6 Layered Draw.io Diagrams (.drawio + PNG), Live .NET 8 Portal"],
        ],
        col_widths=[1.85, 5.05],
        header_bg="1E3A8A"
    )

    add_callout(
        doc,
        "Executive Takeaway — Why This Architecture Wins",
        "Customers and sales teams get an uncluttered 1-page Planview Advisor that turns casual questions — such as "
        "\"I have 14 developers and a $200K budget, which Planview product should we use?\" — into accurate, cited recommendations "
        "and ballpark estimates in seconds. Behind the scenes, the exact same .NET 8 Central MCP Core serves GitHub Copilot and custom "
        "agents with full Azure Entra ID security, PII redaction, automated evaluation, human approval gates, and Azure VM publishing."
    )

    doc.add_page_break()

    # ==================== SECTION 1: EXECUTIVE CONTEXT & LIVE DEMO ====================
    add_section_heading(doc, "1.", "Executive Summary & Live Application Showcase")
    add_body(
        doc,
        "Enterprise buyers evaluating Planview frequently face complexity across 9 specialized products, 3 maturity tiers, and custom "
        "FLEX/AAU licensing models. Our solution combines a frictionless customer-facing advisor with an enterprise-grade Central MCP "
        "architecture so teams move from discovery to governed delivery in weeks instead of months."
    )
    add_bullet(doc, "Frictionless Front-End: ", "A clean, distraction-free 1-page .NET 8 Blazor chat interface — just a text box and clear cited answers. No complex forms or workflow clutter for end users.")
    add_bullet(doc, "Real-World Sizing & Budget Intelligence: ", "Understands natural language (even with casual typos), extracts headcount and budget, maps to Tier 1/2/3 Planview products, provides indicative Year-1 estimates, and links directly to official Planview pages.")
    add_bullet(doc, "One Central MCP Platform: ", "Exposes 17 JSON-RPC 2.0 MCP tools (including Partner License Health Check) so GitHub Copilot, Claude Agent SDK, LangGraph, and internal web portals share one governed hub.")
    add_bullet(doc, "Built for Multi-Practice Reuse: ", "Launches Planview-first (Priority #1 + NV MSP provisioning) and plugs cleanly into Salesforce Hosted MCP and OutSystems AI SDLC using the same MCP server layer.")

    add_sub_heading(doc, "Working Prototype Proof — Live .NET 8 Planview Advisor")
    add_body(
        doc,
        "Below are live captures from the running .NET 8 Blazor prototype responding to a real discovery query "
        "(\"I have 14 developers, need an estimate, and have a budget of 200 — which product to use\"). "
        "The engine identifies 14 developers, recommends Planview AgilePlace + ProjectPlace (+ optional Hub), breaks down subscription "
        "and onboarding ranges, transparently addresses both $200K/year and $200/month interpretations, and cites official Planview sources."
    )
    add_demo_showcase_pair(doc)

    doc.add_page_break()

    # ==================== SECTION 2: LAYERED HIGH-LEVEL ARCHITECTURE ====================
    add_section_heading(doc, "2.", "High-Level Architecture (Layered & Grouped View)")
    add_body(
        doc,
        "To ensure clear separation of concerns, security, and enterprise scalability, the platform is organized into four explicit "
        "architectural layers with dedicated governance, observability, AI model, and state management groups."
    )
    add_framed_diagram(
        doc,
        "01-High-Level-Architecture.png",
        "Figure 1 — 4-Layer High-Level Architecture with Visual Groupings & Embedded Service Logos",
        "01-High-Level-Architecture.drawio",
        width_in=5.65
    )

    add_styled_table(
        doc,
        ["Layer", "Key Components & Groups", "Core Responsibility"],
        [
            ["Layer 1: Channels, Edge & SSO", "User Interface & Partner Portal, Azure APIM/WAF, .NET 8 Gateway, Entra ID / Planview ID (OAuth 2.0 + PKCE), MCP Callers", "Routes Advisor Chat, Partner Portal & MCP callers behind WAF/APIM and Entra ID / Planview ID OAuth + PKCE."],
            ["Layer 2: Agents & AI Foundry", "Coordinator -> Advisor, Solution Builder, Partner Audit (OAuth) & Publish Agents; RBAC/PKCE Guard, Monitor, FinOps; PII, Eval, GPT-4.1", "Preserves original Advisory/Builder/Publish core while adding zero-trust Bought vs. Used partner auditing."],
            ["Layer 3: MCP Integration", "Planview KB MCP, Connectors MCP, Partner Audit & Anvi MCP, and Publish & Approval MCP Server", "Provides a standardized 17-tool JSON-RPC 2.0 interface decoupling agent reasoning from KBs, APIs & publishing."],
            ["Layer 4: Data, Audit & Targets", "Planview Public KB + Tier Matrix; Salesforce & OutSystems; Partner 3a/3b/3c -> Step 4 Report; Human Approval, Azure VM & Live Agent", "Grounds advisory answers, runs Bought vs. Used license audits & gates every Azure VM / Live Agent release."],
        ],
        col_widths=[1.45, 2.65, 2.8],
        header_bg="0F172A"
    )

    doc.add_page_break()

    # ==================== SECTION 3: KNOWLEDGE BASE & PLANVIEW MATRIX ====================
    add_section_heading(doc, "3.", "Public Knowledge Base Pipeline & Planview Offering Matrix")
    add_body(
        doc,
        "All advisory answers are strictly grounded in a curated Knowledge Base ingested from public Planview product listings, "
        "licensing documentation, and leadership tiering rules via Foundry IQ (Azure AI Search)."
    )
    add_framed_diagram(
        doc,
        "03-Knowledge-Base-Pipeline.png",
        "Figure 2 — 5-Stage Public Listing Knowledge Base Construction & Delta Refresh Pipeline",
        "03-Knowledge-Base-Pipeline.drawio",
        width_in=6.65
    )

    add_sub_heading(doc, "Planview 3-Tier Offering & Sizing Matrix")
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
        ["Offering Tier", "Target Segment", "Core Products", "Indicative Discovery Range"],
        tier_rows,
        col_widths=[1.45, 2.05, 1.75, 1.65],
        header_bg="047857"
    )

    add_sub_heading(doc, "Indexed Planview Product Catalog (9 Public Products)")
    prod_rows = []
    for p in kb["products"]:
        prod_rows.append([
            p["name"],
            p["category"],
            ", ".join(f"T{x}" for x in p["recommendedTiers"]),
            p["licensingModel"][:100] + ("..." if len(p["licensingModel"]) > 100 else "")
        ])
    add_styled_table(
        doc,
        ["Product", "Category", "Tiers", "Licensing / Discovery Model"],
        prod_rows,
        col_widths=[1.4, 1.65, 0.65, 3.2],
        header_bg="1E3A8A"
    )

    doc.add_page_break()

    # ==================== SECTION 4: LOW-LEVEL DESIGN & GOVERNANCE ====================
    add_section_heading(doc, "4.", "Low-Level Design (.NET 8) & Governed Delivery Pipeline")
    add_body(
        doc,
        "The application runs as a streamlined .NET 8 monolithic service (`EnterpriseMcpAdvisor`) hosting the minimal Blazor chat UI, "
        "embedded Central MCP JSON-RPC 2.0 endpoint (`POST /mcp`), hybrid Knowledge Base engine, and background Govern -> Validate -> "
        "Approve -> Publish workflow APIs."
    )
    add_framed_diagram(
        doc,
        "02-Low-Level-Design.png",
        "Figure 3 — Low-Level Component Design (.NET 8 Services, MCP Tools & Azure Cloud Integrations)",
        "02-Low-Level-Design.drawio",
        width_in=6.65
    )

    add_styled_table(
        doc,
        ["Component", "Implementation", "Key Capability"],
        [
            ["Partner Portal & Chat UI", "Home.razor + app.css", "Unified .NET 8 portal with interactive Partner Tenant Health Check (OAuth 2.0 + PKCE dummy demo) + 1-page Advisor chat."],
            ["Partner Audit Engine", "PartnerLicenseAuditService.cs", "Simulates Planview ID OAuth 2.0 + PKCE consent, auto-expiring read-only tokens, 3a/3b/3c evidence merge & Bought vs. Used scoring."],
            ["Advisor Chat Engine", "PlanviewChatService.cs", "Typo-tolerant team sizing, budget estimation, tier comparisons & optional live Azure AI Foundry GPT-4.1 synthesis."],
            ["Central MCP Hub", "McpServerService.cs (/mcp)", "17 JSON-RPC 2.0 tools & KB resources consumed by GitHub Copilot, Claude Agent SDK, LangGraph & custom clients."],
            ["Public KB & Pipeline", "KnowledgeBaseService.cs + DeliveryWorkflowService.cs", "Hybrid BM25 + semantic search over 9 Planview products & enforced automated validation + human approval publish gates."],
        ],
        col_widths=[1.4, 1.85, 3.65],
        header_bg="0F172A"
    )

    add_framed_diagram(
        doc,
        "04-Govern-Validate-Approve-Publish-Flow.png",
        "Figure 4 — Govern -> Validate -> Approve -> Publish Lifecycle & Planview Value Flow",
        "04-Govern-Validate-Approve-Publish-Flow.drawio",
        width_in=6.65
    )

    doc.add_page_break()

    # ==================== SECTION 5: PARTNER LICENSE HEALTH & OAUTH 2.0 + PKCE ====================
    add_section_heading(doc, "5.", "Partner License Health & Upsell Agent (Multi-Tenant & OAuth 2.0 + PKCE)")
    add_body(
        doc,
        "For Planview partners (such as Malaysia delivery and licensing practices), Planview Anvi AI alone cannot audit across "
        "multiple customer accounts because Anvi operates strictly inside a single customer tenant. Below are the two complementary "
        "partner blueprints: Figure 5 shows the multi-tenant operating architecture and Anvi AI boundary across customer accounts, "
        "while Figure 6 details the zero-trust 4-step OAuth 2.0 + PKCE consent and Bought vs. Used reconciliation flow."
    )
    add_sub_heading(doc, "5.1 Multi-Tenant Partner License Health & Upsell Architecture (Malaysia)")
    add_framed_diagram(
        doc,
        "05-Partner-License-Audit-Agent.png",
        "Figure 5 — Multi-Tenant Partner License Health & Upsell Agent (External Audit Agent Outside Anvi AI)",
        "05-Partner-License-Audit-Agent.drawio",
        width_in=5.55
    )
    add_bullet(doc, "Anvi AI Boundary: ", "Planview Anvi AI operates inside each individual customer tenant on project/portfolio work data; it cannot see cross-customer entitlements or license admin metadata.")
    add_bullet(doc, "Isolated Multi-Tenant Runs: ", "The Partner Audit Coordinator fans out one isolated, read-only run per customer tenant combining Partner CRM entitlements, tenant admin APIs, and optional Anvi MCP signals.")

    doc.add_page_break()
    add_sub_heading(doc, "5.2 Zero-Trust 4-Step Tenant Health Check Flow (OAuth 2.0 + PKCE)")
    add_framed_diagram(
        doc,
        "06-Partner-OAuth-Health-Check-Flow.png",
        "Figure 6 — Partner Planview Tenant Health Check (OAuth 2.0 + PKCE -> 3a/3b/3c -> Bought vs. Used Report)",
        "06-Partner-OAuth-Health-Check-Flow.drawio",
        width_in=4.25
    )

    add_styled_table(
        doc,
        ["Step", "Component / Integration", "Data & Security Behavior"],
        [
            ["Step 1", "Partner Portal -> Planview ID (OAuth + PKCE)", "Customer Admin clicks 'Connect Planview Tenant & Run Health Check' via corporate SSO (Entra ID / Okta)."],
            ["Step 2", "Scoped Read-Only Access Token", "Admin approves read-only scopes; returns auto-expiring (15m) token with zero stored partner passwords."],
            ["Step 3a", "Planview Admin & Product REST APIs", "MCP Orchestrator fetches 90-day active logins, assigned FLEX/Full roles, and module records."],
            ["Step 3b", "Planview Anvi MCP Server (Optional)", "When licensed, evaluates strategic vs. basic task usage and portfolio maturity depth inside tenant."],
            ["Step 3c", "Your Partner CRM / Billing", "Loads contracted bought seats, license tiers, annual contract value (ACV), and renewal dates."],
            ["Step 4", "Compare Bought vs. Used Report", "Flags Unused 'Shelfware' Modules, Over-Licensed Users (downgrade savings), and Upsell Signals."],
        ],
        col_widths=[0.75, 2.30, 3.85],
        header_bg="1E3A8A"
    )

    add_sub_heading(doc, "5.3 Live .NET 8 Partner Health Check Portal Walkthrough (Dummy Data Demo)")
    add_body(
        doc,
        "The live .NET 8 portal includes an interactive Partner Health Check workspace preloaded with 3 realistic Malaysian "
        "enterprise dummy tenants (Financial Services, Telecommunications, and Energy & Industrial PMO). Selecting a customer and "
        "clicking 'Connect Planview Tenant & Run Health Check' walks live through the OAuth 2.0 + PKCE Planview ID consent screen, "
        "issues a simulated auto-expiring read-only token, executes the 3a/3b/3c MCP orchestrator trace, and renders the Bought vs. Used "
        "Optimization Report."
    )
    add_screenshot_pair(
        doc,
        "demo-partner-oauth.png",
        "Screen 3 — Step 1–2: Planview ID (Entra ID / Okta) OAuth 2.0 + PKCE Consent",
        "demo-partner-report.png",
        "Screen 4 — Step 3–4: Bought vs. Used Optimization Report (Dummy Bank Demo)",
    )
    add_bullet(doc, "Demo Tenant 1 — Kuala Lumpur Digital Bank ($318K ACV): ", "Uncovers $92,780/yr in recoverable waste (14% ProjectPlace & 12% Viz shelfware + 23 over-licensed seats) and $90,000/yr in Anvi AI & AdaptiveWork upsell signals.")
    add_bullet(doc, "Demo Tenant 2 — Selangor Telecom Engineering ($114K ACV): ", "Detects wrong product fit — 42 AgilePlace boards used as makeshift CapEx roadmaps — triggering a $95K Planview Portfolios upgrade + $26K Hub & $18K Anvi AI signals.")
    add_bullet(doc, "Demo Tenant 3 — Penang Energy & Industrial PMO ($245K ACV): ", "Identifies $41,170/yr in idle AdaptiveWork & read-only Portfolios FLEX seats to fund a $36K AgilePlace expansion for plant-automation squads.")
    add_callout(
        doc,
        "Pre-Production Validation Note (API & Scope Confirmation)",
        "The live portal uses simulated dummy customer data and representative read-only OAuth scopes for executive demonstration. "
        "Before connecting production customer tenants, confirm exact Planview ID OAuth 2.0 + PKCE client registration, product-specific "
        "read-only Admin REST/SOAP endpoints, and customer delegated-access governance with Planview Partner Engineering.",
        bg_hex="FFFBEB", border_hex="D97706"
    )

    doc.add_page_break()

    # ==================== SECTION 6: IMPLEMENTATION, TIMELINE, TEAM & COST ====================
    add_section_heading(doc, "6.", "12-Week Implementation Roadmap")
    add_styled_table(
        doc,
        ["Phase", "Timeline", "Key Deliverables", "Success Exit Gate"],
        [
            ["Phase 1: Foundation & Live Advisor", "Weeks 1 – 4", "Azure AI Foundry & Search provisioning, Planview Public KB ingestion, .NET 8 1-page Advisor & Central MCP v1.", "Live CTIO demo; >=95% citation groundedness; team sizing & budget estimator verified."],
            ["Phase 2: Governance & Publishing", "Weeks 5 – 8", "Entra ID SSO, APIM Edge, PII redaction, Automated Evaluation Suite, Human Approval Gate & Azure VM publish hook.", "Zero unapproved publishes; GitHub Copilot live via Central /mcp endpoint."],
            ["Phase 3: NV MSP & Multi-Connector", "Weeks 9 – 12", "Planview NV MSP SCIM provisioning APIs, Salesforce Hosted MCP & OutSystems AI SDLC connectors, FinOps monitoring.", "Production readiness sign-off across Planview, Salesforce & OutSystems."],
        ],
        col_widths=[1.5, 0.9, 2.7, 1.8],
        header_bg="047857"
    )

    add_section_heading(doc, "7.", "Delivery Team, Azure Investment & Risk Mitigation")
    add_sub_heading(doc, "Core Delivery Team (2.25 FTE)")
    add_styled_table(
        doc,
        ["Role", "FTE", "Primary Ownership"],
        [
            ["Lead Solution Architect", "0.50", "4-Layer MCP architecture, governance controls, Planview/Salesforce/OutSystems design & CTIO alignment."],
            ["Senior .NET 8 & AI Engineer", "1.00", "Blazor Advisor UI, Central MCP Server, Azure AI Foundry SDK integration, sizing logic & unit tests."],
            ["Azure Cloud & DevOps Engineer", "0.50", "Azure AI Search (Foundry IQ) pipeline, APIM/WAF, Entra ID, Key Vault, Monitor & Azure VM target."],
            ["Planview SME / QA Lead", "0.25", "Tier 1–3 licensing validation, golden evaluation prompts & executive UAT sign-off."],
            ["Total Core Delivery Team", "2.25", "Lean, senior pod delivering production MVP in 4 weeks and full multi-connector scale in 12 weeks."],
        ],
        col_widths=[1.85, 0.65, 4.4],
        header_bg="1E3A8A"
    )

    add_sub_heading(doc, "Estimated Monthly Azure Cloud Run-Rate (Production Pilot)")
    add_styled_table(
        doc,
        ["Azure Service", "Target SKU / Usage Profile", "Est. Monthly (USD)"],
        [
            ["Azure AI Foundry (GPT-4.1 + text-embedding-3-large)", "Pay-as-you-go (~5K–10K conversations/mo)", "$180 – $450"],
            ["Azure AI Search (Foundry IQ)", "Standard S1 + Semantic Reranker", "$250 – $350"],
            ["Azure App Service / Container Apps (.NET 8)", "P1v3 Managed Compute + APIM Developer/Basic", "$140 – $220"],
            ["Showcase Azure VM + Key Vault + Azure Monitor", "B2ms/D2s_v5 + App Insights + Log Analytics", "$95 – $180"],
            ["Total Estimated Monthly Azure Run-Rate", "All-in Governed Cloud Pilot", "$665 – $1,200 / mo"],
        ],
        col_widths=[2.7, 2.4, 1.8],
        header_bg="0F172A"
    )

    add_sub_heading(doc, "Key Risks & Mitigations")
    add_styled_table(
        doc,
        ["Risk", "Impact", "Built-In Mitigation"],
        [
            ["Pricing Hallucination", "High", "Strict KB grounding; indicative discovery ranges only; explicit quote-based disclaimer on all estimates."],
            ["Catalog Drift", "Medium", "Weekly SHA-256 delta crawl of public Planview URLs with architect review before index promotion."],
            ["Unapproved Publishing", "High", "Hard state-machine gate blocks Azure VM / Agent publish until automated validation + human sign-off."],
            ["Token Cost Spikes", "Low", "APIM rate limits, Cost Tracker FinOps alerts & deterministic fallback for routine catalog queries."],
        ],
        col_widths=[1.55, 0.75, 4.6],
        header_bg="334155"
    )

    # Executive Approval & Sign-Off Block
    add_sub_heading(doc, "Recommended Next Steps & Phase 1 Kickoff Sign-Off")
    add_callout(
        doc,
        "Immediate Decisions Needed to Start Week 1",
        "1. Approve Phase 1 kickoff (Weeks 1–4) with the 2.25 FTE pod and $665–$1,200/month Azure pilot allocation.\n"
        "2. Provision target Azure Subscription with Azure AI Foundry (GPT-4.1) and Azure AI Search (S1) quota.\n"
        "3. Confirm Planview Tier 1–3 discovery rules and initial golden test prompts with Practice Leadership.",
        bg_hex="F0FDF4", border_hex="059669"
    )

    add_styled_table(
        doc,
        ["Approver Role", "Name", "Decision / Signature", "Date"],
        [
            ["CTIO / Executive Sponsor", "", "Approved  [   ]    Revisions  [   ]", ""],
            ["Planview Practice Director", "", "Approved  [   ]    Revisions  [   ]", ""],
            ["Lead Solution Architect", "", "Prepared & Submitted", "Nov 2026"],
        ],
        col_widths=[1.9, 1.7, 2.2, 1.1],
        header_bg="0F172A"
    )

    out_path = DOCS_DIR / "Solution-Proposal-Enterprise-MCP-Agentic-Advisor.docx"
    doc.save(str(out_path))
    print(f"Generated polished Word Solution Proposal: {out_path}")


if __name__ == "__main__":
    build_proposal()
