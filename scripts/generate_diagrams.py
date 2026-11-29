#!/usr/bin/env python3
"""
Generates 4 native Draw.io (.drawio) XML diagrams WITH embedded vector service logos
(Microsoft Azure, Azure AI Foundry, AI Model / GPT-4.1, Azure AI Search, GitHub Copilot,
MCP, .NET 8, Planview, Salesforce, OutSystems, Governance, Approval Gate, Azure VM)
and renders matching high-resolution PNGs via headless Google Chrome.
"""

import base64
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


# Crisp, self-contained vector SVG logos (40x40 viewBox) embedded identically in Draw.io XML & PNGs
SERVICE_LOGOS = {
    "azure": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#E0F2FE"/>'
        '<path d="M17.2 7L8 31h7.1l4.8-12.5L23.5 27h-7.8l-2.3 4h18.6L21.9 7h-4.7z" fill="#0078D4"/>'
        '<path d="M17.2 7L8 31h7.1l6.6-17.2L17.2 7z" fill="#38BDF8"/>'
        '</svg>'
    ),
    "foundry": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<defs><linearGradient id="fg" x1="0" y1="0" x2="1" y2="1">'
        '<stop offset="0%" stop-color="#0EA5E9"/><stop offset="55%" stop-color="#6366F1"/><stop offset="100%" stop-color="#9333EA"/>'
        '</linearGradient></defs>'
        '<rect width="40" height="40" rx="8" fill="#EEF2FF"/>'
        '<path d="M20 6l12 7v14l-12 7-12-7V13l12-7z" fill="url(#fg)"/>'
        '<path d="M20 11l3 6.5L29.5 20 23 22.5 20 29l-3-6.5L10.5 20 17 17.5 20 11z" fill="#FFFFFF"/>'
        '</svg>'
    ),
    "model": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#F3E8FF"/>'
        '<circle cx="20" cy="20" r="12" fill="none" stroke="#7C3AED" stroke-width="2.2"/>'
        '<circle cx="20" cy="11" r="2.8" fill="#7C3AED"/>'
        '<circle cx="28" cy="16" r="2.8" fill="#9333EA"/>'
        '<circle cx="28" cy="24" r="2.8" fill="#7C3AED"/>'
        '<circle cx="20" cy="29" r="2.8" fill="#9333EA"/>'
        '<circle cx="12" cy="24" r="2.8" fill="#7C3AED"/>'
        '<circle cx="12" cy="16" r="2.8" fill="#9333EA"/>'
        '<circle cx="20" cy="20" r="4" fill="#6D28D9"/>'
        '<path d="M20 11v9m8-4l-8 4m8 4l-8-4m0 9v-9m-8 4l8-4m-8-4l8 4" stroke="#7C3AED" stroke-width="1.5"/>'
        '</svg>'
    ),
    "search": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#DBEAFE"/>'
        '<circle cx="17.5" cy="17.5" r="8.5" fill="#FFFFFF" stroke="#0284C7" stroke-width="3"/>'
        '<line x1="23.8" y1="23.8" x2="32" y2="32" stroke="#0369A1" stroke-width="3.6" stroke-linecap="round"/>'
        '<circle cx="15" cy="16" r="1.7" fill="#0284C7"/><circle cx="20" cy="16" r="1.7" fill="#0284C7"/><circle cx="17.5" cy="20" r="1.7" fill="#0EA5E9"/>'
        '</svg>'
    ),
    "copilot": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#0F172A"/>'
        '<rect x="7" y="13" width="26" height="14" rx="7" fill="#1E293B" stroke="#38BDF8" stroke-width="2"/>'
        '<circle cx="15.5" cy="20" r="3" fill="#38BDF8"/>'
        '<circle cx="24.5" cy="20" r="3" fill="#38BDF8"/>'
        '<path d="M14 13c0-3.2 2.7-5 6-5s6 1.8 6 5" fill="none" stroke="#94A3B8" stroke-width="2"/>'
        '<path d="M15 30h10" stroke="#38BDF8" stroke-width="2.2" stroke-linecap="round"/>'
        '</svg>'
    ),
    "mcp": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#D1FAE5"/>'
        '<rect x="6" y="14" width="10" height="12" rx="3" fill="#047857"/>'
        '<rect x="24" y="14" width="10" height="12" rx="3" fill="#059669"/>'
        '<path d="M16 17h8M16 23h8" stroke="#047857" stroke-width="2.6" stroke-linecap="round"/>'
        '<circle cx="20" cy="20" r="3.5" fill="#10B981" stroke="#FFFFFF" stroke-width="1.5"/>'
        '</svg>'
    ),
    "dotnet": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#512BD4"/>'
        '<text x="20" y="24.5" text-anchor="middle" fill="#FFFFFF" font-family="Segoe UI,Arial,sans-serif" font-size="11.5" font-weight="800">.NET 8</text>'
        '</svg>'
    ),
    "planview": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#FFEDD5"/>'
        '<rect x="9" y="21" width="5.5" height="11" rx="1.5" fill="#EA580C"/>'
        '<rect x="17.2" y="15" width="5.5" height="17" rx="1.5" fill="#F97316"/>'
        '<rect x="25.5" y="9" width="5.5" height="23" rx="1.5" fill="#C2410C"/>'
        '<circle cx="11.8" cy="13" r="2.6" fill="#0F172A"/>'
        '</svg>'
    ),
    "salesforce": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#E0F2FE"/>'
        '<path d="M13 28h14.5a5.5 5.5 0 0 0 .8-10.9A7.2 7.2 0 0 0 14.7 15a6 6 0 0 0-1.7 13z" fill="#00A1E0"/>'
        '<text x="20" y="24" text-anchor="middle" fill="#FFFFFF" font-family="Segoe UI,Arial,sans-serif" font-size="8.5" font-weight="800">SF</text>'
        '</svg>'
    ),
    "outsystems": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#FEE2E2"/>'
        '<circle cx="20" cy="20" r="11" fill="#DC2626"/>'
        '<circle cx="20" cy="20" r="5" fill="#FFFFFF"/>'
        '</svg>'
    ),
    "web": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#E0E7FF"/>'
        '<circle cx="20" cy="20" r="11.5" fill="none" stroke="#2563EB" stroke-width="2.2"/>'
        '<ellipse cx="20" cy="20" rx="5.5" ry="11.5" fill="none" stroke="#2563EB" stroke-width="1.8"/>'
        '<line x1="9" y1="20" x2="31" y2="20" stroke="#2563EB" stroke-width="1.8"/>'
        '<line x1="11" y1="14" x2="29" y2="14" stroke="#60A5FA" stroke-width="1.4"/>'
        '<line x1="11" y1="26" x2="29" y2="26" stroke="#60A5FA" stroke-width="1.4"/>'
        '</svg>'
    ),
    "shield": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#DCFCE7"/>'
        '<path d="M20 7l11 4.5v8.5c0 6.8-4.7 11.4-11 13.5-6.3-2.1-11-6.7-11-13.5v-8.5L20 7z" fill="#16A34A"/>'
        '<path d="M15 20.5l3.5 3.5 7-7.5" fill="none" stroke="#FFFFFF" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>'
        '</svg>'
    ),
    "approval": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#FEF3C7"/>'
        '<circle cx="17" cy="14" r="4.5" fill="#D97706"/>'
        '<path d="M9.5 29c0-4.2 3.4-7 7.5-7s7.5 2.8 7.5 7" fill="#D97706"/>'
        '<circle cx="29" cy="26" r="6" fill="#059669"/>'
        '<path d="M26.5 26l1.7 1.8 3.5-3.6" fill="none" stroke="#FFFFFF" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/>'
        '</svg>'
    ),
    "vm": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#DBEAFE"/>'
        '<rect x="7" y="9" width="26" height="17" rx="2.5" fill="#0078D4"/>'
        '<polygon points="20,12 26,15.5 20,19 14,15.5" fill="#7DD3FC"/>'
        '<polygon points="14,15.5 20,19 20,24 14,20.5" fill="#38BDF8"/>'
        '<polygon points="26,15.5 20,19 20,24 26,20.5" fill="#BAE6FD"/>'
        '<rect x="15" y="28" width="10" height="2.8" rx="1.4" fill="#0369A1"/>'
        '</svg>'
    ),
    "chat": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#DBEAFE"/>'
        '<path d="M9 12a4 4 0 0 1 4-4h14a4 4 0 0 1 4 4v11a4 4 0 0 1-4 4H17l-6 5v-5h-1a1 1 0 0 1-1-1V12z" fill="#2563EB"/>'
        '<circle cx="15.5" cy="17.5" r="1.8" fill="#FFFFFF"/>'
        '<circle cx="20" cy="17.5" r="1.8" fill="#FFFFFF"/>'
        '<circle cx="24.5" cy="17.5" r="1.8" fill="#FFFFFF"/>'
        '</svg>'
    ),
    "keyvault": (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 40">'
        '<rect width="40" height="40" rx="8" fill="#FEF9C3"/>'
        '<circle cx="16" cy="19" r="6" fill="none" stroke="#CA8A04" stroke-width="3"/>'
        '<path d="M21 21l10 0m-3 0v4m-4-4v3" stroke="#CA8A04" stroke-width="2.8" stroke-linecap="round"/>'
        '</svg>'
    ),
}


