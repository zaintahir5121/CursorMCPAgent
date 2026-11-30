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


class ReferenceHldBuilder:
    """
    Generates a cleanly layered and grouped top-down High-Level Architecture diagram
    (graph-grid canvas, explicit numbered Layer bands, titled visual grouping containers,
    pastel blue/mint/amber/grey nodes, dashed green Central MCP Agent Core, cylinder
    Session Store, split Observability card, 3 MCP servers, 3 grouped target containers,
    AND native Draw.io layer cells + embedded vector service logos).
    """

    def __init__(self, name: str, title: str, width: int = 1660, height: int = 1080):
        self.name = name
        self.title = title
        self.width = width
        self.height = height
        self.layer_bands = []
        self.containers = []
        self.boxes = []
        self.cylinders = []
        self.split_boxes = []
        self.texts = []
        self.edges = []
        self._id = 20

    def _next_id(self) -> str:
        self._id += 1
        return f"hld_{self._id}"

    def add_layer_band(self, x, y, w, h, layer_tag, title, fill="#F8FAFC", stroke="#CBD5E1",
                       tag_fill="#1D4ED8", title_color="#0F172A"):
        lid = self._next_id()
        self.layer_bands.append({
            "id": lid, "x": x, "y": y, "w": w, "h": h,
            "layer_tag": layer_tag, "title": title,
            "fill": fill, "stroke": stroke, "tag_fill": tag_fill, "title_color": title_color
        })
        return lid

    def add_container(self, x, y, w, h, title="", fill="none", stroke="#52B788",
                      dashed=False, title_y_offset=18, radius=10, title_color="#0F172A", layer_idx=1):
        cid = self._next_id()
        self.containers.append({
            "id": cid, "x": x, "y": y, "w": w, "h": h, "title": title,
            "fill": fill, "stroke": stroke, "dashed": dashed,
            "title_y_offset": title_y_offset, "radius": radius, "title_color": title_color,
            "layer_idx": layer_idx
        })
        return cid

    def add_box(self, x, y, w, h, lines, fill="#D8ECFF", stroke="#5B9BD5",
                text_color="#0F172A", icons=None, font_size=13.0, bold_first=True, radius=8, layer_idx=1):
        bid = self._next_id()
        self.boxes.append({
            "id": bid, "x": x, "y": y, "w": w, "h": h, "lines": lines,
            "fill": fill, "stroke": stroke, "text_color": text_color,
            "icons": icons or [], "font_size": font_size, "bold_first": bold_first,
            "radius": radius, "layer_idx": layer_idx
        })
        return bid

    def add_cylinder(self, x, y, w, h, title, fill="#D8ECFF", stroke="#5B9BD5",
                     text_color="#0F172A", icons=None, layer_idx=2):
        cid = self._next_id()
        self.cylinders.append({
            "id": cid, "x": x, "y": y, "w": w, "h": h, "title": title,
            "fill": fill, "stroke": stroke, "text_color": text_color,
            "icons": icons or [], "layer_idx": layer_idx
        })
        return cid

    def add_split_box(self, x, y, w, h, header, left_lines, right_lines,
                      left_fill="#DAF5E6", left_stroke="#3FA776",
                      right_fill="#D8ECFF", right_stroke="#5B9BD5", outer_stroke="#5B9BD5", layer_idx=2):
        sid = self._next_id()
        self.split_boxes.append({
            "id": sid, "x": x, "y": y, "w": w, "h": h, "header": header,
            "left_lines": left_lines, "right_lines": right_lines,
            "left_fill": left_fill, "left_stroke": left_stroke,
            "right_fill": right_fill, "right_stroke": right_stroke,
            "outer_stroke": outer_stroke, "layer_idx": layer_idx
        })
        return sid

    def add_text(self, x, y, text, font_size=12.5, bold=False, color="#1E293B", layer_idx=2):
        tid = self._next_id()
        self.texts.append({
            "id": tid, "x": x, "y": y, "text": text,
            "font_size": font_size, "bold": bold, "color": color, "layer_idx": layer_idx
        })
        return tid

    def add_edge(self, points, color="#5B8FD1", dashed=False):
        eid = self._next_id()
        self.edges.append({
            "id": eid, "points": points, "color": color, "dashed": dashed
        })
        return eid

    def to_drawio_xml(self) -> str:
        mxfile = ET.Element("mxfile", host="app.diagrams.net", modified="2026-11-29T14:15:00.000Z",
                            agent="EnterpriseMcpAdvisor", version="24.7.17", type="device")
        diagram = ET.SubElement(mxfile, "diagram", id=self.name, name=self.title)
        model = ET.SubElement(diagram, "mxGraphModel", dx="1480", dy="900", grid="1", gridSize="20",
                              guides="1", tooltips="1", connect="1", arrows="1", fold="1",
                              page="1", pageScale="1", pageWidth=str(self.width), pageHeight=str(self.height),
                              math="0", shadow="0")
        root = ET.SubElement(model, "root")
        ET.SubElement(root, "mxCell", id="0")
        # Real Draw.io toggleable Layers
        ET.SubElement(root, "mxCell", id="layer_bg", value="Layer Bands & Title", parent="0")
        ET.SubElement(root, "mxCell", id="layer_1", value="Layer 1: Client & Edge Access", parent="0")
        ET.SubElement(root, "mxCell", id="layer_2", value="Layer 2: Agents, Governance & AI Foundry", parent="0")
        ET.SubElement(root, "mxCell", id="layer_3", value="Layer 3: MCP Integration Layer", parent="0")
        ET.SubElement(root, "mxCell", id="layer_4", value="Layer 4: Knowledge Base, Connectors & Targets", parent="0")
        ET.SubElement(root, "mxCell", id="layer_edges", value="Flow Connectors", parent="0")

        # Title top-left
        t_cell = ET.SubElement(
            root, "mxCell", id=self._next_id(), value=f"<b>{html.escape(self.title)}</b>",
            style="text;html=1;align=left;verticalAlign=middle;whiteSpace=wrap;fontSize=19;fontColor=#0F172A;strokeColor=none;fillColor=none;",
            vertex="1", parent="layer_bg"
        )
        ET.SubElement(t_cell, "mxGeometry", x="36", y="20", width="760", height="34", **{"as": "geometry"})

        # Layer Bands
        for lb in self.layer_bands:
            style = (f"rounded=1;arcSize=4;whiteSpace=wrap;html=1;fillColor={lb['fill']};"
                     f"strokeColor={lb['stroke']};strokeWidth=1.4;verticalAlign=top;align=left;"
                     f"spacingLeft=14;spacingTop=6;fontSize=12;fontStyle=1;fontColor={lb['title_color']};")
            el = ET.SubElement(root, "mxCell", id=lb["id"], value=f"[{html.escape(lb['layer_tag'])}]  {html.escape(lb['title'])}",
                               style=style, vertex="1", parent="layer_bg")
            ET.SubElement(el, "mxGeometry", x=str(lb["x"]), y=str(lb["y"]), width=str(lb["w"]), height=str(lb["h"]), **{"as": "geometry"})

        # Containers
        for c in self.containers:
            parent_layer = f"layer_{c['layer_idx']}"
            dash = "dashed=1;dashPattern=6 5;" if c["dashed"] else ""
            fill_s = c["fill"] if c["fill"] != "none" else "none"
            style = (f"rounded=1;arcSize=6;whiteSpace=wrap;html=1;fillColor={fill_s};"
                     f"strokeColor={c['stroke']};strokeWidth=1.8;{dash}verticalAlign=top;"
                     f"align=left;spacingLeft=12;spacingTop=6;fontSize=11.5;fontStyle=1;fontColor={c['title_color']};")
            el = ET.SubElement(root, "mxCell", id=c["id"], value=html.escape(c["title"]),
                               style=style, vertex="1", parent=parent_layer)
            ET.SubElement(el, "mxGeometry", x=str(c["x"]), y=str(c["y"]), width=str(c["w"]), height=str(c["h"]), **{"as": "geometry"})

        # Split Boxes (Observability)
        for s in self.split_boxes:
            parent_layer = f"layer_{s['layer_idx']}"
            outer = ET.SubElement(
                root, "mxCell", id=s["id"], value=f"<b>{html.escape(s['header'])}</b>",
                style=f"rounded=1;arcSize=8;whiteSpace=wrap;html=1;fillColor=#FFFFFF;strokeColor={s['outer_stroke']};strokeWidth=1.6;verticalAlign=top;align=center;spacingTop=5;fontSize=12.5;fontColor=#0F172A;",
                vertex="1", parent=parent_layer
            )
            ET.SubElement(outer, "mxGeometry", x=str(s["x"]), y=str(s["y"]), width=str(s["w"]), height=str(s["h"]), **{"as": "geometry"})
            half = (s["w"] - 12) // 2
            lcell = ET.SubElement(
                root, "mxCell", id=self._next_id(), value="<br/>".join(html.escape(x) for x in s["left_lines"]),
                style=f"rounded=1;arcSize=8;whiteSpace=wrap;html=1;fillColor={s['left_fill']};strokeColor={s['left_stroke']};strokeWidth=1.5;align=center;verticalAlign=middle;fontSize=11;fontColor=#0F172A;",
                vertex="1", parent=parent_layer
            )
            ET.SubElement(lcell, "mxGeometry", x=str(s["x"] + 4), y=str(s["y"] + 28), width=str(half), height=str(s["h"] - 32), **{"as": "geometry"})
            rcell = ET.SubElement(
                root, "mxCell", id=self._next_id(), value="<br/>".join(html.escape(x) for x in s["right_lines"]),
                style=f"rounded=1;arcSize=8;whiteSpace=wrap;html=1;fillColor={s['right_fill']};strokeColor={s['right_stroke']};strokeWidth=1.5;align=center;verticalAlign=middle;fontSize=11;fontColor=#0F172A;",
                vertex="1", parent=parent_layer
            )
            ET.SubElement(rcell, "mxGeometry", x=str(s["x"] + 8 + half), y=str(s["y"] + 28), width=str(half), height=str(s["h"] - 32), **{"as": "geometry"})

        # Boxes + Embedded Vector Service Logos
        for b in self.boxes:
            parent_layer = f"layer_{b['layer_idx']}"
            formatted = []
            for idx, line in enumerate(b["lines"]):
                esc = html.escape(line)
                formatted.append(f"<b>{esc}</b>" if (idx == 0 and b["bold_first"]) else esc)
            val = "<br/>".join(formatted)
            top_pad = 22 if b["icons"] else 6
            style = (f"rounded=1;arcSize=10;whiteSpace=wrap;html=1;fillColor={b['fill']};"
                     f"strokeColor={b['stroke']};strokeWidth=1.6;align=center;verticalAlign=middle;"
                     f"spacingTop={top_pad};spacingLeft=8;spacingRight=8;fontSize={b['font_size']};fontColor={b['text_color']};")
            el = ET.SubElement(root, "mxCell", id=b["id"], value=val, style=style, vertex="1", parent=parent_layer)
            ET.SubElement(el, "mxGeometry", x=str(b["x"]), y=str(b["y"]), width=str(b["w"]), height=str(b["h"]), **{"as": "geometry"})

            if b["icons"]:
                n_icons = len(b["icons"])
                icon_size = 24
                gap = 6
                total_w = n_icons * icon_size + (n_icons - 1) * gap
                start_x = b["x"] + (b["w"] - total_w) / 2
                iy = b["y"] + 7
                for idx, ik in enumerate(b["icons"]):
                    uri = logo_data_uri(ik)
                    if not uri:
                        continue
                    ic = ET.SubElement(
                        root, "mxCell", id=self._next_id(), value="",
                        style=f"shape=image;html=1;aspect=fixed;imageAspect=1;image={uri};",
                        vertex="1", parent=parent_layer
                    )
                    ET.SubElement(ic, "mxGeometry", x=f"{start_x + idx*(icon_size+gap):.1f}", y=str(iy), width=str(icon_size), height=str(icon_size), **{"as": "geometry"})

        # Cylinders (Session Store)
        for cy in self.cylinders:
            parent_layer = f"layer_{cy['layer_idx']}"
            style = (f"shape=cylinder3;whiteSpace=wrap;html=1;boundedLbl=1;backgroundOutline=1;size=14;"
                     f"fillColor={cy['fill']};strokeColor={cy['stroke']};strokeWidth=1.8;fontSize=12.5;fontStyle=1;fontColor={cy['text_color']};")
            el = ET.SubElement(root, "mxCell", id=cy["id"], value=html.escape(cy["title"]),
                               style=style, vertex="1", parent=parent_layer)
            ET.SubElement(el, "mxGeometry", x=str(cy["x"]), y=str(cy["y"]), width=str(cy["w"]), height=str(cy["h"]), **{"as": "geometry"})

        # Free Labels
        for tx in self.texts:
            parent_layer = f"layer_{tx['layer_idx']}"
            style = f"text;html=1;align=left;verticalAlign=middle;whiteSpace=wrap;fontSize={tx['font_size']};fontStyle={'1' if tx['bold'] else '0'};fontColor={tx['color']};strokeColor=none;fillColor=none;"
            el = ET.SubElement(root, "mxCell", id=tx["id"], value=html.escape(tx["text"]),
                               style=style, vertex="1", parent=parent_layer)
            ET.SubElement(el, "mxGeometry", x=str(tx["x"]), y=str(tx["y"] - 12), width="260", height="24", **{"as": "geometry"})

        # Edges
        for e in self.edges:
            dash = "dashed=1;dashPattern=5 4;" if e["dashed"] else ""
            style = (f"edgeStyle=none;rounded=1;html=1;strokeColor={e['color']};strokeWidth=1.8;"
                     f"endArrow=classic;endFill=1;{dash}")
            el = ET.SubElement(root, "mxCell", id=e["id"], value="", style=style, edge="1", parent="layer_edges")
            geom = ET.SubElement(el, "mxGeometry", relative="1", **{"as": "geometry"})
            ET.SubElement(geom, "mxPoint", x=str(e["points"][0][0]), y=str(e["points"][0][1]), **{"as": "sourcePoint"})
            ET.SubElement(geom, "mxPoint", x=str(e["points"][-1][0]), y=str(e["points"][-1][1]), **{"as": "targetPoint"})
            if len(e["points"]) > 2:
                arr = ET.SubElement(geom, "Array", **{"as": "points"})
                for px, py in e["points"][1:-1]:
                    ET.SubElement(arr, "mxPoint", x=str(px), y=str(py))

        ET.indent(mxfile, space="  ")
        return '<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(mxfile, encoding="unicode")

    def to_html_svg(self) -> str:
        parts = [
            f'<!DOCTYPE html><html><head><meta charset="utf-8"><style>'
            f'*{{box-sizing:border-box;margin:0;padding:0;font-family:"Segoe UI",-apple-system,BlinkMacSystemFont,Roboto,Helvetica,Arial,sans-serif;}}'
            f'body{{background:#FFFFFF;width:{self.width}px;height:{self.height}px;overflow:hidden;}}'
            f'</style></head><body>',
            f'<svg xmlns="http://www.w3.org/2000/svg" width="{self.width}" height="{self.height}" viewBox="0 0 {self.width} {self.height}">',
            '<defs>',
            '<pattern id="minorGrid" width="20" height="20" patternUnits="userSpaceOnUse">'
            '<path d="M 20 0 L 0 0 0 20" fill="none" stroke="#F1F5F9" stroke-width="1"/></pattern>',
            '<pattern id="majorGrid" width="100" height="100" patternUnits="userSpaceOnUse">'
            '<rect width="100" height="100" fill="url(#minorGrid)"/>'
            '<path d="M 100 0 L 0 0 0 100" fill="none" stroke="#E2E8F0" stroke-width="1.2"/></pattern>',
            '<filter id="softShadow" x="-4%" y="-4%" width="108%" height="112%">'
            '<feDropShadow dx="0" dy="1.5" stdDeviation="2" flood-color="#0F172A" flood-opacity="0.06"/></filter>',
        ]
        marker_colors = sorted(set(e["color"] for e in self.edges))
        for idx, col in enumerate(marker_colors):
            parts.append(
                f'<marker id="arr_{idx}" viewBox="0 0 10 10" refX="8.5" refY="5" markerWidth="6.5" markerHeight="6.5" orient="auto-start-reverse">'
                f'<path d="M 0 1 L 10 5 L 0 9 z" fill="{col}"/></marker>'
            )
        color_to_marker = {col: f"arr_{idx}" for idx, col in enumerate(marker_colors)}
        parts.append('</defs>')

        # Clean graph-grid paper canvas
        parts.append(f'<rect x="0" y="0" width="{self.width}" height="{self.height}" fill="#FFFFFF"/>')
        parts.append(f'<rect x="0" y="0" width="{self.width}" height="{self.height}" fill="url(#majorGrid)"/>')

        # Top Title + Service Logo Legend Strip
        parts.append(f'<text x="36" y="42" fill="#0F172A" font-size="21" font-weight="700">{html.escape(self.title)}</text>')
        legend_icons = [
            ("azure", "Azure"), ("foundry", "AI Foundry"), ("model", "GPT-4.1"),
            ("search", "AI Search"), ("mcp", "MCP"), ("dotnet", ".NET 8"), ("planview", "Planview")
        ]
        lx = self.width - 36 - len(legend_icons) * 96
        for ik, lbl in legend_icons:
            parts.append(f'<rect x="{lx}" y="20" width="88" height="28" rx="6" fill="#FFFFFF" stroke="#CBD5E1" stroke-width="1"/>')
            parts.append(f'<image href="{logo_data_uri(ik)}" x="{lx+5}" y="24" width="20" height="20"/>')
            parts.append(f'<text x="{lx+30}" y="38" fill="#334155" font-size="11" font-weight="600">{html.escape(lbl)}</text>')
            lx += 96

        # Horizontal Architectural Layer Bands
        for lb in self.layer_bands:
            x, y, w, h = lb["x"], lb["y"], lb["w"], lb["h"]
            parts.append(
                f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="12" '
                f'fill="{lb["fill"]}" fill-opacity="0.72" stroke="{lb["stroke"]}" stroke-width="1.5"/>'
            )
            tag_w = max(72, len(lb["layer_tag"]) * 7.5 + 18)
            parts.append(f'<rect x="{x+12}" y="{y+9}" width="{tag_w:.0f}" height="22" rx="5" fill="{lb["tag_fill"]}"/>')
            parts.append(f'<text x="{x+12+tag_w/2:.1f}" y="{y+24}" text-anchor="middle" fill="#FFFFFF" font-size="10.5" font-weight="700">{html.escape(lb["layer_tag"])}</text>')
            parts.append(f'<text x="{x+22+tag_w:.1f}" y="{y+24}" fill="{lb["title_color"]}" font-size="12.5" font-weight="700">{html.escape(lb["title"])}</text>')

        # Containers / Group Boxes
        for c in self.containers:
            dash_attr = ' stroke-dasharray="6,5"' if c["dashed"] else ""
            parts.append(
                f'<rect x="{c["x"]}" y="{c["y"]}" width="{c["w"]}" height="{c["h"]}" rx="{c["radius"]}" '
                f'fill="{c["fill"]}" stroke="{c["stroke"]}" stroke-width="1.7"{dash_attr}/>'
            )
            if c["title"]:
                parts.append(
                    f'<text x="{c["x"] + 12}" y="{c["y"] + c["title_y_offset"]}" fill="{c["title_color"]}" '
                    f'font-size="11.5" font-weight="700">{html.escape(c["title"])}</text>'
                )

        # Edges (drawn cleanly above containers, below boxes)
        for e in self.edges:
            d_str = "M " + " L ".join(f"{px:.1f} {py:.1f}" for px, py in e["points"])
            dash_attr = ' stroke-dasharray="5,4"' if e["dashed"] else ""
            parts.append(
                f'<path d="{d_str}" fill="none" stroke="{e["color"]}" stroke-width="1.9"{dash_attr} '
                f'stroke-linejoin="round" marker-end="url(#{color_to_marker[e["color"]]})"/>'
            )

        # Split Boxes (Observability)
        for s in self.split_boxes:
            x, y, w, h = s["x"], s["y"], s["w"], s["h"]
            parts.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="8" fill="#FFFFFF" stroke="{s["outer_stroke"]}" stroke-width="1.6" filter="url(#softShadow)"/>')
            parts.append(f'<text x="{x + w/2:.1f}" y="{y + 20}" text-anchor="middle" fill="#0F172A" font-size="12.5" font-weight="700">{html.escape(s["header"])}</text>')
            half = (w - 10) / 2
            parts.append(f'<rect x="{x + 3}" y="{y + 28}" width="{half:.1f}" height="{h - 31}" rx="6" fill="{s["left_fill"]}" stroke="{s["left_stroke"]}" stroke-width="1.5"/>')
            ly = y + 28 + (h - 31) / 2 - ((len(s["left_lines"]) - 1) * 15) / 2 + 4
            for line in s["left_lines"]:
                parts.append(f'<text x="{x + 3 + half/2:.1f}" y="{ly:.1f}" text-anchor="middle" fill="#0F172A" font-size="11.5" font-weight="600">{html.escape(line)}</text>')
                ly += 15
            rx = x + 7 + half
            parts.append(f'<rect x="{rx:.1f}" y="{y + 28}" width="{half:.1f}" height="{h - 31}" rx="6" fill="{s["right_fill"]}" stroke="{s["right_stroke"]}" stroke-width="1.5"/>')
            ry = y + 28 + (h - 31) / 2 - ((len(s["right_lines"]) - 1) * 15) / 2 + 4
            for line in s["right_lines"]:
                parts.append(f'<text x="{rx + half/2:.1f}" y="{ry:.1f}" text-anchor="middle" fill="#0F172A" font-size="11.5" font-weight="600">{html.escape(line)}</text>')
                ry += 15

        # Boxes + Embedded Vector Service Logos
        for b in self.boxes:
            x, y, w, h = b["x"], b["y"], b["w"], b["h"]
            parts.append(
                f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{b["radius"]}" '
                f'fill="{b["fill"]}" stroke="{b["stroke"]}" stroke-width="1.6" filter="url(#softShadow)"/>'
            )
            text_top = y
            if b["icons"]:
                n_icons = len(b["icons"])
                icon_size = 24
                gap = 6
                total_w = n_icons * icon_size + (n_icons - 1) * gap
                start_x = x + (w - total_w) / 2
                iy = y + 7
                for idx, ik in enumerate(b["icons"]):
                    uri = logo_data_uri(ik)
                    if uri:
                        parts.append(f'<image href="{uri}" x="{start_x + idx*(icon_size+gap):.1f}" y="{iy}" width="{icon_size}" height="{icon_size}"/>')
                text_top = y + 29

            avail_h = (y + h) - text_top
            line_h = b["font_size"] * 1.3
            block_h = len(b["lines"]) * line_h
            cy = text_top + (avail_h - block_h) / 2 + b["font_size"] * 0.86
            for idx, line in enumerate(b["lines"]):
                weight = "700" if (idx == 0 and b["bold_first"]) else "500"
                fs = b["font_size"] if idx == 0 else max(11.0, b["font_size"] - 1.2)
                parts.append(
                    f'<text x="{x + w/2:.1f}" y="{cy:.1f}" text-anchor="middle" '
                    f'fill="{b["text_color"]}" font-size="{fs}" font-weight="{weight}">{html.escape(line)}</text>'
                )
                cy += line_h

        # Cylinders (Session Store)
        for cy in self.cylinders:
            x, y, w, h = cy["x"], cy["y"], cy["w"], cy["h"]
            ry = 10
            parts.append(
                f'<path d="M {x} {y+ry} L {x} {y+h-ry} A {w/2} {ry} 0 0 0 {x+w} {y+h-ry} L {x+w} {y+ry} Z" '
                f'fill="{cy["fill"]}" stroke="{cy["stroke"]}" stroke-width="1.8" filter="url(#softShadow)"/>'
            )
            parts.append(
                f'<ellipse cx="{x + w/2}" cy="{y + ry}" rx="{w/2}" ry="{ry}" '
                f'fill="#E8F4FF" stroke="{cy["stroke"]}" stroke-width="1.8"/>'
            )
            if cy["icons"]:
                uri = logo_data_uri(cy["icons"][0])
                if uri:
                    parts.append(f'<image href="{uri}" x="{x + w/2 - 10:.1f}" y="{y + 21}" width="20" height="20"/>')
            parts.append(
                f'<text x="{x + w/2:.1f}" y="{y + h - 12}" text-anchor="middle" '
                f'fill="{cy["text_color"]}" font-size="12.5" font-weight="700">{html.escape(cy["title"])}</text>'
            )

        # Free text labels
        for tx in self.texts:
            weight = "700" if tx["bold"] else "500"
            parts.append(
                f'<text x="{tx["x"]}" y="{tx["y"]}" fill="{tx["color"]}" '
                f'font-size="{tx["font_size"]}" font-weight="{weight}">{html.escape(tx["text"])}</text>'
            )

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
    d = ReferenceHldBuilder(
        "01-High-Level-Architecture",
        "High-Level Architecture (Layered & Grouped) — Planview Central MCP, Partner Audit & AI Foundry",
        width=1840, height=1080
    )

    BLUE_FILL, BLUE_STROKE = "#D8ECFF", "#5B9BD5"
    GREEN_FILL, GREEN_STROKE = "#DAF5E6", "#3FA776"
    AMBER_FILL, AMBER_STROKE = "#FFF3D4", "#F2C265"
    AMBER_INNER_FILL, AMBER_INNER_STROKE = "#FFF9EA", "#E5B95C"
    GREY_FILL, GREY_STROKE = "#F3F4F6", "#9CA3AF"
    GREY_CARD_FILL, GREY_CARD_STROKE = "#FFFFFF", "#8D96A5"
    ARROW = "#5B8FD1"

    # ==================== LAYER 1: CLIENT CHANNELS, EDGE SECURITY & IDENTITY ====================
    d.add_layer_band(24, 62, 1792, 148, "LAYER 1", "Client Channels, Partner Portal, Edge Security & Identity (Entra ID / Planview ID OAuth 2.0 + PKCE)",
                     fill="#EFF6FF", stroke="#93C5FD", tag_fill="#1D4ED8", title_color="#1E3A8A")

    # Central API Gateway centered at cx=860 directly above Coordinator Agent (cx=860)!
    d.add_box(50, 104, 290, 88, ["User Interface & Partner Portal", "(Planview Chat, Web, Teams & Copilot)"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["chat", "web"], font_size=11.8, layer_idx=1)
    d.add_box(384, 104, 290, 88, ["Edge Layer", "(WAF, DDoS, Rate Limits,", "Azure API Management)"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["azure"], font_size=11.8, layer_idx=1)
    d.add_box(730, 104, 260, 88, ["Central API Gateway", "(.NET 8 ASP.NET Core)"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["dotnet"], font_size=12.0, layer_idx=1)
    d.add_box(1042, 104, 376, 88, ["Authentication, SSO & Planview ID", "(Entra ID / Okta | OAuth 2.0 + PKCE)"],
              fill=AMBER_FILL, stroke=AMBER_STROKE, icons=["keyvault", "shield"], font_size=11.8, layer_idx=1)
    d.add_box(1468, 104, 324, 88, ["Client MCP Callers", "(GitHub Copilot / Claude / LangGraph)"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["copilot", "mcp"], font_size=11.8, layer_idx=1)

    # Layer 1 horizontal connectors
    d.add_edge([(340, 148), (384, 148)], color=ARROW)       # UI -> Edge
    d.add_edge([(674, 148), (730, 148)], color=ARROW)       # Edge -> API Gateway
    d.add_edge([(990, 148), (1042, 148)], color=ARROW)      # API Gateway -> Auth / Planview ID
    d.add_edge([(1468, 148), (1418, 148)], color=ARROW)     # Client MCP Callers -> Auth / Gateway

    # ==================== LAYER 2: AGENT ORCHESTRATION, GOVERNANCE & AI MODELS ====================
    d.add_layer_band(24, 228, 1792, 434, "LAYER 2", "Central MCP Agent Orchestration, Partner Audit, Governance & Microsoft Azure AI Foundry",
                     fill="#F8FAFC", stroke="#CBD5E1", tag_fill="#047857", title_color="#0F172A")

    # Left Group: Governance, Observability & Cost (x=42..396, w=354, y=272..642)
    d.add_container(42, 272, 354, 370, title="Governance, Observability & Cost",
                    fill="#FFFFFF", stroke="#93C5FD", dashed=False, title_color="#1E3A8A", layer_idx=2)

    d.add_box(64, 304, 310, 78, ["Authorisation & Token Guard", "(RBAC, PKCE Read-Only & Policies)"],
              fill=AMBER_FILL, stroke=AMBER_STROKE, icons=["shield"], font_size=11.8, layer_idx=2)
    d.add_split_box(
        64, 400, 310, 128, "Observability (Azure Monitor)",
        ["Prompts, Agent", "calls, Tool calls", "Citations & Audits"],
        ["CPU, Memory,", "Latency, VM", "utilisation etc."],
        left_fill=GREEN_FILL, left_stroke=GREEN_STROKE,
        right_fill=BLUE_FILL, right_stroke=BLUE_STROKE, outer_stroke=BLUE_STROKE, layer_idx=2
    )
    d.add_box(64, 544, 310, 78, ["Cost Tracker (FinOps)", "(Tokens, FLEX/AAU & Azure Spend)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["azure"], font_size=12.0, layer_idx=2)

    # Center Group: Dashed Green Central MCP Agent Core (x=434..1286, w=852, y=272..642) -> center cx=860
    d.add_container(434, 272, 852, 370, title="Central MCP Agent Core (Planview Advisor + Partner Audit)",
                    fill="#F4FCF7", stroke="#3FA776", dashed=True, title_color="#166534", layer_idx=2)

    # Coordinator Agent centered at x=860 (directly below Central API Gateway cx=860!)
    d.add_box(700, 320, 320, 90, ["Coordinator Agent", "(Central MCP & Audit Orchestrator)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["mcp", "foundry"], font_size=12.2, layer_idx=2)

    # 4 Specialist Agents (3 original + newly added Partner Audit Agent) centered cleanly inside dashed box
    # Centers: cx1=548, cx2=756, cx3=964, cx4=1172 (spacing 208px, width 186px -> 22px gaps)
    d.add_box(455, 492, 186, 114, ["Planview", "Advisor Agent", "(Sizing, Budget & KB)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["planview"], font_size=11.8, layer_idx=2)
    d.add_box(663, 492, 186, 114, ["Solution", "Builder Agent", "(Govern & Estimate)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["foundry"], font_size=11.8, layer_idx=2)
    d.add_box(871, 492, 186, 114, ["Partner Audit", "Agent (OAuth)", "(Bought vs. Used)"],
              fill=AMBER_FILL, stroke=AMBER_STROKE, icons=["planview", "shield"], font_size=11.8, layer_idx=2)
    d.add_box(1079, 492, 186, 114, ["Delivery &", "Publish Agent", "(Approve & VM)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["vm"], font_size=11.8, layer_idx=2)

    # Right Group: AI Safety, Models & Session State (x=1324..1798, w=474, y=272..642)
    d.add_container(1324, 272, 474, 370, title="AI Safety, Azure AI Foundry Models & State",
                    fill="#FFFFFF", stroke="#F2C265", dashed=False, title_color="#92400E", layer_idx=2)

    d.add_box(1344, 304, 210, 78, ["PII Redaction &", "Tenant Isolation"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["shield"], font_size=12.0, layer_idx=2)
    d.add_box(1570, 304, 210, 78, ["Agent Evaluation", "Suite (Validate)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["shield"], font_size=12.0, layer_idx=2)

    # Amber LLM Sub-Group inside Right Group
    d.add_container(1344, 400, 436, 118, title="Azure AI Foundry — LLM & Embeddings",
                    fill=AMBER_FILL, stroke=AMBER_STROKE, dashed=False, title_color="#92400E", layer_idx=2)
    d.add_box(1360, 430, 194, 74, ["Azure Hosted LLM", "(GPT-4.1)"],
              fill=AMBER_INNER_FILL, stroke=AMBER_INNER_STROKE, icons=["foundry", "model"], font_size=12.0, layer_idx=2)
    d.add_box(1570, 430, 194, 74, ["Foundry IQ Model", "(Embeddings)"],
              fill=AMBER_INNER_FILL, stroke=AMBER_INNER_STROKE, icons=["model", "search"], font_size=12.0, layer_idx=2)

    # Session Store Cylinder + labels inside Right Group
    d.add_cylinder(1352, 536, 152, 86, "Session Store", fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["azure"], layer_idx=2)
    d.add_text(1520, 568, "Conversation History", font_size=12.2, bold=True, color="#0F172A", layer_idx=2)
    d.add_text(1520, 596, "Approval & PKCE State", font_size=12.2, bold=True, color="#0F172A", layer_idx=2)

    # ==================== LAYER 3: MODEL CONTEXT PROTOCOL (MCP) INTEGRATION ====================
    d.add_layer_band(24, 682, 1792, 134, "LAYER 3", "Model Context Protocol (MCP) Server Layer",
                     fill="#F0FDF4", stroke="#86EFAC", tag_fill="#059669", title_color="#065F46")

    # 4 MCP Servers aligned directly below the 4 specialist agents (cx=548, 756, 964, 1172)
    d.add_box(455, 724, 186, 74, ["Planview KB", "MCP Server"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["mcp"], font_size=12.0, layer_idx=3)
    d.add_box(663, 724, 186, 74, ["Connectors", "MCP Server"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["mcp"], font_size=12.0, layer_idx=3)
    d.add_box(871, 724, 186, 74, ["Partner Audit &", "Anvi MCP Server"],
              fill=AMBER_FILL, stroke=AMBER_STROKE, icons=["mcp", "planview"], font_size=11.8, layer_idx=3)
    d.add_box(1079, 724, 186, 74, ["Publish & Approval", "MCP Server"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["mcp"], font_size=11.8, layer_idx=3)

    # ==================== LAYER 4: KNOWLEDGE BASE, CONNECTORS, PARTNER AUDIT & TARGETS ====================
    d.add_layer_band(24, 848, 1792, 212, "LAYER 4", "Knowledge Base, Connectors, Partner Tenant Audit (3a–4) & Governed Publish Targets",
                     fill="#F1F5F9", stroke="#94A3B8", tag_fill="#334155", title_color="#0F172A")

    # Group A: Planview Public Knowledge Base (ORIGINAL RESTORED) x=42..424, w=382
    d.add_container(42, 892, 382, 150, title="Planview Public Knowledge Base",
                    fill=GREY_FILL, stroke=GREY_STROKE, radius=8, title_color="#334155", layer_idx=4)
    d.add_box(56, 930, 172, 92, ["Planview Public KB", "(Azure AI Search)"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["search", "planview"], font_size=11.4, layer_idx=4)
    d.add_box(238, 930, 172, 92, ["Tier, Sizing &", "Budget Matrix"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["planview"], font_size=11.4, layer_idx=4)

    # Group B: Enterprise Extensibility Connectors (ORIGINAL RESTORED) x=440..810, w=370
    d.add_container(440, 892, 370, 150, title="Enterprise Extensibility Connectors",
                    fill=GREY_FILL, stroke=GREY_STROKE, radius=8, title_color="#334155", layer_idx=4)
    d.add_box(454, 930, 166, 92, ["Salesforce", "MCP Connector"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["salesforce"], font_size=11.4, layer_idx=4)
    d.add_box(630, 930, 166, 92, ["OutSystems", "AI SDLC"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["outsystems"], font_size=11.4, layer_idx=4)

    # Group C: Partner Tenant Health Check Sources & Output (NEWLY ADDED) x=826..1326, w=500
    d.add_container(826, 892, 500, 150, title="Partner Health Check (3a/3b/3c -> Step 4 Report)",
                    fill="#FFFBEB", stroke="#F59E0B", radius=8, title_color="#92400E", layer_idx=4)
    d.add_box(840, 930, 150, 92, ["Admin REST (3a)", "& Anvi MCP (3b)", "(Logins/Usage)"],
              fill=GREY_CARD_FILL, stroke=AMBER_STROKE, icons=["planview"], font_size=11.0, layer_idx=4)
    d.add_box(1000, 930, 150, 92, ["Partner CRM (3c)", "& Billing", "(Bought SKUs)"],
              fill=GREY_CARD_FILL, stroke=AMBER_STROKE, icons=["azure"], font_size=11.0, layer_idx=4)
    d.add_box(1160, 930, 152, 92, ["License Opt.", "Report (Step 4)", "(Shelfware/Upsell)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["approval"], font_size=11.0, layer_idx=4)

    # Group D: Governed Approval & Publish Targets (ORIGINAL RESTORED) x=1342..1798, w=456
    d.add_container(1342, 892, 456, 150, title="Governed Approval & Publish Targets",
                    fill=GREY_FILL, stroke=GREY_STROKE, radius=8, title_color="#334155", layer_idx=4)
    d.add_box(1356, 930, 136, 92, ["Human", "Approval Gate"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["approval"], font_size=11.2, layer_idx=4)
    d.add_box(1502, 930, 136, 92, ["Publish to", "Azure VM"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["vm", "azure"], font_size=11.2, layer_idx=4)
    d.add_box(1648, 930, 136, 92, ["Publish to", "Live Agent"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["copilot"], font_size=11.2, layer_idx=4)

    # ==================== CLEAN ORTHOGONAL INTER-LAYER CONNECTORS ====================
    # Straight vertical drop: Central API Gateway (cx=860) -> Coordinator Agent (cx=860)
    d.add_edge([(860, 192), (860, 320)], color=ARROW)

    # Coordinator -> 4 Specialist Agents (clean bus at y=452)
    d.add_edge([(860, 410), (860, 452)], color=ARROW)
    d.add_edge([(860, 452), (548, 452), (548, 492)], color=ARROW)
    d.add_edge([(860, 452), (756, 452), (756, 492)], color=ARROW)
    d.add_edge([(860, 452), (964, 452), (964, 492)], color=ARROW)
    d.add_edge([(860, 452), (1172, 452), (1172, 492)], color=ARROW)

    # Central MCP Core <-> Left Group (Authorisation, Observability, Cost Tracker)
    d.add_edge([(700, 348), (374, 348)], color=ARROW)
    d.add_edge([(434, 464), (374, 464)], color=ARROW)
    d.add_edge([(434, 583), (374, 583)], color=ARROW)

    # Central MCP Core <-> Right Group (PII/Eval, Azure AI Foundry, Session Store)
    d.add_edge([(1286, 343), (1344, 343)], color=ARROW)
    d.add_edge([(1286, 459), (1344, 459)], color=ARROW)
    d.add_edge([(1286, 579), (1352, 579)], color=ARROW)

    # Layer 2 (4 Specialist Agents) -> Layer 3 (4 MCP Servers)
    d.add_edge([(548, 606), (548, 724)], color=ARROW)
    d.add_edge([(756, 606), (756, 724)], color=ARROW)
    d.add_edge([(964, 606), (964, 724)], color=ARROW)
    d.add_edge([(1172, 606), (1172, 724)], color=ARROW)

    # Layer 3 (4 MCP Servers) -> Layer 4 (4 Grouped Target Containers) routed cleanly in gap y=832
    d.add_edge([(548, 798), (548, 832), (233, 832), (233, 892)], color=ARROW)
    d.add_edge([(756, 798), (756, 832), (625, 832), (625, 892)], color=ARROW)
    d.add_edge([(964, 798), (964, 832), (1076, 832), (1076, 892)], color="#D97706")
    d.add_edge([(1172, 798), (1172, 832), (1570, 832), (1570, 892)], color=ARROW)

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


def build_partner_license_audit():
    d = ReferenceHldBuilder(
        "05-Partner-License-Audit-Agent",
        "Partner License Health & Upsell Agent — Planview (Malaysia)",
        width=1660, height=1120
    )

    BLUE_FILL, BLUE_STROKE = "#D8ECFF", "#5B9BD5"
    GREEN_FILL, GREEN_STROKE = "#DAF5E6", "#3FA776"
    AMBER_FILL, AMBER_STROKE = "#FFF3D4", "#F2C265"
    GREY_FILL, GREY_STROKE = "#F3F4F6", "#9CA3AF"
    GREY_CARD_FILL, GREY_CARD_STROKE = "#FFFFFF", "#8D96A5"
    ARROW = "#5B8FD1"

    # ==================== LAYER 1: PARTNER CHANNELS, CONSENT & SCHEDULING ====================
    d.add_layer_band(24, 62, 1612, 140, "LAYER 1", "Partner Channels & Scheduling",
                     fill="#EFF6FF", stroke="#93C5FD", tag_fill="#1D4ED8", title_color="#1E3A8A")
    d.add_box(58, 104, 400, 80, ["Partner Account & CS Team", "(Planview partner, Malaysia)"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["chat", "web"], layer_idx=1)
    d.add_box(808, 104, 420, 80, ["Scheduled Audit Run", "(weekly health check or on-demand)"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["azure"], layer_idx=1)
    d.add_box(1258, 104, 350, 80, ["Partner Audit Console", "(.NET 8 Blazor reports & approvals)"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["dotnet"], layer_idx=1)

    d.add_edge([(458, 144), (808, 144)], color=ARROW)
    d.add_edge([(1433, 266), (1433, 184)], color=ARROW, dashed=True)

    # ==================== LAYER 2: AUDIT AGENTS, COORDINATION & GOVERNANCE ====================
    d.add_layer_band(24, 222, 1612, 412, "LAYER 2", "Audit Agents, Coordination & Governance",
                     fill="#F8FAFC", stroke="#CBD5E1", tag_fill="#047857", title_color="#0F172A")

    d.add_container(48, 266, 760, 340, title="Specialist Analysis Agents",
                    fill="#F4FCF7", stroke="#3FA776", dashed=True, title_color="#166534", layer_idx=2)
    d.add_box(68, 306, 228, 250, ["Entitlement Agent", "(bought vs. contracted", "tier, seats & modules)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["planview", "foundry"], font_size=12.3, layer_idx=2)
    d.add_box(316, 306, 228, 250, ["Usage Analyst Agent", "(logins, active users,", "board & project activity)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["search", "model"], font_size=12.3, layer_idx=2)
    d.add_box(564, 306, 228, 250, ["Product Fit Agent", "(shelfware, wrong tier,", "workaround patterns)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["planview", "mcp"], font_size=12.3, layer_idx=2)

    d.add_container(828, 266, 380, 340, title="Partner Audit Coordinator",
                    fill="#FFFFFF", stroke="#3FA776", dashed=False, title_color="#166534", layer_idx=2)
    d.add_box(848, 306, 340, 110, ["Audit Coordinator Agent", "(fan-out per customer tenant,", "merges evidence)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["mcp", "foundry"], font_size=12.3, layer_idx=2)
    d.add_box(848, 436, 340, 110, ["Tenant Isolation Scheduler", "(one isolated run per customer)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["shield"], font_size=12.3, layer_idx=2)

    d.add_container(1228, 266, 380, 340, title="Governance, Consent & FinOps",
                    fill="#FFFFFF", stroke="#F2C265", dashed=False, title_color="#92400E", layer_idx=2)
    d.add_box(1248, 306, 340, 66, ["Customer Consent Gate", "(delegated read-only access only)"],
              fill=AMBER_FILL, stroke=AMBER_STROKE, icons=["keyvault"], font_size=12.2, layer_idx=2)
    d.add_box(1248, 384, 340, 66, ["Read-Only Scope Guard", "(no writes to customer tenants)"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["shield"], font_size=12.2, layer_idx=2)
    d.add_box(1248, 462, 340, 66, ["Tenant Isolation & PII Redaction", "(no cross-customer data mixing)"],
              fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["shield"], font_size=12.2, layer_idx=2)
    d.add_box(1248, 540, 340, 66, ["Cost Tracker (FinOps)", "(tokens, AAUs & Azure spend)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["azure"], font_size=12.2, layer_idx=2)

    d.add_edge([(1018, 416), (1018, 436)], color=ARROW)
    d.add_edge([(848, 361), (808, 361)], color=ARROW)
    d.add_edge([(1228, 361), (1208, 361)], color=ARROW)
    d.add_edge([(1018, 184), (1018, 266)], color=ARROW)

    # ==================== LAYER 3: MCP SERVER LAYER ====================
    d.add_layer_band(24, 646, 1612, 120, "LAYER 3", "MCP Servers",
                     fill="#F0FDF4", stroke="#86EFAC", tag_fill="#059669", title_color="#065F46")
    d.add_box(62, 684, 240, 72, ["Entitlements MCP", "Server (partner data)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["mcp"], font_size=12.3, layer_idx=3)
    d.add_box(520, 684, 350, 72, ["Tenant Admin API MCP", "(Portfolios, AdaptiveWork, AgilePlace, Anvi opt.)"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["mcp", "planview"], font_size=12.3, layer_idx=3)
    d.add_box(900, 684, 250, 72, ["Report & Approval", "MCP Server"],
              fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["mcp"], font_size=12.3, layer_idx=3)

    d.add_edge([(250, 556), (250, 684)], color=ARROW)
    d.add_edge([(530, 556), (530, 684)], color=ARROW)
    d.add_edge([(700, 556), (700, 684)], color=ARROW)
    d.add_edge([(1018, 546), (1018, 684)], color=ARROW)

    # ==================== LAYER 4: DATA SOURCES, TENANTS & OUTPUTS ====================
    d.add_layer_band(24, 780, 1612, 260, "LAYER 4", "Data Sources, Tenants & Outputs",
                     fill="#F1F5F9", stroke="#94A3B8", tag_fill="#334155", title_color="#0F172A")

    d.add_container(48, 820, 470, 200, title="Commercial Entitlements (Partner Data)",
                    fill=GREY_FILL, stroke=GREY_STROKE, radius=8, title_color="#334155", layer_idx=4)
    d.add_box(68, 862, 216, 130, ["Partner CRM & Renewals", "(contracts, seats, tiers)"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["azure"], font_size=12.0, layer_idx=4)
    d.add_box(302, 862, 200, 130, ["Planview Partner Portal", "(purchase export)"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["planview"], font_size=12.0, layer_idx=4)

    d.add_container(540, 820, 540, 200, title="Customer Tenants (read-only admin APIs)",
                    fill=GREY_FILL, stroke=GREY_STROKE, radius=8, title_color="#334155", layer_idx=4)
    d.add_box(558, 862, 164, 130, ["Portfolios SOAP", "UserService", "(RoleKey & licences)"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["planview"], font_size=11.6, layer_idx=4)
    d.add_box(732, 862, 164, 130, ["AdaptiveWork &", "AgilePlace REST", "(users, boards)"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["planview"], font_size=11.6, layer_idx=4)
    d.add_box(906, 862, 164, 130, ["Anvi AI Units", "(if purchased,", "via Anvi MCP)"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["foundry"], font_size=11.6, layer_idx=4)

    d.add_container(1100, 820, 512, 200, title="Customer Optimization & Upsell Report",
                    fill=GREY_FILL, stroke=GREY_STROKE, radius=8, title_color="#334155", layer_idx=4)
    d.add_box(1116, 862, 150, 130, ["Over-Licensed", "Users", "(full seats, 90+ days", "idle or read-only)"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["approval"], font_size=11.4, layer_idx=4)
    d.add_box(1281, 862, 150, 130, ["Unused Products", "(shelfware with", "near-zero activity)"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["planview"], font_size=11.4, layer_idx=4)
    d.add_box(1446, 862, 150, 130, ["Wrong Product Fit", "(upgrade to Portfolios", "or AdaptiveWork)"],
              fill=GREY_CARD_FILL, stroke=GREY_CARD_STROKE, icons=["planview"], font_size=11.4, layer_idx=4)

    d.add_edge([(250, 756), (250, 772), (400, 772), (400, 820)], color=ARROW)
    d.add_edge([(850, 756), (850, 820)], color=ARROW)
    d.add_edge([(1018, 756), (1018, 772), (1520, 772), (1520, 820)], color=ARROW)

    d.add_text(36, 1078,
               "Boundary: Anvi AI works only inside each customer tenant. This partner agent sits outside Anvi and uses "
               "customer-granted read-only APIs plus partner entitlement records.",
               font_size=12.5, bold=True, color="#7C2D12", layer_idx=2)

    d.save_and_render()


def build_partner_oauth_health_check():
    d = ReferenceHldBuilder(
        "06-Partner-OAuth-Health-Check-Flow",
        "Partner Planview Tenant Health Check — OAuth 2.0 + PKCE Flow",
        width=1660, height=1120
    )

    BLUE_FILL, BLUE_STROKE = "#D8ECFF", "#5B9BD5"
    GREEN_FILL, GREEN_STROKE = "#DAF5E6", "#3FA776"
    AMBER_FILL, AMBER_STROKE = "#FFF3D4", "#F2C265"
    PURPLE_FILL, PURPLE_STROKE = "#EDE9FE", "#7C3AED"
    GREY_CARD_FILL, GREY_CARD_STROKE = "#FFFFFF", "#64748B"
    ARROW = "#3B82F6"

    # ==================== STEP 1: PARTNER PORTAL / AGENT UI ====================
    d.add_layer_band(24, 62, 1612, 132, "STEP 1", "Partner Portal / Agent UI (Web / Teams)",
                     fill="#EFF6FF", stroke="#93C5FD", tag_fill="#1D4ED8", title_color="#1E3A8A")
    d.add_box(220, 100, 1220, 80, [
        "YOUR PARTNER PORTAL / AGENT UI (Web / Teams / .NET 8)",
        "Customer Admin clicks \"Connect Planview Tenant & Run Health Check\""
    ], fill=BLUE_FILL, stroke=BLUE_STROKE, icons=["web", "dotnet", "chat"], font_size=13.5, layer_idx=1)

    # ==================== STEP 2: PLANVIEW ID & CORPORATE SSO ====================
    d.add_layer_band(24, 242, 1612, 132, "STEP 2", "Planview ID — Delegated Corporate SSO & Read-Only Consent",
                     fill="#FFFBEB", stroke="#FCD34D", tag_fill="#B45309", title_color="#78350F")
    d.add_box(220, 280, 1220, 80, [
        "PLANVIEW ID (Corporate SSO: Microsoft Entra ID / Okta)",
        "Customer Admin signs in & approves read-only scopes; returns short-lived token"
    ], fill=AMBER_FILL, stroke=AMBER_STROKE, icons=["keyvault", "shield"], font_size=13.5, layer_idx=2)

    # Step 1 -> Step 2 arrow & label
    d.add_edge([(830, 180), (830, 280)], color=ARROW)
    d.add_text(846, 224, "1. OAuth 2.0 + PKCE Redirect", font_size=13.0, bold=True, color="#1E3A8A", layer_idx=2)

    # ==================== STEP 3: PARTNER AUDIT AGENT & 3 PARALLEL SOURCES ====================
    d.add_layer_band(24, 422, 1612, 392, "STEP 3", "Partner Audit Agent (MCP Orchestrator) & Parallel Evidence Collection",
                     fill="#F0FDF4", stroke="#86EFAC", tag_fill="#047857", title_color="#065F46")
    d.add_box(220, 460, 1220, 86, [
        "PARTNER AUDIT AGENT (MCP Orchestrator)",
        "(Claude Agent SDK / LangGraph / GitHub Copilot / .NET 8 Azure AI Foundry)"
    ], fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["mcp", "foundry", "copilot"], font_size=13.5, layer_idx=3)

    # Step 2 -> Step 3 arrow & label
    d.add_edge([(830, 360), (830, 460)], color=ARROW)
    d.add_text(846, 404, "2. Scoped Access Token (Auto-expires)", font_size=13.0, bold=True, color="#92400E", layer_idx=2)

    # Three parallel data source cards (3a, 3b, 3c)
    d.add_box(220, 602, 380, 192, [
        "Planview Admin & Product REST APIs",
        "• Active logins (90-day activity)",
        "• Assigned roles (FLEX / Full / Viewer)",
        "• Module records & board usage"
    ], fill=GREY_CARD_FILL, stroke=BLUE_STROKE, icons=["planview"], font_size=12.6, layer_idx=3)

    d.add_box(640, 602, 380, 192, [
        "Planview Anvi MCP Server",
        "• Strategic vs. basic task use",
        "• Portfolio depth & governance maturity",
        "(Optional — when customer licensed)"
    ], fill=PURPLE_FILL, stroke=PURPLE_STROKE, icons=["planview", "mcp"], font_size=12.6, layer_idx=3)

    d.add_box(1060, 602, 380, 192, [
        "Your Partner CRM / Billing",
        "• Bought seats & contracted SKUs",
        "• License tiers & ACV",
        "• Renewal dates & true-up windows"
    ], fill=GREY_CARD_FILL, stroke=GREEN_STROKE, icons=["azure"], font_size=12.6, layer_idx=3)

    # 3a, 3b, 3c arrows & labels
    d.add_edge([(410, 546), (410, 602)], color=ARROW)
    d.add_text(424, 580, "3a. User & Role Metadata", font_size=12.5, bold=True, color="#1E3A8A", layer_idx=3)

    d.add_edge([(830, 546), (830, 602)], color="#7C3AED")
    d.add_text(844, 580, "3b. Usage Maturity (Optional)", font_size=12.5, bold=True, color="#5B21B6", layer_idx=3)

    d.add_edge([(1250, 546), (1250, 602)], color="#059669")
    d.add_text(1264, 580, "3c. Purchased SKUs", font_size=12.5, bold=True, color="#065F46", layer_idx=3)

    # ==================== STEP 4: CUSTOMER LICENSE & PRODUCT OPTIMIZATION REPORT ====================
    d.add_layer_band(24, 874, 1612, 192, "STEP 4", "Bought vs. Used Reconciliation & Optimization Output",
                     fill="#F1F5F9", stroke="#94A3B8", tag_fill="#0F172A", title_color="#0F172A")

    d.add_container(120, 912, 1420, 138, title="CUSTOMER LICENSE & PRODUCT OPTIMIZATION REPORT",
                    fill="#FFFFFF", stroke="#1E3A8A", dashed=False, radius=10, title_color="#1E3A8A", layer_idx=4)

    d.add_box(144, 944, 436, 92, [
        "Unused \"Shelfware\" Modules",
        "(Near-zero 90d activity -> reclaim at renewal)"
    ], fill="#FEE2E2", stroke="#DC2626", icons=["planview"], font_size=12.5, layer_idx=4)

    d.add_box(612, 944, 436, 92, [
        "Over-licensed Users",
        "(Full FLEX / Enterprise seats -> Viewer / Contributor)"
    ], fill=AMBER_FILL, stroke=AMBER_STROKE, icons=["approval"], font_size=12.5, layer_idx=4)

    d.add_box(1080, 944, 436, 92, [
        "Upsell Signals",
        "(Makeshift Kanban -> Portfolios • Hub • Anvi AAUs)"
    ], fill=GREEN_FILL, stroke=GREEN_STROKE, icons=["planview", "foundry"], font_size=12.5, layer_idx=4)

    # Collector bus from 3a, 3b, 3c -> Step 4 Report
    d.add_edge([(410, 794), (410, 830), (830, 830), (830, 912)], color=ARROW)
    d.add_edge([(830, 794), (830, 912)], color=ARROW)
    d.add_edge([(1250, 794), (1250, 830), (830, 830), (830, 912)], color=ARROW)
    d.add_text(846, 862, "4. Compare Bought vs. Used", font_size=13.0, bold=True, color="#0F172A", layer_idx=4)

    d.add_text(36, 1098,
               "Zero-Trust Partner Boundary: Customer Admin authenticates via Planview ID (OAuth 2.0 + PKCE) with read-only scopes; "
               "tokens auto-expire and Anvi MCP remains strictly tenant-isolated.",
               font_size=12.2, bold=True, color="#334155", layer_idx=2)

    d.save_and_render()


def build_multi_tenant_connection_flow():
    d = DiagramBuilder(
        "07-Multi-Tenant-Connection-And-Data-Access-Flow",
        "Partner Connection Flow — Connecting to Each Customer Planview Tenant & Accessing Data",
        "Per-tenant onboarding → admin SSO consent (PKCE, read-only) → short-lived token → read APIs → isolated normalization → bought-vs-used report → audit log",
        width=1860, height=1480,
    )

    GREEN, AMBER, RED, BLUE, PURPLE = "#047857", "#B45309", "#B91C1C", "#1D4ED8", "#6D28D9"
    ARROW = "#3B82F6"

    prereq = d.add_group(64, 100, 1756, 180,
                         "PARTNER-LEVEL PREREQUISITES (one-time, shared by every tenant) — items needed from the director",
                         fill="#FFFBEB", stroke="#FCD34D", header_fill="#92400E", icon="planview")
    pw, ph, py = 320, 124, 146
    d.add_node(84, py, pw, ph, "Planview ID OAuth client",
               "Public client, PKCE S256, one per environment. Client secret needed? Unknown.",
               fill="#FFFFFF", stroke="#D97706", badge="ITEM 1 · ASSUMPTION", badge_fill=AMBER)
    d.add_node(434, py, pw, ph, "Redirect URIs & read-only scopes",
               "Callback per env. users:read, roles:read, anvi.mcp:read (optional). Scope names are placeholders.",
               fill="#FFFFFF", stroke="#D97706", badge="ITEMS 2 · 3 · ASSUMPTION", badge_fill=AMBER)
    d.add_node(784, py, pw, ph, "Environments & API base URLs",
               "Sandbox vs production endpoints not provided. Portal uses dummy data today.",
               fill="#FEF2F2", stroke="#DC2626", badge="ITEM 4 · UNKNOWN", badge_fill=RED)
    d.add_node(1134, py, pw, ph, "Rate limits & API access terms",
               "Unknown. Assume partner-level quota, so audits run as scheduled per-tenant batches.",
               fill="#FEF2F2", stroke="#DC2626", badge="ITEM 8 · UNKNOWN", badge_fill=RED)
    d.add_node(1484, py, pw, ph, "Partner agreement & contract",
               "Unknown. Needs delegated read access to customer tenants and a partner billing export.",
               fill="#FEF2F2", stroke="#DC2626", badge="ITEM 9 · UNKNOWN", badge_fill=RED)

    tenants = [
        ("my-fin-01", "Kuala Lumpur Digital Bank", "kldigitalbank.planview.com", "Microsoft Entra ID",
         "#EFF6FF", "#3B82F6", "#1E40AF", "#2563EB"),
        ("my-telco-02", "Selangor Telecom Engineering", "selangortelco.planview.com", "Okta Enterprise SSO",
         "#F5F3FF", "#8B5CF6", "#5B21B6", "#7C3AED"),
        ("my-energy-03", "Penang Energy & Industrial PMO", "penangenergy.planview.com", "Microsoft Entra ID",
         "#F0FDF4", "#22C55E", "#166534", "#16A34A"),
    ]
    row_y = [320, 594, 868]
    gw, gh, nw, nh = 1190, 254, 250, 190
    node_x = [84, 384, 684, 984]
    tenant_groups, api_nodes = [], []

    for i, (tid, name, domain, sso, gfill, gstroke, ghead, bus_col) in enumerate(tenants):
        gy = row_y[i]
        g = d.add_group(64, gy, gw, gh,
                        f"TENANT ISOLATION BOUNDARY — {name} ({tid}) · tokens, data and cache never cross this line",
                        fill=gfill, stroke=gstroke, header_fill=ghead, icon="shield")
        tenant_groups.append(g)
        ny = gy + 50
        n1 = d.add_node(node_x[0], ny, nw, nh, "Onboard & register tenant",
                        f"Tenant ID: {tid}\nDomain: {domain}\nCustomer admin contact + SSO: {sso}\nTenant ID format and partner-issued customer ID are unknown.",
                        fill="#FFFFFF", stroke=gstroke, badge="1 ONBOARD · ITEM 5 · ASSUMPTION", badge_fill=AMBER)
        n2 = d.add_node(node_x[1], ny, nw, nh, "Customer admin SSO consent",
                        f"Admin signs in via {sso} at Planview ID.\nPKCE S256: code_challenge + state.\nApproves read-only scopes only.\nExtra API enablement on customer side: unknown.",
                        fill="#FFFFFF", stroke=gstroke, badge="2 CONSENT · ITEM 6 · ASSUMPTION", badge_fill=AMBER)
        n3 = d.add_node(node_x[2], ny, nw, nh, "Per-tenant token issue & storage",
                        f"Short-lived token (15 min), bound to {tid} only.\nHeld in memory, never persisted.\nNo refresh token or secret stored.\nDropped on expiry or revoke.",
                        fill="#FFFFFF", stroke=gstroke, badge="3 TOKEN · ITEM 10 · ASSUMPTION", badge_fill=AMBER)
        n4 = d.add_node(node_x[3], ny, nw, nh, "Partner agent reads tenant APIs",
                        "Entitlements: purchased modules / SKUs.\nRoles: Full / Team / Viewer, FLEX (stated).\nActivity: 90-day logins, boards, records.\nExact endpoints and fields: unknown.",
                        fill="#FFFFFF", stroke=gstroke, badge="4 READ APIS · ITEM 7 · PART STATED", badge_fill=GREEN)
        d.add_edge(n1, n2, "", color=bus_col)
        d.add_edge(n2, n3, "", color=bus_col)
        d.add_edge(n3, n4, "", color=bus_col)
        api_nodes.append((n4, bus_col, ny + nh / 2, gy))

    cp = d.add_group(1300, 320, 520, 802, "PARTNER CONTROL PLANE — shared, tenant-tagged",
                     fill="#F8FAFC", stroke="#64748B", header_fill="#0F172A", icon="mcp")
    norm = d.add_node(1320, 370, 480, 190, "5 · Normalize per tenant",
                      "Map entitlements, roles and activity into one schema.\nTag every record with its tenant ID.\nNo cross-tenant joins or shared cache.\nPII redaction before reporting (assumption).",
                      fill="#FFFFFF", stroke="#0F172A", badge="STEP 5 · ITEM 10 · ASSUMPTION", badge_fill=AMBER,
                      icons=["mcp", "foundry"])
    comp = d.add_node(1320, 595, 480, 200, "6 · Compare bought vs. used",
                      "Bought: seats, SKUs, ACV, renewal from partner CRM / billing (export access is an assumption).\nUsed: 90-day tenant activity.\nProduct and tier packaging: stated by director.",
                      fill="#FFFFFF", stroke="#0F172A", badge="STEP 6 · ITEM 7 · PART STATED", badge_fill=GREEN,
                      icons=["planview", "azure"])
    rep = d.add_node(1320, 830, 480, 250, "7 · Report output (one per tenant)",
                     "Customer License & Product Optimization Report:\n• Unused shelfware modules to reclaim at renewal\n• Over-licensed users to downgrade (Full to Viewer)\n• Upsell signals (Portfolios, Hub, Anvi AAUs)\nDelivered to the partner, not shared across tenants.",
                     fill="#ECFDF5", stroke="#059669", badge="STEP 7 · OUTPUT", badge_fill=GREEN,
                     icons=["approval"])
    d.add_edge(norm, comp, "", color="#0F172A", src_side="bottom", dst_side="top")
    d.add_edge(comp, rep, "", color="#0F172A", src_side="bottom", dst_side="top")

    bus_x = [1266, 1276, 1286]
    for idx, (n4, col, midy, gy) in enumerate(api_nodes):
        d.add_edge(n4, norm, "", color=col,
                   waypoints=[(bus_x[idx], midy), (bus_x[idx], 465)])

    d.add_edge(prereq, tenant_groups[0], "one-time setup applies to every tenant", color="#D97706",
               src_side="bottom", dst_side="top", dashed=True)

    audit = d.add_group(64, 1150, 1756, 186,
                        "AUDIT LOGGING — append-only, tenant-tagged, no tokens or customer PII stored (item 10 · assumption)",
                        fill="#F1F5F9", stroke="#94A3B8", header_fill="#334155", icon="governance")
    aw, ah, ay = 300, 124, 1194
    a1 = d.add_node(84, ay, aw, ah, "Consent events",
                    "Who approved, when, which scopes, which SSO provider.",
                    fill="#FFFFFF", stroke="#64748B", badge="STEP 2", badge_fill=BLUE)
    a2 = d.add_node(414, ay, aw, ah, "Token lifecycle events",
                    "Issued, expired, revoked. Token value never logged.",
                    fill="#FFFFFF", stroke="#64748B", badge="STEP 3", badge_fill=BLUE)
    a3 = d.add_node(744, ay, aw, ah, "Tenant API call events",
                    "Tenant ID, endpoint, scope, timestamp, result.",
                    fill="#FFFFFF", stroke="#64748B", badge="STEP 4", badge_fill=BLUE)
    a4 = d.add_node(1074, ay, aw, ah, "Normalize & compare events",
                    "Records processed per tenant, findings counted.",
                    fill="#FFFFFF", stroke="#64748B", badge="STEPS 5 · 6", badge_fill=BLUE)
    store = d.add_node(1400, ay, 320, ah, "Append-only audit store",
                       "Retention, residency and logging rules are unknown (ask director).",
                       fill="#FEF2F2", stroke="#DC2626", badge="ITEM 10 · UNKNOWN", badge_fill=RED)
    d.add_edge(a1, a2, "", color="#64748B", dashed=True)
    d.add_edge(a2, a3, "", color="#64748B", dashed=True)
    d.add_edge(a3, a4, "", color="#64748B", dashed=True)
    d.add_edge(a4, store, "", color="#64748B", dashed=True)
    d.add_edge(rep, store, "report generated", color="#64748B", dashed=True,
               src_side="bottom", dst_side="top")

    for gid, gy in zip(tenant_groups, row_y):
        d.add_edge(gid, a1, "audit events" if gy == row_y[1] else "", color="#64748B", dashed=True,
                   src_side="left", dst_side="left",
                   waypoints=[(44, gy + gh / 2), (44, ay + ah / 2)])

    d.add_node(64, 1352, 1756, 100, "Legend",
               "Green badge = stated by director (tier packaging, NV MSP, Full / Team / Viewer and FLEX roles). Amber = our assumption, to confirm. "
               "Red = unknown, ask director. ITEM n = number in the director-requirements list (1 client, 2 redirect URIs, 3 scopes, 4 URLs, "
               "5 tenant IDs, 6 consent, 7 products and data, 8 rate limits, 9 contract, 10 security).",
               fill="#FFFFFF", stroke="#CBD5E1", badge="", badge_fill=BLUE)

    d.save_and_render()


if __name__ == "__main__":
    import sys
    if "--only-07" in sys.argv:
        build_multi_tenant_connection_flow()
        sys.exit(0)
    build_hld()
    build_lld()
    build_kb_pipeline()
    build_govern_publish_flow()
    build_partner_license_audit()
    build_partner_oauth_health_check()
    build_multi_tenant_connection_flow()
    print("All 7 Draw.io diagrams with service logos and PNG renders completed successfully.")
