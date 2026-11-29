#!/usr/bin/env python3
"""
Generates 4 native Draw.io (.drawio) XML diagrams and renders matching high-resolution PNGs
using headless Google Chrome so both editable .drawio files and embedded Word/PPTX/Blazor images
share identical layout, typography, and visual clarity.
"""

import html
import os
import subprocess
import textwrap
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DIAGRAMS_DIR = ROOT / "diagrams"
RENDERED_DIR = DIAGRAMS_DIR / "rendered"
DIAGRAMS_DIR.mkdir(parents=True, exist_ok=True)
RENDERED_DIR.mkdir(parents=True, exist_ok=True)


class DiagramBuilder:
    def __init__(self, name: str, title: str, subtitle: str, width: int = 1600, height: int = 960):
        self.name = name
        self.title = title
        self.subtitle = subtitle
        self.width = width
        self.height = height
        self.groups = []
        self.nodes = []
        self.edges = []
        self._id = 10

    def _next_id(self) -> str:
        self._id += 1
        return f"cell_{self._id}"

    def add_group(self, x, y, w, h, title, fill="#F8FAFC", stroke="#CBD5E1", header_fill="#1E293B", title_color="#FFFFFF"):
        gid = self._next_id()
        self.groups.append({
            "id": gid, "x": x, "y": y, "w": w, "h": h,
            "title": title, "fill": fill, "stroke": stroke,
            "header_fill": header_fill, "title_color": title_color
        })
        return gid

    def add_node(self, x, y, w, h, title, body="", fill="#FFFFFF", stroke="#2563EB",
                 title_color="#0F172A", body_color="#334155", badge="", badge_fill="#2563EB"):
        nid = self._next_id()
        self.nodes.append({
            "id": nid, "x": x, "y": y, "w": w, "h": h,
            "title": title, "body": body, "fill": fill, "stroke": stroke,
            "title_color": title_color, "body_color": body_color,
            "badge": badge, "badge_fill": badge_fill
        })
        return nid

    def add_edge(self, src_id, dst_id, label="", color="#475569", dashed=False,
                 src_side="right", dst_side="left", waypoints=None):
        eid = self._next_id()
        self.edges.append({
            "id": eid, "src": src_id, "dst": dst_id, "label": label,
            "color": color, "dashed": dashed,
            "src_side": src_side, "dst_side": dst_side,
            "waypoints": waypoints or []
        })
        return eid

    def _anchor(self, item, side):
        x, y, w, h = item["x"], item["y"], item["w"], item["h"]
        if side == "right":
            return (x + w, y + h / 2)
        if side == "left":
            return (x, y + h / 2)
        if side == "top":
            return (x + w / 2, y)
        if side == "bottom":
            return (x + w / 2, y + h)
        return (x + w / 2, y + h / 2)

    def _find_item(self, item_id):
        for n in self.nodes:
            if n["id"] == item_id:
                return n
        for g in self.groups:
            if g["id"] == item_id:
                return g
        raise KeyError(item_id)

    def to_drawio_xml(self) -> str:
        mxfile = ET.Element("mxfile", host="app.diagrams.net", modified="2026-11-29T12:00:00.000Z",
                            agent="EnterpriseMcpAdvisor", version="24.7.17", type="device")
        diagram = ET.SubElement(mxfile, "diagram", id=self.name, name=self.title)
        model = ET.SubElement(diagram, "mxGraphModel", dx="1422", dy="800", grid="1", gridSize="10",
                              guides="1", tooltips="1", connect="1", arrows="1", fold="1",
                              page="1", pageScale="1", pageWidth=str(self.width), pageHeight=str(self.height),
                              math="0", shadow="0")
        root = ET.SubElement(model, "root")
        ET.SubElement(root, "mxCell", id="0")
        ET.SubElement(root, "mxCell", id="1", parent="0")

        # Title Banner
        banner_id = self._next_id()
        banner = ET.SubElement(
            root, "mxCell", id=banner_id,
            value=f"<b>{html.escape(self.title)}</b><br/><font style='font-size:12px;color:#CBD5E1'>{html.escape(self.subtitle)}</font>",
            style="rounded=1;whiteSpace=wrap;html=1;fillColor=#0F172A;strokeColor=#1E293B;fontColor=#FFFFFF;fontSize=18;align=left;spacingLeft=20;verticalAlign=middle;",
            vertex="1", parent="1"
        )
        ET.SubElement(banner, "mxGeometry", x="24", y="16", width=str(self.width - 48), height="64", **{"as": "geometry"})

        # Groups (swimlanes)
        for g in self.groups:
            style = (f"swimlane;startSize=34;rounded=1;arcSize=8;whiteSpace=wrap;html=1;"
                     f"fillColor={g['header_fill']};strokeColor={g['stroke']};strokeWidth=1.5;"
                     f"fontColor={g['title_color']};fontStyle=1;fontSize=13;swimlaneFillColor={g['fill']};")
            c = ET.SubElement(root, "mxCell", id=g["id"], value=html.escape(g["title"]),
                              style=style, vertex="1", parent="1")
            ET.SubElement(c, "mxGeometry", x=str(g["x"]), y=str(g["y"]), width=str(g["w"]), height=str(g["h"]), **{"as": "geometry"})

        # Nodes
        for n in self.nodes:
            badge_html = f"<div style='font-size:10px;font-weight:700;color:{n['badge_fill']};text-transform:uppercase;margin-bottom:2px'>{html.escape(n['badge'])}</div>" if n["badge"] else ""
            body_html = f"<div style='font-size:11px;color:{n['body_color']};margin-top:4px;line-height:1.3'>{html.escape(n['body']).replace(chr(10), '<br/>')}</div>" if n["body"] else ""
            val = f"{badge_html}<div style='font-size:13px;font-weight:700;color:{n['title_color']}'>{html.escape(n['title'])}</div>{body_html}"
            style = (f"rounded=1;arcSize=10;whiteSpace=wrap;html=1;fillColor={n['fill']};"
                     f"strokeColor={n['stroke']};strokeWidth=2;align=left;verticalAlign=top;"
                     f"spacingLeft=10;spacingRight=10;spacingTop=8;spacingBottom=6;shadow=1;")
            c = ET.SubElement(root, "mxCell", id=n["id"], value=val, style=style, vertex="1", parent="1")
            ET.SubElement(c, "mxGeometry", x=str(n["x"]), y=str(n["y"]), width=str(n["w"]), height=str(n["h"]), **{"as": "geometry"})

        # Edges
        exit_map = {"right": "exitX=1;exitY=0.5;exitDx=0;exitDy=0;", "left": "exitX=0;exitY=0.5;exitDx=0;exitDy=0;",
                    "top": "exitX=0.5;exitY=0;exitDx=0;exitDy=0;", "bottom": "exitX=0.5;exitY=1;exitDx=0;exitDy=0;"}
        entry_map = {"right": "entryX=1;entryY=0.5;entryDx=0;entryDy=0;", "left": "entryX=0;entryY=0.5;entryDx=0;entryDy=0;",
                     "top": "entryX=0.5;entryY=0;entryDx=0;entryDy=0;", "bottom": "entryX=0.5;entryY=1;entryDx=0;entryDy=0;"}
        for e in self.edges:
            dash = "dashed=1;dashPattern=6 4;" if e["dashed"] else ""
            style = (f"edgeStyle=orthogonalEdgeStyle;rounded=1;orthogonalLoop=1;jettySize=auto;html=1;"
                     f"strokeColor={e['color']};strokeWidth=2;endArrow=block;endFill=1;fontSize=11;"
                     f"fontColor=#1E293B;labelBackgroundColor=#FFFFFF;{dash}"
                     f"{exit_map[e['src_side']]}{entry_map[e['dst_side']]}")
            c = ET.SubElement(root, "mxCell", id=e["id"], value=html.escape(e["label"]),
                              style=style, edge="1", parent="1", source=e["src"], target=e["dst"])
            geom = ET.SubElement(c, "mxGeometry", relative="1", **{"as": "geometry"})
            if e["waypoints"]:
                arr = ET.SubElement(geom, "Array", **{"as": "points"})
                for wx, wy in e["waypoints"]:
                    ET.SubElement(arr, "mxPoint", x=str(wx), y=str(wy))

        ET.indent(mxfile, space="  ")
        return '<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(mxfile, encoding="unicode")

    def to_html_svg(self) -> str:
        """Build an exact, crystal-clear SVG inside HTML for headless Chrome high-DPI PNG rendering."""
        parts = [
            f'<!DOCTYPE html><html><head><meta charset="utf-8"><style>'
            f'*{{box-sizing:border-box;margin:0;padding:0;font-family:"Segoe UI",-apple-system,BlinkMacSystemFont,Roboto,Helvetica,Arial,sans-serif;}}'
            f'body{{background:#FFFFFF;width:{self.width}px;height:{self.height}px;overflow:hidden;}}'
            f'</style></head><body>',
            f'<svg xmlns="http://www.w3.org/2000/svg" width="{self.width}" height="{self.height}" viewBox="0 0 {self.width} {self.height}">',
            '<defs>',
            '<filter id="shadow" x="-5%" y="-5%" width="110%" height="115%">'
            '<feDropShadow dx="0" dy="3" stdDeviation="4" flood-color="#0F172A" flood-opacity="0.09"/></filter>',
            '<linearGradient id="bannerGrad" x1="0%" y1="0%" x2="100%" y2="0%">'
            '<stop offset="0%" stop-color="#0F172A"/><stop offset="60%" stop-color="#1E3A5F"/><stop offset="100%" stop-color="#0F172A"/></linearGradient>',
        ]
        # Colored arrow markers
        marker_colors = sorted(set(e["color"] for e in self.edges))
        for idx, col in enumerate(marker_colors):
            mid = f"arrow_{idx}"
            parts.append(
                f'<marker id="{mid}" viewBox="0 0 10 10" refX="8.5" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">'
                f'<path d="M 0 1 L 10 5 L 0 9 z" fill="{col}"/></marker>'
            )
        color_to_marker = {col: f"arrow_{idx}" for idx, col in enumerate(marker_colors)}
        parts.append('</defs>')

        # Canvas background with subtle dot grid
        parts.append(f'<rect x="0" y="0" width="{self.width}" height="{self.height}" fill="#F8FAFC"/>')

        # Top Banner
        parts.append(f'<rect x="24" y="16" width="{self.width - 48}" height="68" rx="12" fill="url(#bannerGrad)" filter="url(#shadow)"/>')
        parts.append(f'<text x="48" y="45" fill="#FFFFFF" font-size="21" font-weight="700">{html.escape(self.title)}</text>')
        parts.append(f'<text x="48" y="68" fill="#CBD5E1" font-size="13" font-weight="400">{html.escape(self.subtitle)}</text>')
        parts.append(f'<rect x="{self.width - 210}" y="34" width="164" height="30" rx="15" fill="#2563EB" opacity="0.28" stroke="#60A5FA" stroke-width="1"/>')
        parts.append(f'<text x="{self.width - 128}" y="54" text-anchor="middle" fill="#E0F2FE" font-size="11.5" font-weight="600">Draw.io Native Architecture</text>')

        # Groups
        for g in self.groups:
            x, y, w, h = g["x"], g["y"], g["w"], g["h"]
            parts.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="12" fill="{g["fill"]}" stroke="{g["stroke"]}" stroke-width="1.6"/>')
            parts.append(f'<path d="M {x+12} {y} H {x+w-12} Q {x+w} {y} {x+w} {y+12} V {y+34} H {x} V {y+12} Q {x} {y} {x+12} {y} Z" fill="{g["header_fill"]}"/>')
            parts.append(f'<text x="{x+14}" y="{y+22}" fill="{g["title_color"]}" font-size="13" font-weight="700">{html.escape(g["title"])}</text>')

        # Edges pass 1: Paths (drawn behind nodes for clean arrowheads)
        label_overlays = []
        for e in self.edges:
            src = self._find_item(e["src"])
            dst = self._find_item(e["dst"])
            sx, sy = self._anchor(src, e["src_side"])
            dx, dy = self._anchor(dst, e["dst_side"])
            pts = [(sx, sy)]
            if e["waypoints"]:
                pts.extend(e["waypoints"])
            else:
                if e["src_side"] in ("right", "left") and e["dst_side"] in ("right", "left"):
                    mx = (sx + dx) / 2
                    pts.extend([(mx, sy), (mx, dy)])
                elif e["src_side"] in ("top", "bottom") and e["dst_side"] in ("top", "bottom"):
                    my = (sy + dy) / 2
                    pts.extend([(sx, my), (dx, my)])
                else:
                    pts.append((dx, sy))
            pts.append((dx, dy))
            d_str = "M " + " L ".join(f"{px:.1f} {py:.1f}" for px, py in pts)
            dash_attr = ' stroke-dasharray="7,5"' if e["dashed"] else ""
            parts.append(
                f'<path d="{d_str}" fill="none" stroke="{e["color"]}" stroke-width="2.2"{dash_attr} '
                f'stroke-linejoin="round" marker-end="url(#{color_to_marker[e["color"]]})"/>'
            )
            if e["label"]:
                # Place label at midpoint of the middle/longest clean segment
                if len(pts) == 4:
                    # For Z-shaped connector, place at center of the middle segment or first clear point
                    lx = (pts[1][0] + pts[2][0]) / 2
                    ly = (pts[1][1] + pts[2][1]) / 2
                else:
                    best_seg = max(range(len(pts) - 1), key=lambda i: abs(pts[i+1][0] - pts[i][0]) + abs(pts[i+1][1] - pts[i][1]))
                    lx = (pts[best_seg][0] + pts[best_seg+1][0]) / 2
                    ly = (pts[best_seg][1] + pts[best_seg+1][1]) / 2
                lw = max(48, len(e["label"]) * 6.0 + 14)
                label_overlays.append((lx, ly, lw, e["color"], e["label"]))

        # Nodes
        for n in self.nodes:
            x, y, w, h = n["x"], n["y"], n["w"], n["h"]
            parts.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="10" fill="{n["fill"]}" stroke="{n["stroke"]}" stroke-width="2" filter="url(#shadow)"/>')
            # Left accent strip
            parts.append(f'<rect x="{x}" y="{y+8}" width="4.5" height="{h-16}" rx="2" fill="{n["stroke"]}"/>')
            cy = y + 18
            if n["badge"]:
                bw = min(w - 28, len(n["badge"]) * 6.4 + 14)
                parts.append(f'<rect x="{x+14}" y="{y+9}" width="{bw:.1f}" height="18" rx="4" fill="{n["badge_fill"]}" opacity="0.14"/>')
                parts.append(f'<text x="{x+20}" y="{y+21.5}" fill="{n["badge_fill"]}" font-size="10" font-weight="700">{html.escape(n["badge"])}</text>')
                cy = y + 43
            else:
                cy = y + 25
            # Title (wrap if long)
            max_title_chars = max(18, int((w - 26) / 7.6))
            for tline in textwrap.wrap(n["title"], width=max_title_chars)[:2]:
                parts.append(f'<text x="{x+14}" y="{cy}" fill="{n["title_color"]}" font-size="13.5" font-weight="700">{html.escape(tline)}</text>')
                cy += 17
            if n["body"]:
                cy += 2
                max_body_chars = max(22, int((w - 26) / 6.2))
                for raw_line in n["body"].split("\n"):
                    for bline in textwrap.wrap(raw_line, width=max_body_chars):
                        if cy > y + h - 7:
                            break
                        parts.append(f'<text x="{x+14}" y="{cy}" fill="{n["body_color"]}" font-size="11.2" font-weight="400">{html.escape(bline)}</text>')
                        cy += 14.5

        # Edges pass 2: Crisp label pills rendered cleanly on top
        for lx, ly, lw, col, lbl in label_overlays:
            parts.append(f'<rect x="{lx - lw/2:.1f}" y="{ly - 10:.1f}" width="{lw:.1f}" height="20" rx="6" fill="#FFFFFF" stroke="{col}" stroke-width="1.2" filter="url(#shadow)"/>')
            parts.append(f'<text x="{lx:.1f}" y="{ly + 3.5:.1f}" text-anchor="middle" fill="#0F172A" font-size="10.2" font-weight="700">{html.escape(lbl)}</text>')

        parts.append('</svg></body></html>')
        return "\n".join(parts)

    def save_and_render(self):
        drawio_path = DIAGRAMS_DIR / f"{self.name}.drawio"
        drawio_path.write_text(self.to_drawio_xml(), encoding="utf-8")

        html_path = Path(f"/tmp/{self.name}.html")
        png_path = RENDERED_DIR / f"{self.name}.png"
        html_path.write_text(self.to_html_svg(), encoding="utf-8")

        chrome_bin = "/usr/bin/google-chrome-stable" if os.path.exists("/usr/bin/google-chrome-stable") else "google-chrome"
        cmd = [
            chrome_bin,
            "--headless=new",
            "--no-sandbox",
            "--disable-gpu",
            "--disable-dev-shm-usage",
            "--hide-scrollbars",
            "--user-data-dir=/tmp/chrome-diagram-render",
            "--force-device-scale-factor=2",
            f"--window-size={self.width},{self.height}",
            f"--screenshot={png_path}",
            f"file://{html_path}"
        ]
        subprocess.run(cmd, check=True, timeout=30, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        print(f"Generated {drawio_path.name} and rendered {png_path.name}")


def build_hld():
    d = DiagramBuilder(
        "01-High-Level-Architecture",
        "High-Level Architecture — Enterprise MCP Agentic Advisory & Automation Platform",
        "Unified MCP Front-Door on Microsoft .NET 8 + Azure AI Foundry + Foundry IQ (Azure AI Search) across Planview, Salesforce & OutSystems",
        width=1620, height=960
    )

    # Column 1: Any MCP Client
    d.add_group(24, 104, 290, 665, "1. Any MCP Client (Consumers)", fill="#EFF6FF", stroke="#93C5FD", header_fill="#1D4ED8")
    c_blazor = d.add_node(44, 156, 250, 128, "Blazor .NET 8 Executive SPA",
                          "One-page monolithic portal for CTIO/CEO demos, Planview Discovery & Tier Advisor, and live MCP Playground.",
                          stroke="#2563EB", badge="DEMO FRONT-END", badge_fill="#1D4ED8")
    c_m365 = d.add_node(44, 304, 250, 120, "Microsoft Copilot & Teams",
                        "Enterprise business users & executives invoking Planview / Salesforce advisory directly inside M365.",
                        stroke="#2563EB", badge="ENTERPRISE CHANNEL", badge_fill="#1D4ED8")
    c_ide = d.add_node(44, 444, 250, 120, "AI IDEs & MCP Desktop Clients",
                       "Cursor, VS Code, Claude Desktop & Custom AI Agents consuming standard MCP JSON-RPC tools.",
                       stroke="#2563EB", badge="DEVELOPER / AI SDLC", badge_fill="#1D4ED8")
    c_cust = d.add_node(44, 584, 250, 140, "Customer Self-Service Portal",
                        "New & existing Planview customers entering requirements to discover optimal product mix & tiers.",
                        stroke="#2563EB", badge="EXTERNAL ADVISOR", badge_fill="#1D4ED8")

    # Column 2: Unified MCP Front-Door (.NET 8)
    d.add_group(354, 104, 340, 665, "2. Unified MCP Front-Door (.NET 8)", fill="#F0FDF4", stroke="#86EFAC", header_fill="#047857")
    mcp_ep = d.add_node(374, 156, 300, 145, "MCP Server Gateway (/mcp)",
                        "Standards-compliant JSON-RPC 2.0 & Streamable HTTP/SSE endpoint exposing tools/list, tools/call & resources/read to any client.",
                        stroke="#059669", badge="PROTOCOL FRONT-DOOR", badge_fill="#047857")
    mcp_auth = d.add_node(374, 326, 300, 145, "Entra ID Auth, RBAC & NV MSP Router",
                          "OAuth2/OIDC token validation, tenant isolation, NV MSP user-creation governance, rate limits & human-in-the-loop approval gates.",
                          stroke="#059669", badge="SECURITY & GOVERNANCE", badge_fill="#047857")
    mcp_orch = d.add_node(374, 496, 300, 228, "Connector & Workflow Orchestrator",
                          "Routes Advisory queries (Phase 1) and Agentic API actions (Phase 2) cleanly across Planview, Salesforce & OutSystems.\n• Schema validation & audit logs\n• Circuit breaker & retry policies\n• Cross-connector workflows (e.g. Deal -> Project)",
                          stroke="#059669", badge=".NET 8 CORE ENGINE", badge_fill="#047857")

    # Column 3: Microsoft Azure AI Foundry & AI Search
    d.add_group(734, 104, 410, 665, "3. Microsoft Azure AI Foundry & Search", fill="#F5F3FF", stroke="#C4B5FD", header_fill="#6D28D9")
    ai_agent = d.add_node(754, 156, 370, 165, "Azure AI Foundry Agent Service",
                          "Model router hosting gpt-4.1 & gpt-4.1-mini.\nExecutes multi-step reasoning, tool selection, Foundry Toolbox federation, prompt guardrails & citation grounding.",
                          stroke="#7C3AED", badge="REASONING & LLM MODELS", badge_fill="#6D28D9")
    ai_search = d.add_node(754, 344, 370, 180, "Foundry IQ (Azure AI Search)",
                           "Hybrid Vector (HNSW 3072-dim text-embedding-3-large) + BM25 Keyword + Semantic Reranker.\nIndexes Planview public catalog, pricing discovery rules, Salesforce & OutSystems KB via MCP retrieve tool.",
                           stroke="#7C3AED", badge="HYBRID RAG KNOWLEDGE BASE", badge_fill="#6D28D9")
    ai_score = d.add_node(754, 546, 370, 178, "Advisory & NV Fit Scoring Engine",
                          "Deterministic + LLM hybrid recommendation engine:\n• Maps Planning -> Execution -> Resources -> Outcome\n• Scores Capability, Attention, Focus & NV AI Agent\n• Recommends Tier 1 Basic / Tier 2 Advanced / Tier 3 Enterprise",
                          stroke="#7C3AED", badge="DECISION INTELLIGENCE", badge_fill="#6D28D9")

    # Column 4: 3 Enterprise Connectors
    d.add_group(1184, 104, 412, 665, "4. Three Enterprise Connectors (Advisory + Agentic)", fill="#FFF7ED", stroke="#FDBA74", header_fill="#C2410C")
    conn_pv = d.add_node(1204, 156, 372, 180, "Connector 1: Planview",
                         "Phase 1 Advisory: Portfolios, AdaptiveWork, PPM Pro, ProjectPlace, AgilePlace, Viz, Hub & Anvi AI licensing.\nPhase 2 Agentic: Cloud REST/OData APIs, NV MSP automated user creation, live budgets & global resource capacity.",
                         stroke="#EA580C", badge="PRIORITY #1 — PLANVIEW", badge_fill="#C2410C")
    conn_sf = d.add_node(1204, 356, 372, 172, "Connector 2: Salesforce",
                         "Phase 1 Advisory: Cloud/Edition sizing & Agentforce ROI.\nPhase 2 Agentic: Salesforce Hosted MCP Servers (GA), Flow & Apex automation, CRM updates & Won-Deal -> Planview project sync.",
                         stroke="#0284C7", badge="CONNECTOR #2 — CRM AGENT", badge_fill="#0369A1")
    conn_os = d.add_node(1204, 548, 372, 176, "Connector 3: OutSystems (AI SDLC)",
                         "Phase 1 Advisory: ODC/O11 & AI SDLC readiness.\nPhase 2 Agentic: OutSystems Mentor, Agent Workbench & Enterprise Context Graph via custom .NET 8 MCP bridge for AI-driven SDLC.",
                         stroke="#DC2626", badge="CONNECTOR #3 — AI SDLC", badge_fill="#B91C1C")

    # Bottom Cross-Cutting Governance Band
    d.add_group(24, 792, 1572, 146, "5. Enterprise Security, Observability & NV MSP Control Plane", fill="#F1F5F9", stroke="#94A3B8", header_fill="#334155")
    d.add_node(44, 838, 360, 84, "Azure Key Vault & Managed Identity",
               "Zero hardcoded secrets; DefaultAzureCredential for Foundry, Search & Connector OAuth tokens.", stroke="#475569")
    d.add_node(426, 838, 365, 84, "OpenTelemetry & Application Insights",
               "End-to-end traces across MCP calls, LLM tokens, RAG citations, latency & connector API health.", stroke="#475569")
    d.add_node(813, 838, 365, 84, "NV MSP Multi-Tenant Provisioning",
               "Automated customer onboarding, Planview role/FLEX license allocation & usage telemetry.", stroke="#475569")
    d.add_node(1200, 838, 376, 84, "AI Guardrails & Human-in-the-Loop",
               "PII redaction, citation enforcement, write-action confirmation & full audit compliance.", stroke="#475569")

    # Edges
    d.add_edge(c_blazor, mcp_ep, "MCP / SignalR", color="#2563EB")
    d.add_edge(c_m365, mcp_ep, "MCP HTTP", color="#2563EB")
    d.add_edge(c_ide, mcp_ep, "JSON-RPC 2.0", color="#2563EB")
    d.add_edge(c_cust, mcp_auth, "OIDC / HTTPS", color="#2563EB")

    d.add_edge(mcp_ep, mcp_auth, "Validate", color="#059669", src_side="bottom", dst_side="top")
    d.add_edge(mcp_auth, mcp_orch, "Authorized Context", color="#059669", src_side="bottom", dst_side="top")

    d.add_edge(mcp_orch, ai_agent, "Foundry SDK", color="#7C3AED")
    d.add_edge(ai_agent, ai_search, "knowledge_base_retrieve", color="#7C3AED", src_side="bottom", dst_side="top")
    d.add_edge(ai_search, ai_score, "Grounded Chunks", color="#7C3AED", src_side="bottom", dst_side="top")

    d.add_edge(ai_agent, conn_pv, "MCP Tools / REST", color="#EA580C")
    d.add_edge(ai_agent, conn_sf, "Hosted MCP / Flow", color="#0284C7")
    d.add_edge(ai_score, conn_os, "AI SDLC Bridge", color="#DC2626")

    d.save_and_render()


def build_lld():
    d = DiagramBuilder(
        "02-Low-Level-Design",
        "Low-Level Design (LLD) — .NET 8 Monolithic Blazor + Embedded MCP Server",
        "Internal class boundaries, DI service contracts, JSON-RPC 2.0 protocol pipeline, hybrid search & connector adapters in EnterpriseMcpAdvisor (.NET 8)",
        width=1620, height=960
    )

    # Layer 1: Presentation & Protocol Endpoints
    d.add_group(24, 104, 1572, 175, "Layer 1 — ASP.NET Core 8 Host, Blazor Interactive Server SPA & Protocol Endpoints (Program.cs)", fill="#EFF6FF", stroke="#93C5FD", header_fill="#1E40AF")
    ep_spa = d.add_node(44, 150, 365, 112, "Home.razor (Single-Page Blazor SPA)",
                        "Unified executive workspace: Advisory Intake, Live Chat, Fit Scorecard, MCP Inspector, KB Pipeline & Architecture Blueprint.",
                        stroke="#2563EB", badge="BLAZOR .NET 8", badge_fill="#1E40AF")
    ep_mcp = d.add_node(432, 150, 365, 112, "POST /mcp (MCP JSON-RPC 2.0 Endpoint)",
                        "Handles initialize, tools/list, tools/call, resources/list & resources/read. Compatible with any external MCP client.",
                        stroke="#059669", badge="MCP PROTOCOL", badge_fill="#047857")
    ep_api = d.add_node(820, 150, 365, 112, "REST Advisory & KB APIs (/api/*)",
                        "GET /api/health, POST /api/advise, GET /api/kb/search, POST /api/kb/ingest, GET /api/downloads/{doc}.",
                        stroke="#0284C7", badge="MINIMAL APIS", badge_fill="#0369A1")
    ep_auth = d.add_node(1208, 150, 368, 112, "Middleware, Telemetry & Configuration",
                         "IOptions<FoundryOptions>, IOptions<AzureSearchOptions>, Structured Logging, CORS & Entra ID JWT hook.",
                         stroke="#475569", badge="CROSS-CUTTING", badge_fill="#334155")

    # Layer 2: Core Application Services (.NET 8 DI Container)
    d.add_group(24, 304, 1572, 235, "Layer 2 — Core Domain & Orchestration Services (Singleton / Scoped .NET 8 Services)", fill="#F5F3FF", stroke="#C4B5FD", header_fill="#5B21B6")
    svc_mcp = d.add_node(44, 352, 360, 168, "McpServerService",
                         "• Registers 10 typed MCP Tools across 3 connectors\n• Exposes KB & Architecture as MCP Resources\n• Dispatches JSON-RPC 2.0 requests\n• Logs live request/response payloads for Inspector UI",
                         stroke="#7C3AED", badge="PROTOCOL ENGINE", badge_fill="#5B21B6")
    svc_adv = d.add_node(426, 352, 370, 168, "AdvisoryEngineService",
                         "• Analyzes customer requirements (New vs Existing)\n• Runs Hybrid KB Retrieval + Tier 1/2/3 Classifier\n• Computes Capability/Attention/Focus/NV AI Agent scores\n• Calls Azure AI Foundry LLM when configured (fallback local)",
                         stroke="#7C3AED", badge="ADVISORY BRAIN", badge_fill="#5B21B6")
    svc_kb = d.add_node(818, 352, 365, 168, "KnowledgeBaseService",
                        "• Loads planview-public-kb.json & connectors-kb.json\n• Builds tokenized BM25 + semantic keyword vectors\n• Simulates 5-stage Azure AI Search ingestion pipeline\n• Returns grounded chunks with official Planview URLs",
                        stroke="#7C3AED", badge="RAG & KB SERVICE", badge_fill="#5B21B6")
    svc_conn = d.add_node(1205, 352, 371, 168, "ConnectorOrchestratorService",
                          "• Implements IEnterpriseConnector strategy pattern\n• Switches cleanly between Advisory & Agentic API mode\n• Executes NV MSP User Provisioning, SF Flows & OS SDLC\n• Enforces RBAC scope & dry-run / approval validation",
                          stroke="#7C3AED", badge="CONNECTOR ROUTER", badge_fill="#5B21B6")

    # Layer 3: Domain Models & Pluggable Adapters
    d.add_group(24, 566, 760, 368, "Layer 3A — Domain Models & Scoring Rules (Models/DomainModels.cs)", fill="#F0FDF4", stroke="#86EFAC", header_fill="#065F46")
    m_req = d.add_node(44, 614, 345, 140, "CustomerAdvisoryRequest & FitScorecard",
                       "• ConnectorTarget (Planview | Salesforce | OutSystems)\n• CustomerType (New | Existing), UserCount, Priorities\n• FitScorecard: Capability, Attention, Focus, NvAiAgent (0–100)\n• NvMspProvisioningReadiness & Executive Visibility Flags",
                       stroke="#059669", badge="INPUT & SCORING", badge_fill="#065F46")
    m_rec = d.add_node(412, 614, 352, 140, "AdvisoryRecommendationResult",
                       "• RecommendedTier (Tier 1 Basic / 2 Advanced / 3 Enterprise)\n• MatchedProducts[], LicensingSummary, DiscoveryPricing\n• LifecycleCoverage (Planning -> Execution -> Resources -> Outcome)\n• Citations[], AgenticNextActions[], ConfidenceScore",
                       stroke="#059669", badge="ADVISORY OUTPUT", badge_fill="#065F46")
    m_mcp = d.add_node(44, 774, 720, 140, "McpJsonRpcRequest / McpJsonRpcResponse / McpToolDescriptor / KbIngestionRun",
                       "Strongly-typed System.Text.Json DTOs representing MCP 2025/2026 specification envelopes, JSON Schema input definitions for tools, KB chunk records, and ingestion pipeline telemetry metrics.",
                       stroke="#059669", badge="PROTOCOL & PIPELINE DTOS", badge_fill="#065F46")

    d.add_group(808, 566, 788, 368, "Layer 3B — Cloud AI SDKs & External Connector Adapters", fill="#FFF7ED", stroke="#FDBA74", header_fill="#9A3412")
    ad_azure = d.add_node(828, 614, 360, 140, "Azure AI Foundry & AI Search Adapters",
                          "• Azure.AI.Projects / Azure.AI.OpenAI (gpt-4.1, text-embedding-3-large)\n• Azure.Search.Documents (Hybrid Vector + Semantic Rerank)\n• Auto-detects live Azure credentials vs local demo engine",
                          stroke="#EA580C", badge="AZURE AI CLOUD", badge_fill="#9A3412")
    ad_pv = d.add_node(1208, 614, 368, 140, "Planview Cloud & NV MSP Adapter",
                       "• REST/OData: Portfolios, AdaptiveWork, PPM Pro, Viz, Hub\n• Planview Admin SCIM API: Automated NV MSP user creation\n• Planview Anvi AAU usage & budget variance queries",
                       stroke="#EA580C", badge="PLANVIEW API", badge_fill="#9A3412")
    ad_sf = d.add_node(828, 774, 360, 140, "Salesforce Hosted MCP & Flow Adapter",
                       "• Connects to Salesforce Hosted MCP Server (GA)\n• Invokes Opportunity/Case Flows & Apex Actions\n• Bridges Closed-Won Opportunities to Planview Projects",
                       stroke="#0284C7", badge="SALESFORCE API", badge_fill="#0369A1")
    ad_os = d.add_node(1208, 774, 368, 140, "OutSystems AI SDLC & Mentor Bridge",
                       "• Bridges MCP tools to OutSystems ODC REST APIs\n• Generates Entities/Screens/Logic specs via Mentor patterns\n• Runs Agent Guardrails & CI/CD DevOps readiness checks",
                       stroke="#DC2626", badge="OUTSYSTEMS API", badge_fill="#B91C1C")

    # Clean vertical connections
    d.add_edge(ep_spa, svc_adv, "Invoke Advisor", color="#2563EB", src_side="bottom", dst_side="top")
    d.add_edge(ep_mcp, svc_mcp, "JSON-RPC", color="#059669", src_side="bottom", dst_side="top")
    d.add_edge(ep_api, svc_kb, "Search / Ingest", color="#0284C7", src_side="bottom", dst_side="top")
    d.add_edge(svc_mcp, svc_adv, "Delegate", color="#7C3AED")
    d.add_edge(svc_adv, svc_kb, "Retrieve KB", color="#7C3AED")
    d.add_edge(svc_kb, svc_conn, "Tool Context", color="#7C3AED")
    d.add_edge(svc_adv, m_rec, "Build Result", color="#059669", src_side="bottom", dst_side="top")
    d.add_edge(svc_kb, ad_azure, "Azure Search SDK", color="#EA580C", src_side="bottom", dst_side="top")
    d.add_edge(svc_conn, ad_pv, "Planview / SF / OS", color="#EA580C", src_side="bottom", dst_side="top")

    d.save_and_render()


def build_kb_pipeline():
    d = DiagramBuilder(
        "03-Knowledge-Base-Pipeline",
        "Knowledge Base Construction & Continuous Indexing Flow — Planview Public Listings",
        "End-to-end automated pipeline transforming Planview public listings, licensing docs & director guidance into Azure AI Search (Foundry IQ) hybrid vectors",
        width=1620, height=900
    )

    # Top Row: 5 Sequential Stages
    d.add_group(24, 104, 286, 510, "Stage 1: Data Sources", fill="#EFF6FF", stroke="#93C5FD", header_fill="#1D4ED8")
    s1_a = d.add_node(42, 156, 250, 102, "Planview.com Public Catalog",
                      "Portfolios, AdaptiveWork, PPM Pro, ProjectPlace, AgilePlace, Viz, Hub product & pricing pages.", stroke="#2563EB", badge="PUBLIC WEB", badge_fill="#1D4ED8")
    s1_b = d.add_node(42, 274, 250, 102, "Planview Success Center",
                      "Planview Anvi AI (AAUs), Planview.Me role-based use cases, Hub supported cloud connectors.", stroke="#2563EB", badge="OFFICIAL DOCS", badge_fill="#1D4ED8")
    s1_c = d.add_node(42, 392, 250, 95, "Authorized Licensing Guides",
                      "Role tiers (FLEX, Admin, Viewer, Time-Capture), Base/Standard/Custom bundles & discovery units.", stroke="#2563EB", badge="LICENSING", badge_fill="#1D4ED8")
    s1_d = d.add_node(42, 502, 250, 95, "Director & NV MSP Playbook",
                      "Tier 1/2/3 packaging, Capability/Attention/Focus/NV AI Agent matrix & NV MSP rules.", stroke="#0F766E", badge="INTERNAL IP", badge_fill="#0F766E")

    d.add_group(344, 104, 286, 510, "Stage 2: Extract & Clean", fill="#F0FDF4", stroke="#86EFAC", header_fill="#047857")
    s2_a = d.add_node(362, 156, 250, 130, "Scheduled Ingestion Worker",
                      ".NET 8 Azure Function / Container Job triggered weekly or on-demand to fetch approved URLs & docs with ETag / diff detection.", stroke="#059669", badge="INGESTION JOB", badge_fill="#047857")
    s2_b = d.add_node(362, 306, 250, 136, "HTML / PDF Boilerplate Stripper",
                      "Removes navigation, cookie banners & footers; extracts clean headings, feature tables, pricing units & exact canonical URLs.", stroke="#059669", badge="PARSER", badge_fill="#047857")
    s2_c = d.add_node(362, 462, 250, 135, "Raw Landing Zone (Azure Blob)",
                      "Stores versioned raw snapshots with SHA-256 content hashes & fetch timestamps for full auditability and rollback.", stroke="#059669", badge="AUDIT SNAPSHOT", badge_fill="#047857")

    d.add_group(664, 104, 286, 510, "Stage 3: Normalize & Enrich", fill="#FFFBEB", stroke="#FCD34D", header_fill="#B45309")
    s3_a = d.add_node(682, 156, 250, 135, "Structured JSON Schema Mapper",
                      "Maps raw facts into canonical planview-public-kb.json schema (products, tiers, licensingModel, discoveryQuestions, apiReadiness).", stroke="#D97706", badge="SCHEMA", badge_fill="#B45309")
    s3_b = d.add_node(682, 311, 250, 135, "Taxonomy & Lifecycle Tagging",
                      "Tags every entity with Tier (1/2/3), Lifecycle (Planning/Execution/Resources/Outcome), and Connector (Planview/SF/OS).", stroke="#D97706", badge="METADATA", badge_fill="#B45309")
    s3_c = d.add_node(682, 466, 250, 131, "Quality & Citation Validator",
                      "Verifies zero orphan facts: every product & pricing claim must carry a validated sourceUrl and version tag.", stroke="#D97706", badge="QUALITY GATE", badge_fill="#B45309")

    d.add_group(984, 104, 286, 510, "Stage 4: Chunk & Embed", fill="#F5F3FF", stroke="#C4B5FD", header_fill="#6D28D9")
    s4_a = d.add_node(1002, 156, 250, 135, "Semantic Document Chunker",
                      "Splits structured records into retrieval-optimized chunks (400–600 tokens, 80-token overlap) preserving tables & tier rules.", stroke="#7C3AED", badge="CHUNKING", badge_fill="#6D28D9")
    s4_b = d.add_node(1002, 311, 250, 135, "Azure AI Foundry Embeddings",
                      "Calls text-embedding-3-large (3,072 dimensions) via Managed Identity to generate high-recall dense semantic vectors.", stroke="#7C3AED", badge="FOUNDRY MODEL", badge_fill="#6D28D9")
    s4_c = d.add_node(1002, 466, 250, 131, "Index Document Batcher",
                      "Assembles Azure Search upload batches with chunkId, content, contentVector, recommendedTiers[] & sourceUrl.", stroke="#7C3AED", badge="BATCH PREP", badge_fill="#6D28D9")

    d.add_group(1304, 104, 292, 510, "Stage 5: Index & Retrieve", fill="#FFF7ED", stroke="#FDBA74", header_fill="#C2410C")
    s5_a = d.add_node(1322, 156, 256, 145, "Azure AI Search (Foundry IQ)",
                      "Index: planview-enterprise-advisory-idx\n• HNSW Cosine Vector Search\n• BM25 Keyword Scoring\n• L2 Semantic Reranker", stroke="#EA580C", badge="HYBRID INDEX", badge_fill="#C2410C")
    s5_b = d.add_node(1322, 321, 256, 130, "MCP Retrieval Tool Endpoint",
                      "Exposes knowledge_base_retrieve & planview_search_kb to Azure AI Foundry Agents and any external MCP client.", stroke="#EA580C", badge="MCP SERVING", badge_fill="#C2410C")
    s5_c = d.add_node(1322, 471, 256, 126, "Grounded Advisory Responses",
                      "Delivers zero-hallucination tier & product recommendations with clickable Planview source citations.", stroke="#EA580C", badge="OUTPUT", badge_fill="#C2410C")

    # Bottom Governance & Continuous Refresh Band
    d.add_group(24, 646, 1572, 224, "Continuous Governance, Evaluation & Freshness Loop (Zero Stale Pricing / Licensing)", fill="#F1F5F9", stroke="#94A3B8", header_fill="#1E293B")
    g1 = d.add_node(44, 696, 365, 152, "1. Automated Weekly Delta Sync",
                    "Compares SHA-256 hashes of Planview public pages; re-embeds and upserts only modified sections to minimize Azure AI Foundry token costs.", stroke="#334155", badge="FRESHNESS", badge_fill="#334155")
    g2 = d.add_node(432, 696, 365, 152, "2. SME & Director Review Gate",
                    "Solution Architects & Planview Practice Leads approve new bundles, Anvi AAU pricing changes, or NV MSP tier adjustments before promotion.", stroke="#334155", badge="HUMAN APPROVAL", badge_fill="#334155")
    g3 = d.add_node(820, 696, 365, 152, "3. Foundry Retrieval Evaluations",
                    "Automated golden-set evals testing Groundedness, Citation Accuracy, and Tier 1/2/3 Classification Precision on every KB update.", stroke="#334155", badge="EVALS & QA", badge_fill="#334155")
    g4 = d.add_node(1208, 696, 368, 152, "4. Multi-Connector Reuse Pattern",
                    "Exact same 5-stage pipeline indexes Salesforce Cloud/Agentforce docs and OutSystems ODC/Mentor AI SDLC patterns into connector partitions.", stroke="#334155", badge="SCALABLE PATTERN", badge_fill="#334155")

    # Pipeline Arrows
    d.add_edge(s1_a, s2_a, "Fetch", color="#2563EB")
    d.add_edge(s1_b, s2_b, "Parse", color="#2563EB")
    d.add_edge(s2_a, s3_a, "Clean Text", color="#059669")
    d.add_edge(s2_c, s3_c, "Hashes", color="#059669")
    d.add_edge(s3_a, s4_a, "JSON KB", color="#D97706")
    d.add_edge(s3_b, s4_b, "Metadata", color="#D97706")
    d.add_edge(s4_a, s5_a, "Chunks", color="#7C3AED")
    d.add_edge(s4_c, s5_a, "Vectors", color="#7C3AED")
    d.add_edge(s5_a, s5_b, "Query", color="#EA580C", src_side="bottom", dst_side="top")
    d.add_edge(s5_b, s5_c, "Citations", color="#EA580C", src_side="bottom", dst_side="top")
    d.add_edge(g1, g2, "Diff Alert", color="#475569")
    d.add_edge(g2, g3, "Approve", color="#475569")
    d.add_edge(g3, g4, "Promote", color="#475569")

    d.save_and_render()


def build_journey():
    d = DiagramBuilder(
        "04-Advisory-to-Agentic-Journey",
        "Advisory-to-Agentic Evolution, Planview Value Lifecycle & 3-Tier Qualification Matrix",
        "Translating Director's Planview Discovery Framework (Planning -> Execution -> Resources -> Outcome, Tiers 1–3, NV AI Agent & NV MSP) into Phased Delivery",
        width=1620, height=960
    )

    # Top Band: Planview Value Lifecycle
    d.add_group(24, 104, 1572, 162, "Planview Core Business Value Lifecycle (From Discovery Session)", fill="#EFF6FF", stroke="#93C5FD", header_fill="#1E3A8A")
    lc1 = d.add_node(44, 150, 355, 100, "1. PLANNING",
                     "Plan their work, strategic priorities, property/portfolio alignment, OKRs & annual budgets.", stroke="#2563EB", badge="STRATEGY", badge_fill="#1E3A8A")
    lc2 = d.add_node(436, 150, 355, 100, "2. EXECUTION",
                     "Discrete milestones (ProjectPlace), Agile/Kanban flows (AgilePlace), hybrid delivery (AdaptiveWork).", stroke="#0284C7", badge="DELIVERY", badge_fill="#0369A1")
    lc3 = d.add_node(828, 150, 355, 100, "3. RESOURCES",
                     "Global visibility in resources, capacity planning, staffing, timesheets, project financials & redos.", stroke="#059669", badge="CAPACITY & BUDGET", badge_fill="#047857")
    lc4 = d.add_node(1220, 150, 356, 100, "4. OUTCOME",
                     "CTO & CEO executive visibility, portfolio dashboards (Planview.Me), Flow ROI (Viz) & Anvi AI.", stroke="#7C3AED", badge="C-SUITE VALUE", badge_fill="#6D28D9")

    d.add_edge(lc1, lc2, "", color="#1D4ED8")
    d.add_edge(lc2, lc3, "", color="#0284C7")
    d.add_edge(lc3, lc4, "", color="#059669")

    # Middle Left: Phase 1 Advisory Mode
    d.add_group(24, 290, 764, 344, "Phase 1 — Advisory Agent Mode (Immediate Management Demo & MVP)", fill="#F0FDF4", stroke="#86EFAC", header_fill="#047857")
    p1_1 = d.add_node(44, 340, 346, 126, "New & Existing Customer Intake",
                      "Captures business goals, team size, CTO/CEO visibility needs, resource/financial pain points & existing tool stack.", stroke="#059669", badge="STEP 1 — DISCOVERY", badge_fill="#047857")
    p1_2 = d.add_node(422, 340, 346, 126, "Grounded RAG + Tier Classifier",
                      "Queries Planview Public KB in Azure AI Search; maps requirements to exact Product Mix, FLEX/Role licensing & discovery pricing.", stroke="#059669", badge="STEP 2 — REASONING", badge_fill="#047857")
    p1_3 = d.add_node(44, 488, 346, 126, "Best-Fit Customer Qualification",
                      "Scores every prospect/account on 4 Director KPIs:\n• Capability  • Attention  • Focus  • NV AI Agent\nIdentifies highest-value transformation candidates.", stroke="#0F766E", badge="STEP 3 — SCORECARD", badge_fill="#0F766E")
    p1_4 = d.add_node(422, 488, 346, 126, "Advisory Proposal & Action Plan",
                      "Outputs Tier 1/2/3 recommendation, ROI rationale, Planview source citations, and click-to-run Agentic preview.", stroke="#0F766E", badge="STEP 4 — ADVISE", badge_fill="#0F766E")

    d.add_edge(p1_1, p1_2, "Analyze", color="#059669")
    d.add_edge(p1_2, p1_3, "Score", color="#059669", src_side="bottom", dst_side="top")
    d.add_edge(p1_3, p1_4, "Recommend", color="#059669")

    # Middle Right: Phase 2 Agentic API Mode
    d.add_group(832, 290, 764, 344, "Phase 2 — Full Agentic API Mode (Autonomous Multi-Connector Execution)", fill="#FFF7ED", stroke="#FDBA74", header_fill="#C2410C")
    p2_1 = d.add_node(852, 340, 352, 130, "Planview Agentic & NV MSP Automation",
                      "• Auto-creates tenant users & RBAC roles (NV MSP)\n• Queries live project budgets, redos & global resource capacity\n• Triggers Planview Hub sync & Anvi AI alerts", stroke="#EA580C", badge="PLANVIEW API", badge_fill="#C2410C")
    p2_2 = d.add_node(1224, 340, 352, 130, "Salesforce Advisory & CRM Automation",
                      "• Connects via Salesforce Hosted MCP Servers\n• Automates Lead/Opportunity/Case Flows\n• Auto-creates Planview Project when Deal Closes-Won", stroke="#0284C7", badge="SALESFORCE MCP", badge_fill="#0369A1")
    p2_3 = d.add_node(852, 488, 724, 126, "OutSystems AI SDLC Orchestration (Via Unified MCP Front-Door)",
                      "Transforms natural-language business requirements into OutSystems ODC App Blueprints (Entities, Screens, Server Actions, Tests), executes OutSystems Mentor & Enterprise Context Graph checks, validates Agent Guardrails, and prepares governed CI/CD deployment.", stroke="#DC2626", badge="OUTSYSTEMS AI SDLC", badge_fill="#B91C1C")

    d.add_edge(p1_4, p2_1, "API Upgrade Path", color="#EA580C", dashed=True)

    # Bottom Band: 3-Tier Planview Offering Matrix
    d.add_group(24, 658, 1572, 280, "Planview 3-Tier Offering Matrix & NV MSP Packaging", fill="#F8FAFC", stroke="#94A3B8", header_fill="#0F172A")
    d.add_node(44, 708, 492, 210, "TIER 1 — BASIC (Essential Work Delivery)",
               "• Target: Small/Mid Teams & Departmental PMOs (10–50 users)\n• Products: Planview ProjectPlace, Planview AgilePlace\n• Focus: Gantt milestones, Kanban boards, task & doc workspaces\n• Pricing Discovery: Simple all-inclusive per-user / role seat count\n• NV MSP: Standard user provisioning & onboarding templates\n• Indicative Scope: $15K – $55K / year",
               stroke="#0284C7", badge="FOUNDATION TIER", badge_fill="#0369A1")
    d.add_node(564, 708, 492, 210, "TIER 2 — ADVANCED (Portfolio, Resource & Financials)",
               "• Target: Growing Enterprises, IT PMOs & PSA (50–150 users)\n• Products: AdaptiveWork, PPM Pro, Planview.Me, Planview Hub\n• Focus: Resource capacity planning, project financials, budgets/redos\n• Pricing Discovery: Role tiers (Full/Team/Viewer) + Hub sync flows\n• NV MSP: Automated user lifecycle, RBAC mapping & advisory sync\n• Indicative Scope: $60K – $220K / year",
               stroke="#059669", badge="GROWTH & GOVERNANCE TIER", badge_fill="#047857")
    d.add_node(1084, 708, 492, 210, "TIER 3 — ENTERPRISE (SPM, C-Suite Visibility & Agentic AI)",
               "• Target: Global Enterprises & Transformation Offices (100–5,000+ users)\n• Products: Portfolios (FLEX >100), Viz, Hub, Planview Anvi AI, Planview.Me\n• Focus: CTO/CEO dashboards, global resources, what-if budgets, Flow ROI\n• Pricing Discovery: Custom FLEX + Admin + Viz volume + Anvi AAUs\n• NV MSP: Multi-tenant API provisioning + Full NV AI Agent MCP suite\n• Indicative Scope: $250K – $1.2M+ / year",
               stroke="#7C3AED", badge="ENTERPRISE & AI TIER", badge_fill="#6D28D9")

    d.save_and_render()


if __name__ == "__main__":
    build_hld()
    build_lld()
    build_kb_pipeline()
    build_journey()
    print("All 4 Draw.io diagrams and high-res PNG renders completed successfully.")