def logo_data_uri(icon_key: str) -> str:
    svg = SERVICE_LOGOS.get(icon_key, "")
    if not svg:
        return ""
    b64 = base64.b64encode(svg.encode("utf-8")).decode("ascii")
    return f"data:image/svg+xml;base64,{b64}"


class DiagramBuilder:
    def __init__(self, name: str, title: str, subtitle: str, width: int = 1620, height: int = 940):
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

    def add_group(self, x, y, w, h, title, fill="#F8FAFC", stroke="#CBD5E1",
                  header_fill="#1E293B", title_color="#FFFFFF", icon=""):
        gid = self._next_id()
        self.groups.append({
            "id": gid, "x": x, "y": y, "w": w, "h": h,
            "title": title, "fill": fill, "stroke": stroke,
            "header_fill": header_fill, "title_color": title_color, "icon": icon
        })
        return gid

    def add_node(self, x, y, w, h, title, body="", fill="#FFFFFF", stroke="#2563EB",
                 title_color="#0F172A", body_color="#334155", badge="", badge_fill="#2563EB",
                 icons=None):
        nid = self._next_id()
        self.nodes.append({
            "id": nid, "x": x, "y": y, "w": w, "h": h,
            "title": title, "body": body, "fill": fill, "stroke": stroke,
            "title_color": title_color, "body_color": body_color,
            "badge": badge, "badge_fill": badge_fill,
            "icons": icons or []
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
        mxfile = ET.Element("mxfile", host="app.diagrams.net", modified="2026-11-29T13:45:00.000Z",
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

        # Groups
        for g in self.groups:
            style = (f"swimlane;startSize=34;rounded=1;arcSize=8;whiteSpace=wrap;html=1;"
                     f"fillColor={g['header_fill']};strokeColor={g['stroke']};strokeWidth=1.5;"
                     f"fontColor={g['title_color']};fontStyle=1;fontSize=13;swimlaneFillColor={g['fill']};")
            c = ET.SubElement(root, "mxCell", id=g["id"], value=html.escape(g["title"]),
                              style=style, vertex="1", parent="1")
            ET.SubElement(c, "mxGeometry", x=str(g["x"]), y=str(g["y"]), width=str(g["w"]), height=str(g["h"]), **{"as": "geometry"})

        # Nodes + Embedded Native Draw.io SVG Logo Cells
        for n in self.nodes:
            right_pad = 10 + (len(n["icons"]) * 34)
            badge_html = f"<div style='font-size:10px;font-weight:700;color:{n['badge_fill']};text-transform:uppercase;margin-bottom:2px'>{html.escape(n['badge'])}</div>" if n["badge"] else ""
            body_html = f"<div style='font-size:11px;color:{n['body_color']};margin-top:4px;line-height:1.3'>{html.escape(n['body']).replace(chr(10), '<br/>')}</div>" if n["body"] else ""
            val = f"{badge_html}<div style='font-size:13px;font-weight:700;color:{n['title_color']}'>{html.escape(n['title'])}</div>{body_html}"
            style = (f"rounded=1;arcSize=10;whiteSpace=wrap;html=1;fillColor={n['fill']};"
                     f"strokeColor={n['stroke']};strokeWidth=2;align=left;verticalAlign=top;"
                     f"spacingLeft=10;spacingRight={right_pad};spacingTop=8;spacingBottom=6;shadow=1;")
            c = ET.SubElement(root, "mxCell", id=n["id"], value=val, style=style, vertex="1", parent="1")
            ET.SubElement(c, "mxGeometry", x=str(n["x"]), y=str(n["y"]), width=str(n["w"]), height=str(n["h"]), **{"as": "geometry"})

            # Place service logo image cells cleanly in top-right of each node
            for idx, icon_key in enumerate(n["icons"]):
                uri = logo_data_uri(icon_key)
                if not uri:
                    continue
                icon_id = self._next_id()
                ix = n["x"] + n["w"] - 36 - (idx * 32)
                iy = n["y"] + 8
                ic = ET.SubElement(
                    root, "mxCell", id=icon_id, value="",
                    style=f"shape=image;html=1;verticalAlign=top;verticalLabelPosition=bottom;labelBackgroundColor=#ffffff;align=center;aspect=fixed;imageAspect=1;image={uri};",
                    vertex="1", parent="1"
                )
                ET.SubElement(ic, "mxGeometry", x=str(ix), y=str(iy), width="28", height="28", **{"as": "geometry"})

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
        """Render exact high-DPI SVG with embedded service logos for PNG export."""
        parts = [
            f'<!DOCTYPE html><html><head><meta charset="utf-8"><style>'
            f'*{{box-sizing:border-box;margin:0;padding:0;font-family:"Segoe UI",-apple-system,BlinkMacSystemFont,Roboto,Helvetica,Arial,sans-serif;}}'
            f'body{{background:#FFFFFF;width:{self.width}px;height:{self.height}px;overflow:hidden;}}'
            f'</style></head><body>',
            f'<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="{self.width}" height="{self.height}" viewBox="0 0 {self.width} {self.height}">',
            '<defs>',
            '<filter id="shadow" x="-5%" y="-5%" width="110%" height="115%">'
            '<feDropShadow dx="0" dy="3" stdDeviation="4" flood-color="#0F172A" flood-opacity="0.09"/></filter>',
            '<linearGradient id="bannerGrad" x1="0%" y1="0%" x2="100%" y2="0%">'
            '<stop offset="0%" stop-color="#0F172A"/><stop offset="60%" stop-color="#1E3A5F"/><stop offset="100%" stop-color="#0F172A"/></linearGradient>',
        ]
        marker_colors = sorted(set(e["color"] for e in self.edges))
        for idx, col in enumerate(marker_colors):
            mid = f"arrow_{idx}"
            parts.append(
                f'<marker id="{mid}" viewBox="0 0 10 10" refX="8.5" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">'
                f'<path d="M 0 1 L 10 5 L 0 9 z" fill="{col}"/></marker>'
            )
        color_to_marker = {col: f"arrow_{idx}" for idx, col in enumerate(marker_colors)}
        parts.append('</defs>')

        # Canvas background
        parts.append(f'<rect x="0" y="0" width="{self.width}" height="{self.height}" fill="#F8FAFC"/>')

        # Top Banner with Azure + Foundry + Model + MCP + .NET 8 quick logo strip
        parts.append(f'<rect x="24" y="16" width="{self.width - 48}" height="70" rx="12" fill="url(#bannerGrad)" filter="url(#shadow)"/>')
        parts.append(f'<text x="48" y="46" fill="#FFFFFF" font-size="20.5" font-weight="700">{html.escape(self.title)}</text>')
        parts.append(f'<text x="48" y="69" fill="#CBD5E1" font-size="12.8" font-weight="400">{html.escape(self.subtitle)}</text>')
        banner_icons = ["azure", "foundry", "model", "mcp", "dotnet", "planview"]
        bx = self.width - 48 - (len(banner_icons) * 38)
        for bi in banner_icons:
            parts.append(f'<image href="{logo_data_uri(bi)}" x="{bx}" y="35" width="32" height="32"/>')
            bx += 38

        # Groups
        for g in self.groups:
            x, y, w, h = g["x"], g["y"], g["w"], g["h"]
            parts.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="12" fill="{g["fill"]}" stroke="{g["stroke"]}" stroke-width="1.6"/>')
            parts.append(f'<path d="M {x+12} {y} H {x+w-12} Q {x+w} {y} {x+w} {y+12} V {y+34} H {x} V {y+12} Q {x} {y} {x+12} {y} Z" fill="{g["header_fill"]}"/>')
            tx = x + 14
            if g.get("icon") and g["icon"] in SERVICE_LOGOS:
                parts.append(f'<image href="{logo_data_uri(g["icon"])}" x="{x+10}" y="{y+5}" width="24" height="24"/>')
                tx = x + 40
            parts.append(f'<text x="{tx}" y="{y+22}" fill="{g["title_color"]}" font-size="13" font-weight="700">{html.escape(g["title"])}</text>')

        # Edges pass 1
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
                f'<path d="{d_str}" fill="none" stroke="{e["color"]}" stroke-width="2.3"{dash_attr} '
                f'stroke-linejoin="round" marker-end="url(#{color_to_marker[e["color"]]})"/>'
            )
            if e["label"]:
                if len(pts) == 4:
                    lx = (pts[1][0] + pts[2][0]) / 2
                    ly = (pts[1][1] + pts[2][1]) / 2
                else:
                    best_seg = max(range(len(pts) - 1), key=lambda i: abs(pts[i+1][0] - pts[i][0]) + abs(pts[i+1][1] - pts[i][1]))
                    lx = (pts[best_seg][0] + pts[best_seg+1][0]) / 2
                    ly = (pts[best_seg][1] + pts[best_seg+1][1]) / 2
                lw = max(50, len(e["label"]) * 6.0 + 14)
                label_overlays.append((lx, ly, lw, e["color"], e["label"]))

        # Nodes + Embedded Service Logos
        for n in self.nodes:
            x, y, w, h = n["x"], n["y"], n["w"], n["h"]
            parts.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="10" fill="{n["fill"]}" stroke="{n["stroke"]}" stroke-width="2" filter="url(#shadow)"/>')
            parts.append(f'<rect x="{x}" y="{y+8}" width="4.5" height="{h-16}" rx="2" fill="{n["stroke"]}"/>')

            # Render service logos top-right
            icon_space = 0
            if n["icons"]:
                icon_space = len(n["icons"]) * 34 + 6
                for idx, icon_key in enumerate(n["icons"]):
                    uri = logo_data_uri(icon_key)
                    if not uri:
                        continue
                    ix = x + w - 38 - (idx * 34)
                    iy = y + 9
                    parts.append(f'<image href="{uri}" x="{ix}" y="{iy}" width="30" height="30"/>')

            cy = y + 18
            if n["badge"]:
                bw = min(w - 28 - icon_space, len(n["badge"]) * 6.3 + 14)
                parts.append(f'<rect x="{x+14}" y="{y+9}" width="{max(60, bw):.1f}" height="18" rx="4" fill="{n["badge_fill"]}" opacity="0.14"/>')
                parts.append(f'<text x="{x+20}" y="{y+21.5}" fill="{n["badge_fill"]}" font-size="9.8" font-weight="700">{html.escape(n["badge"])}</text>')
                cy = y + 43
            else:
                cy = y + 26

            title_w = w - 26 - (icon_space if cy < y + 46 else 0)
            max_title_chars = max(14, int(title_w / 7.6))
            for tline in textwrap.wrap(n["title"], width=max_title_chars)[:2]:
                parts.append(f'<text x="{x+14}" y="{cy}" fill="{n["title_color"]}" font-size="13.2" font-weight="700">{html.escape(tline)}</text>')
                cy += 17

            if n["body"]:
                cy += 3
                max_body_chars = max(20, int((w - 26) / 6.2))
                for raw_line in n["body"].split("\n"):
                    for bline in textwrap.wrap(raw_line, width=max_body_chars):
                        if cy > y + h - 7:
                            break
                        parts.append(f'<text x="{x+14}" y="{cy}" fill="{n["body_color"]}" font-size="11.1" font-weight="400">{html.escape(bline)}</text>')
                        cy += 14.5

        # Edges pass 2: Labels on top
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
        "High-Level Architecture — Central MCP Agent, Public KB & Govern-to-Publish",
        "Client Agent (Copilot/Custom/Chat) -> Central MCP (.NET 8 + Foundry/GPT-4.1) -> Public KB -> Build -> Validate -> Approve -> Publish to VM",
        width=1620, height=940
    )

    # Column 1: Client Agents
    d.add_group(24, 106, 286, 615, "1. Client Agents", fill="#EFF6FF", stroke="#93C5FD", header_fill="#1D4ED8", icon="copilot")
    c_copilot = d.add_node(42, 158, 250, 155, "GitHub Copilot Agent",
                           "Developers & architects ask questions or trigger governed builds directly via MCP JSON-RPC.",
                           stroke="#0F172A", badge="COPILOT AGENT", badge_fill="#0F172A", icons=["copilot"])
    c_chat = d.add_node(42, 336, 250, 165, "Planview AMA Chatbot",
                        "Simple one-page .NET 8 Blazor chatbot: users ask anything about Planview & get KB-grounded answers.",
                        stroke="#2563EB", badge="LIVE WEB CHAT", badge_fill="#1D4ED8", icons=["chat", "dotnet"])
    c_custom = d.add_node(42, 524, 250, 172, "Custom / M365 Agents",
                          "Any MCP-compliant custom agent, Teams bot, or IDE client connecting to the same front-door.",
                          stroke="#0284C7", badge="ANY MCP CLIENT", badge_fill="#0369A1", icons=["mcp"])

    # Column 2: Central MCP Agent (.NET 8 + Azure AI Foundry)
    d.add_group(346, 106, 360, 615, "2. Central MCP Agent (.NET 8 + Foundry)", fill="#F0FDF4", stroke="#86EFAC", header_fill="#047857", icon="mcp")
    m_gateway = d.add_node(364, 158, 324, 155, "Central MCP Server (/mcp)",
                           "ASP.NET Core 8 JSON-RPC 2.0 hub exposing KB Q&A, Solution Builder, Validation, Approval & Publish tools.",
                           stroke="#059669", badge="CENTRAL MCP HUB", badge_fill="#047857", icons=["mcp", "dotnet"])
    m_foundry = d.add_node(364, 336, 324, 168, "Azure AI Foundry + GPT-4.1",
                           "Orchestrates reasoning, synthesizes answers from KB chunks, and generates governed solution artifacts.",
                           stroke="#7C3AED", badge="FOUNDRY & MODEL", badge_fill="#6D28D9", icons=["foundry", "model"])
    m_gov = d.add_node(364, 526, 324, 170, "Governance & Guardrail Engine",
                       "Enforces citations, licensing tier accuracy (Tier 1/2/3), PII redaction & RBAC before any build or publish.",
                       stroke="#047857", badge="GOVERNANCE", badge_fill="#047857", icons=["shield", "azure"])

    # Column 3: Public Listing Knowledge Base
    d.add_group(742, 106, 386, 615, "3. Knowledge Base (Public Listings)", fill="#F5F3FF", stroke="#C4B5FD", header_fill="#6D28D9", icon="search")
    kb_web = d.add_node(760, 158, 350, 148, "Public Listing Sites",
                        "Crawls planview.com product catalogs, licensing/pricing guides, Success Center & director playbook.",
                        stroke="#2563EB", badge="PUBLIC SOURCES", badge_fill="#1D4ED8", icons=["web", "planview"])
    kb_search = d.add_node(760, 328, 350, 174, "Foundry IQ (Azure AI Search)",
                           "Hybrid HNSW Vector (text-embedding-3-large) + BM25 + Semantic Reranker indexing 9 Planview products & 3 tiers.",
                           stroke="#7C3AED", badge="AZURE AI SEARCH", badge_fill="#6D28D9", icons=["search", "azure", "model"])
    kb_ext = d.add_node(760, 524, 350, 172, "Multi-Connector KB & APIs",
                        "Same MCP pattern extends cleanly from Planview (Priority #1) to Salesforce CRM & OutSystems AI SDLC.",
                        stroke="#EA580C", badge="EXTENSIBLE CONNECTORS", badge_fill="#C2410C", icons=["planview", "salesforce", "outsystems"])

    # Column 4: Govern & Build -> Validate -> Approval -> Publish to VM/Agent
    d.add_group(1164, 106, 432, 615, "4. Build -> Validate -> Approve -> Publish", fill="#FFF7ED", stroke="#FDBA74", header_fill="#C2410C", icon="vm")
    p_build = d.add_node(1182, 158, 396, 118, "Step A: Govern & Build Solution",
                         "Uses KB facts + GPT-4.1 to build tailored Planview blueprint, license sizing & config for user.",
                         stroke="#7C3AED", badge="BUILD ARTIFACT", badge_fill="#6D28D9", icons=["foundry", "model"])
    p_val = d.add_node(1182, 294, 396, 118, "Step B: Automated Validate",
                       "Validates citations, Tier 1/2/3 pricing rules, security guardrails & schema compliance.",
                       stroke="#16A34A", badge="VALIDATE GATE", badge_fill="#15803D", icons=["shield"])
    p_app = d.add_node(1182, 430, 396, 118, "Step C: Send for Approval",
                       "Human-in-the-Loop approval gate: Solution Architect / Manager reviews & approves release.",
                       stroke="#D97706", badge="APPROVAL GATE", badge_fill="#B45309", icons=["approval"])
    p_pub = d.add_node(1182, 566, 396, 130, "Step D: Publish to VM or Agent",
                       "Once approved, publishes live demo app or agent config to target Azure VM or Agent endpoint.",
                       stroke="#0078D4", badge="PUBLISHED SHOWCASE", badge_fill="#0369A1", icons=["vm", "azure"])

    # Bottom Azure Control Plane Strip
    d.add_group(24, 744, 1572, 172, "5. Microsoft Azure Security, Identity & Observability Foundation", fill="#F1F5F9", stroke="#94A3B8", header_fill="#334155", icon="azure")
    d.add_node(44, 792, 368, 106, "Azure Key Vault & Entra ID",
               "Managed Identity, RBAC & zero hardcoded keys across Foundry, Search & VM targets.", stroke="#0078D4", icons=["keyvault", "azure"])
    d.add_node(432, 792, 368, 106, "Foundry Model Governance",
               "gpt-4.1 & text-embedding-3-large content safety, citation checks & token tracking.", stroke="#7C3AED", icons=["foundry", "model"])
    d.add_node(820, 792, 368, 106, "NV MSP & Planview Readiness",
               "Supports Planning -> Execution -> Resources -> Outcome & automated NV MSP onboarding.", stroke="#EA580C", icons=["planview"])
    d.add_node(1208, 792, 368, 106, "Full Audit Trail & VM Telemetry",
               "Every prompt, KB citation, validation check, approval signature & VM deploy is logged.", stroke="#059669", icons=["shield", "vm"])

    # Clean Flow Arrows
    d.add_edge(c_copilot, m_gateway, "MCP JSON-RPC", color="#0F172A")
    d.add_edge(c_chat, m_gateway, "AMA Chat", color="#2563EB")
    d.add_edge(c_custom, m_gateway, "MCP HTTP", color="#0284C7")

    d.add_edge(m_gateway, m_foundry, "Invoke", color="#7C3AED", src_side="bottom", dst_side="top")
    d.add_edge(m_foundry, m_gov, "Govern", color="#047857", src_side="bottom", dst_side="top")

    d.add_edge(kb_web, kb_search, "Ingest & Embed", color="#2563EB", src_side="bottom", dst_side="top")
    d.add_edge(m_foundry, kb_search, "Query KB", color="#6D28D9")
    d.add_edge(kb_search, p_build, "Grounded Facts", color="#7C3AED")

    d.add_edge(p_build, p_val, "Check", color="#16A34A", src_side="bottom", dst_side="top")
    d.add_edge(p_val, p_app, "Pass -> Submit", color="#D97706", src_side="bottom", dst_side="top")
    d.add_edge(p_app, p_pub, "Approved -> Deploy", color="#0078D4", src_side="bottom", dst_side="top")

    d.save_and_render()


def build_lld():
    d = DiagramBuilder(
        "02-Low-Level-Design",
        "Low-Level Design (LLD) — .NET 8 Blazor Chatbot, Central MCP Server & Publish Pipeline",
        "Single-page .NET 8 monolithic app combining AMA Chatbot, MCP JSON-RPC 2.0 endpoint, KB Search & Govern/Validate/Approve/Publish services",
        width=1620, height=940
    )

    # Layer 1: Presentation & Protocol
    d.add_group(24, 106, 1572, 178, "Layer 1 — ASP.NET Core 8 Host, Simple AMA Chatbot & Central MCP Endpoint (Program.cs)", fill="#EFF6FF", stroke="#93C5FD", header_fill="#1E40AF", icon="dotnet")
    ep_chat = d.add_node(44, 152, 368, 114, "Home.razor (1-Page AMA Chatbot)",
                         "Clean Ask-Me-Anything chat UI with starter prompts, KB citations, inline Govern->Publish stepper & Docs drawer.",
                         stroke="#2563EB", badge="BLAZOR .NET 8", badge_fill="#1E40AF", icons=["chat", "dotnet"])
    ep_mcp = d.add_node(432, 152, 368, 114, "POST /mcp (Central MCP Endpoint)",
                        "JSON-RPC 2.0 handler for GitHub Copilot Agent & custom agents: initialize, tools/list, tools/call, resources/read.",
                        stroke="#059669", badge="MCP SERVER", badge_fill="#047857", icons=["mcp", "copilot"])
    ep_api = d.add_node(820, 152, 368, 114, "REST APIs (/api/chat, /api/workflow/*)",
                        "POST /api/chat, POST /api/workflow/build, /validate, /submit, /approve-publish, GET /api/downloads/*.",
                        stroke="#0284C7", badge="MINIMAL APIS", badge_fill="#0369A1", icons=["dotnet"])
    ep_sec = d.add_node(1208, 152, 368, 114, "Auth, Key Vault & Telemetry",
                        "Entra ID JWT hook, Managed Identity, Azure Key Vault options & structured request trace logging.",
                        stroke="#475569", badge="SECURITY", badge_fill="#334155", icons=["keyvault", "azure"])

    # Layer 2: Core .NET 8 Services
    d.add_group(24, 308, 1572, 232, "Layer 2 — Core .NET 8 Application Services (Dependency Injection)", fill="#F5F3FF", stroke="#C4B5FD", header_fill="#5B21B6", icon="foundry")
    svc_chat = d.add_node(44, 356, 368, 166, "PlanviewChatService",
                          "• Answers any user question directly from Planview KB\n• Handles products, comparisons, tiers, pricing, NV MSP\n• Uses Azure AI Foundry GPT-4.1 when configured (local KB fallback)\n• Always attaches clickable Planview source citations",
                          stroke="#2563EB", badge="AMA CHAT ENGINE", badge_fill="#1D4ED8", icons=["chat", "model"])
    svc_mcp = d.add_node(432, 356, 368, 166, "McpServerService",
                         "• Exposes KB search, AMA Q&A & Govern/Build/Validate/Approve/Publish tools\n• Serves KB & Search Index Schema as MCP Resources\n• Logs live JSON-RPC payloads for inspection",
                         stroke="#059669", badge="CENTRAL MCP CORE", badge_fill="#047857", icons=["mcp"])
    svc_kb = d.add_node(820, 356, 368, 166, "KnowledgeBaseService",
                        "• Loads planview-public-kb.json & connectors-kb.json\n• Hybrid BM25 + keyword ranking (Foundry IQ ready)\n• Runs 5-stage public listing ingestion & SHA-256 hashing",
                        stroke="#7C3AED", badge="PUBLIC KB ENGINE", badge_fill="#6D28D9", icons=["search", "planview"])
    svc_wf = d.add_node(1208, 356, 368, 166, "DeliveryWorkflowService",
                        "• State machine: Draft -> Built -> Validated -> PendingApproval -> Published\n• Enforces automated policy/citation validation\n• Blocks publish until explicit Approval\n• Emits target Azure VM / Agent showcase URL",
                        stroke="#D97706", badge="GOVERN & PUBLISH", badge_fill="#B45309", icons=["shield", "approval", "vm"])

    # Layer 3: Azure AI Services & Target Connectors
    d.add_group(24, 566, 1572, 350, "Layer 3 — Microsoft Azure AI Foundry, Search, Connectors & Publish Targets", fill="#FFF7ED", stroke="#FDBA74", header_fill="#9A3412", icon="azure")
    c_foundry = d.add_node(44, 616, 368, 132, "Azure AI Foundry (GPT-4.1)",
                           "Reasoning & synthesis model endpoint via Azure.AI.OpenAI / Managed Identity with content guardrails.",
                           stroke="#7C3AED", badge="AZURE AI FOUNDRY", badge_fill="#6D28D9", icons=["foundry", "model"])
    c_search = d.add_node(432, 616, 368, 132, "Foundry IQ (Azure AI Search)",
                          "3072-dim text-embedding-3-large HNSW vector index + semantic reranker over Planview public listings.",
                          stroke="#0284C7", badge="AZURE AI SEARCH", badge_fill="#0369A1", icons=["search", "azure"])
    c_vm = d.add_node(820, 616, 368, 132, "Publish Target: Azure VM / Agent",
                      "Deploys approved solution artifact, dashboard config, or demo container to target VM or Agent showcase.",
                      stroke="#0078D4", badge="AZURE VM TARGET", badge_fill="#0369A1", icons=["vm", "azure"])
    c_pv = d.add_node(1208, 616, 368, 132, "Planview Cloud & NV MSP APIs",
                      "Portfolios, AdaptiveWork, PPM Pro, ProjectPlace, AgilePlace, Viz, Hub, Anvi AI & SCIM user provisioning.",
                      stroke="#EA580C", badge="PLANVIEW CONNECTOR", badge_fill="#C2410C", icons=["planview"])

    c_sf = d.add_node(44, 768, 756, 128, "Connector #2: Salesforce (Hosted MCP & CRM Flows)",
                      "Extends Central MCP Agent to Salesforce editions, Agentforce advisory, Opportunity automation & Closed-Won Deal -> Planview Project sync.",
                      stroke="#0284C7", badge="SALESFORCE MCP", badge_fill="#0369A1", icons=["salesforce", "mcp"])
    c_os = d.add_node(820, 768, 756, 128, "Connector #3: OutSystems (AI SDLC & Mentor Bridge)",
                      "Extends Central MCP Agent to OutSystems ODC AI SDLC blueprint generation, Enterprise Context Graph & Agent Guardrails compliance.",
                      stroke="#DC2626", badge="OUTSYSTEMS AI SDLC", badge_fill="#B91C1C", icons=["outsystems", "mcp"])

    # Connections (adjacent horizontal routing + vertical layer routing — zero card crossings)
    d.add_edge(ep_chat, svc_chat, "Ask KB", color="#2563EB", src_side="bottom", dst_side="top")
    d.add_edge(ep_mcp, svc_mcp, "JSON-RPC", color="#059669", src_side="bottom", dst_side="top")
    d.add_edge(ep_api, svc_wf, "Pipeline", color="#D97706", src_side="bottom", dst_side="top")
    d.add_edge(svc_chat, svc_mcp, "MCP Call", color="#2563EB")
    d.add_edge(svc_mcp, svc_kb, "Query KB", color="#059669")
    d.add_edge(svc_kb, svc_wf, "Grounded Facts", color="#D97706")
    d.add_edge(svc_chat, c_foundry, "GPT-4.1", color="#7C3AED", src_side="bottom", dst_side="top")
    d.add_edge(svc_kb, c_search, "Hybrid Search", color="#0284C7", src_side="bottom", dst_side="top")
    d.add_edge(svc_wf, c_vm, "Publish", color="#0078D4", src_side="bottom", dst_side="top")
    d.add_edge(svc_wf, c_pv, "Provision", color="#EA580C", src_side="bottom", dst_side="top")

    d.save_and_render()


def build_kb_pipeline():
    d = DiagramBuilder(
        "03-Knowledge-Base-Pipeline",
        "Knowledge Base Construction Flow — From Planview Public Listing Sites to Foundry IQ",
        "Automated 5-stage pipeline turning public Planview product pages & licensing guides into a governed hybrid vector index for Central MCP",
        width=1620, height=880
    )

    d.add_group(24, 106, 286, 485, "1. Public Listing Sites", fill="#EFF6FF", stroke="#93C5FD", header_fill="#1D4ED8", icon="web")
    s1_a = d.add_node(42, 158, 250, 128, "Planview.com Catalog",
                      "Public pages for Portfolios, AdaptiveWork, PPM Pro, ProjectPlace, AgilePlace, Viz & Hub.",
                      stroke="#2563EB", badge="PUBLIC WEB", badge_fill="#1D4ED8", icons=["web", "planview"])
    s1_b = d.add_node(42, 304, 250, 128, "Success Center & Pricing",
                      "Planview Anvi AI (AAUs), Planview.Me role guides & FLEX / role licensing models.",
                      stroke="#2563EB", badge="OFFICIAL DOCS", badge_fill="#1D4ED8", icons=["planview"])
    s1_c = d.add_node(42, 450, 250, 122, "Director Tier Playbook",
                      "Tier 1 Basic / Tier 2 Advanced / Tier 3 Enterprise packaging & NV MSP rules.",
                      stroke="#0F766E", badge="CURATED RULES", badge_fill="#0F766E", icons=["shield"])

    d.add_group(344, 106, 286, 485, "2. Extract & Clean", fill="#F0FDF4", stroke="#86EFAC", header_fill="#047857", icon="dotnet")
    s2_a = d.add_node(362, 158, 250, 192, ".NET 8 Ingestion Worker",
                      "Scheduled job fetches approved public URLs with ETag/SHA-256 diff check, strips HTML boilerplate & keeps canonical URLs.",
                      stroke="#059669", badge="CRAWL & PARSE", badge_fill="#047857", icons=["dotnet", "web"])
    s2_b = d.add_node(362, 370, 250, 202, "Azure Blob Raw Snapshot",
                      "Stores versioned raw JSON/HTML snapshots with content hashes for auditability, rollback & zero drift.",
                      stroke="#059669", badge="AZURE STORAGE", badge_fill="#047857", icons=["azure"])

    d.add_group(664, 106, 286, 485, "3. Normalize & Validate", fill="#FFFBEB", stroke="#FCD34D", header_fill="#B45309", icon="shield")
    s3_a = d.add_node(682, 158, 250, 192, "Canonical KB Schema",
                      "Maps facts to planview-public-kb.json (products, tiers, licensingModel, lifecycleStages, sourceUrl).",
                      stroke="#D97706", badge="STRUCTURED KB", badge_fill="#B45309", icons=["planview"])
    s3_b = d.add_node(682, 370, 250, 202, "Citation & Quality Gate",
                      "Ensures 100% sourceUrl attribution and validates Tier 1/2/3 & Planning->Outcome taxonomy tags.",
                      stroke="#D97706", badge="QUALITY GATE", badge_fill="#B45309", icons=["shield"])

    d.add_group(984, 106, 286, 485, "4. Chunk & Embed", fill="#F5F3FF", stroke="#C4B5FD", header_fill="#6D28D9", icon="model")
    s4_a = d.add_node(1002, 158, 250, 192, "Semantic Chunker",
                      "Splits catalog into 400-600 token chunks with product, tier & lifecycle metadata filters.",
                      stroke="#7C3AED", badge="CHUNKING", badge_fill="#6D28D9", icons=["foundry"])
    s4_b = d.add_node(1002, 370, 250, 202, "Foundry Embedding Model",
                      "Generates 3,072-dim dense vectors via Azure AI Foundry text-embedding-3-large model.",
                      stroke="#7C3AED", badge="AI MODEL", badge_fill="#6D28D9", icons=["model", "foundry"])

    d.add_group(1304, 106, 292, 485, "5. Index & Serve via MCP", fill="#FFF7ED", stroke="#FDBA74", header_fill="#C2410C", icon="search")
    s5_a = d.add_node(1322, 158, 256, 192, "Foundry IQ (Azure AI Search)",
                      "Hybrid HNSW Vector + BM25 Keyword + Semantic Reranker index (planview-enterprise-advisory-idx).",
                      stroke="#0284C7", badge="HYBRID INDEX", badge_fill="#0369A1", icons=["search", "azure"])
    s5_b = d.add_node(1322, 370, 256, 202, "Central MCP Retrieval",
                      "Exposes planview_ask_kb & planview_search_kb to AMA Chatbot, GitHub Copilot & Custom Agents.",
                      stroke="#059669", badge="MCP SERVING", badge_fill="#047857", icons=["mcp", "chat"])

    # Bottom Governance Bar
    d.add_group(24, 622, 1572, 224, "Continuous Refresh, Governance & Multi-Connector Reuse", fill="#F1F5F9", stroke="#94A3B8", header_fill="#1E293B", icon="azure")
    g1 = d.add_node(44, 672, 368, 152, "1. Weekly Delta Refresh",
                    "Re-embeds only changed public listing pages (SHA-256 delta), keeping Azure token cost minimal.", stroke="#0078D4", icons=["azure"])
    g2 = d.add_node(432, 672, 368, 152, "2. Architect Approval Gate",
                    "SMEs review pricing or tier updates before promoting new KB snapshots to production.", stroke="#D97706", icons=["approval"])
    g3 = d.add_node(820, 672, 368, 152, "3. Groundedness Evaluations",
                    "Automated Foundry evals verify zero hallucination and 100% citation accuracy on every release.", stroke="#7C3AED", icons=["foundry", "model"])
    g4 = d.add_node(1208, 672, 368, 152, "4. Reuse for Salesforce & OutSystems",
                    "Exact same pipeline indexes Salesforce & OutSystems public docs into connector partitions.", stroke="#EA580C", icons=["salesforce", "outsystems"])

    d.add_edge(s1_a, s2_a, "Fetch", color="#2563EB")
    d.add_edge(s1_b, s2_a, "Parse", color="#2563EB")
    d.add_edge(s2_a, s3_a, "Clean Text", color="#059669")
    d.add_edge(s2_b, s3_b, "Hashes", color="#059669")
    d.add_edge(s3_a, s4_a, "JSON KB", color="#D97706")
    d.add_edge(s3_b, s4_b, "Verified", color="#D97706")
    d.add_edge(s4_a, s5_a, "Chunks", color="#7C3AED")
    d.add_edge(s4_b, s5_a, "Vectors", color="#7C3AED")
    d.add_edge(s5_a, s5_b, "Query", color="#059669", src_side="bottom", dst_side="top")
    d.add_edge(g1, g2, "Diff", color="#475569")
    d.add_edge(g2, g3, "Approve", color="#475569")
    d.add_edge(g3, g4, "Scale", color="#475569")

    d.save_and_render()


def build_govern_publish_flow():
    d = DiagramBuilder(
        "04-Govern-Validate-Approve-Publish-Flow",
        "End-to-End Governed Delivery Flow & Planview 3-Tier Offering Matrix",
        "Client Agent -> Central MCP -> Public KB -> Govern & Build -> Validate -> Approval Gate -> Publish to Azure VM / Live Agent",
        width=1620, height=940
    )

    # Top Band: Exact 6-Stage End-to-End Flow
    d.add_group(24, 106, 1572, 232, "End-to-End Governed Agentic Delivery Pipeline", fill="#EFF6FF", stroke="#93C5FD", header_fill="#0F172A", icon="mcp")
    st1 = d.add_node(42, 158, 228, 158, "1. Client Agent",
                     "GitHub Copilot Agent, Custom Agent, or One-Page AMA Chatbot sends user ask.",
                     stroke="#0F172A", badge="CLIENT", badge_fill="#0F172A", icons=["copilot", "chat"])
    st2 = d.add_node(300, 158, 228, 158, "2. Central MCP + KB",
                     ".NET 8 MCP calls Foundry IQ (Azure AI Search) built from public Planview listings.",
                     stroke="#059669", badge="MCP + KB", badge_fill="#047857", icons=["mcp", "search"])
    st3 = d.add_node(558, 158, 228, 158, "3. Govern & Build",
                     "Azure AI Foundry GPT-4.1 builds solution blueprint, tier sizing & config under policy.",
                     stroke="#7C3AED", badge="BUILD", badge_fill="#6D28D9", icons=["foundry", "model"])
    st4 = d.add_node(816, 158, 228, 158, "4. Validate",
                     "Automated check: KB citations, license tier rules, PII safety & schema integrity.",
                     stroke="#16A34A", badge="VALIDATE", badge_fill="#15803D", icons=["shield"])
    st5 = d.add_node(1074, 158, 228, 158, "5. Send for Approval",
                     "Human-in-the-Loop gate: Architect / Manager reviews artifact & approves or rejects.",
                     stroke="#D97706", badge="APPROVAL", badge_fill="#B45309", icons=["approval"])
    st6 = d.add_node(1332, 158, 246, 158, "6. Publish to VM / Agent",
                     "Approved artifact deploys to Azure VM or Target Showcase Agent for live demo.",
                     stroke="#0078D4", badge="PUBLISH", badge_fill="#0369A1", icons=["vm", "azure"])

    d.add_edge(st1, st2, "", color="#0F172A")
    d.add_edge(st2, st3, "", color="#059669")
    d.add_edge(st3, st4, "", color="#7C3AED")
    d.add_edge(st4, st5, "", color="#16A34A")
    d.add_edge(st5, st6, "Approved", color="#0078D4")

    # Middle Band: Planview Value Lifecycle (From Director Session)
    d.add_group(24, 366, 1572, 166, "Planview Core Business Value Lifecycle (Grounded in Knowledge Base)", fill="#F0FDF4", stroke="#86EFAC", header_fill="#047857", icon="planview")
    lc1 = d.add_node(44, 414, 355, 100, "1. PLANNING",
                     "Strategic priorities, work plans, OKRs, portfolio investments & annual budgets.", stroke="#2563EB", badge="STRATEGY", badge_fill="#1E3A8A", icons=["planview"])
    lc2 = d.add_node(436, 414, 355, 100, "2. EXECUTION",
                     "Milestones (ProjectPlace), Kanban/Agile (AgilePlace) & hybrid delivery (AdaptiveWork).", stroke="#0284C7", badge="DELIVERY", badge_fill="#0369A1")
    lc3 = d.add_node(828, 414, 355, 100, "3. RESOURCES",
                     "Global resource visibility, capacity staffing, project financials & budget redos.", stroke="#059669", badge="CAPACITY", badge_fill="#047857")
    lc4 = d.add_node(1220, 414, 356, 100, "4. OUTCOME",
                     "CTO & CEO visibility, Planview.Me dashboards, Flow ROI (Viz) & Anvi AI.", stroke="#7C3AED", badge="C-SUITE ROI", badge_fill="#6D28D9", icons=["model"])

    d.add_edge(lc1, lc2, "", color="#1D4ED8")
    d.add_edge(lc2, lc3, "", color="#0284C7")
    d.add_edge(lc3, lc4, "", color="#059669")

    # Bottom Band: 3-Tier Planview Offering Matrix
    d.add_group(24, 560, 1572, 356, "Planview 3-Tier Offering Matrix & Best-Fit Qualification (Capability • Attention • Focus • NV AI Agent)", fill="#F8FAFC", stroke="#94A3B8", header_fill="#1E293B", icon="planview")
    d.add_node(44, 610, 492, 284, "TIER 1 — BASIC (10–50 Users)",
               "• Products: ProjectPlace, AgilePlace\n• Focus: Gantt milestones, Kanban boards & team workspaces\n• Pricing Discovery: Simple all-inclusive per-user seats\n• NV MSP: Standard user provisioning & templates\n• Indicative Scope: $15K – $55K / year",
               stroke="#0284C7", badge="FOUNDATION TIER", badge_fill="#0369A1", icons=["planview"])
    d.add_node(564, 610, 492, 284, "TIER 2 — ADVANCED (50–150 Users)",
               "• Products: AdaptiveWork, PPM Pro, Planview.Me, Planview Hub\n• Focus: Resource capacity, project financials, budgets & redos\n• Pricing Discovery: Role tiers (Full/Team/Viewer) + Hub flows\n• NV MSP: Automated user lifecycle & RBAC role mapping\n• Indicative Scope: $60K – $220K / year",
               stroke="#059669", badge="GROWTH TIER", badge_fill="#047857", icons=["planview", "mcp"])
    d.add_node(1084, 610, 492, 284, "TIER 3 — ENTERPRISE (100–5,000+ Users)",
               "• Products: Portfolios (FLEX >100), Viz, Hub, Anvi AI, Planview.Me\n• Focus: CTO/CEO visibility, global resources, what-if budgets & AI\n• Pricing Discovery: Custom FLEX + Admin + Viz + Anvi AAUs\n• NV MSP: Multi-tenant API provisioning + Full NV AI Agent MCP\n• Indicative Scope: $250K – $1.2M+ / year",
               stroke="#7C3AED", badge="ENTERPRISE & AI TIER", badge_fill="#6D28D9", icons=["planview", "foundry", "model"])

    d.save_and_render()


if __name__ == "__main__":
    build_hld()
    build_lld()
    build_kb_pipeline()
    build_govern_publish_flow()
    print("All 4 Draw.io diagrams with service logos and PNG renders completed successfully.")
