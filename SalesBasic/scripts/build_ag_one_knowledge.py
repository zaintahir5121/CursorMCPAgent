#!/usr/bin/env python3
"""Build Sales Basic knowledge notes from the public AG ONE marketplace catalog.

Reads the public product API. Does not call admin, cart, checkout, or platform paths.
"""

from __future__ import annotations

import json
import re
import urllib.request
from pathlib import Path

HOST = "https://ag-one.aventragroup.com"
ROOT = Path(__file__).resolve().parents[1]
OUT_JSON = ROOT / "data" / "knowledge" / "ag-one" / "ag-one-marketplace.json"
OUT_MD = ROOT / "data" / "knowledge" / "ag-one" / "ag-one-marketplace.md"
CACHE = Path("/tmp/agone/fresh")


def fetch(url: str) -> bytes:
    req = urllib.request.Request(url, headers={"User-Agent": "SalesBasicCatalogSync/1.0", "Accept": "application/json"})
    with urllib.request.urlopen(req, timeout=45) as response:
        return response.read()


def unwrap(raw):
    if isinstance(raw, dict) and "data" in raw:
        return raw["data"]
    return raw


def parse_maybe(value):
    if value is None or value == "":
        return None
    if isinstance(value, (dict, list)):
        return value
    if isinstance(value, str):
        text = value.strip()
        if text[:1] in "[{":
            try:
                return json.loads(text)
            except json.JSONDecodeError:
                return text
        return text
    return value


def clean(text) -> str:
    if text is None:
        return ""
    value = str(text).replace("\xa0", " ").replace("&amp;", "&")
    value = re.sub(r"\s+", " ", value).strip()
    return value


def useful_tagline(tagline: str) -> str:
    text = clean(tagline)
    return text if len(text) >= 8 else ""


def money(value) -> str:
    if value is None:
        return ""
    number = float(value)
    if number == 0:
        return "0"
    if number.is_integer():
        return str(int(number))
    return f"{number:.2f}".rstrip("0").rstrip(".")


def plan_lines(product: dict) -> list[str]:
    lines = []
    tiers = product.get("planTiers") or []
    if not isinstance(tiers, list):
        return lines
    for tier in tiers:
        if not isinstance(tier, dict):
            continue
        name = clean(tier.get("planTier"))
        subtitle = clean(tier.get("subtitle"))
        unit = clean(tier.get("priceUnit"))
        if unit in {"0", "0.0"}:
            unit = ""
        bits = [name]
        if subtitle:
            bits.append(subtitle)
        prices = []
        for price in tier.get("prices") or []:
            if not isinstance(price, dict):
                continue
            currency = clean(price.get("currency"))
            actual = price.get("actualPrice")
            discounted = price.get("discountedPrice")
            shown = discounted if discounted not in (None, "") else actual
            if shown in (None, ""):
                continue
            if float(shown) == 0:
                label = "no charge"
            else:
                label = f"{currency} {money(shown)}"
            if actual not in (None, "") and discounted not in (None, "") and float(actual) != float(discounted):
                label += f" (list {currency} {money(actual)})"
            if unit:
                label += f" {unit}"
            prices.append(label)
        users = []
        if tier.get("minUsers") not in (None, "", 0, "0"):
            users.append(f"from {tier.get('minUsers')} users")
        if tier.get("maxUsers") not in (None, ""):
            users.append(f"up to {tier.get('maxUsers')} users")
        line = " — ".join(part for part in bits if part)
        if prices:
            line += ": " + "; ".join(prices)
        if users:
            line += " (" + ", ".join(users) + ")"
        features = [clean(item) for item in (tier.get("features") or []) if clean(item)]
        if features:
            line += ". Includes: " + "; ".join(features[:5])
        if line:
            lines.append(line)
    return lines


def partner_price_lines(product: dict) -> list[str]:
    detail = parse_maybe(product.get("partnerProductDetailJson"))
    if not isinstance(detail, dict):
        return []
    lines = []
    for key, label in (("pricingBusiness", "Business"), ("pricingEnterprise", "Enterprise")):
        block = detail.get(key) or {}
        for variant in block.get("variants") or []:
            for plan in variant.get("plans") or []:
                name = clean(plan.get("plan"))
                monthly = ((plan.get("monthly") or {}).get("discountedPrice")
                           or (plan.get("monthly") or {}).get("actualPrice"))
                yearly = ((plan.get("yearly") or {}).get("discountedPrice")
                          or (plan.get("yearly") or {}).get("actualPrice"))
                currency = clean(plan.get("currency") or "USD")
                piece = f"{label} {name}"
                if monthly not in (None, ""):
                    piece += f": {currency} {money(monthly)} /user/month"
                if yearly not in (None, ""):
                    piece += f", {currency} {money(yearly)} /user/year"
                lines.append(piece)
    return lines


def feature_modules(product: dict) -> list[dict]:
    modules = product.get("featureModules") or []
    parsed = []
    if not isinstance(modules, list):
        return parsed
    for module in modules:
        if not isinstance(module, dict):
            continue
        features = parse_maybe(module.get("features")) or []
        items = []
        if isinstance(features, list):
            for feature in features:
                if not isinstance(feature, dict):
                    continue
                name = clean(feature.get("name"))
                if not name or name.lower() == "coming soon":
                    if feature.get("isComingSoon"):
                        items.append(f"{name or 'A listed feature'} is marked coming soon")
                    continue
                sub = clean(feature.get("subFeature"))
                soon = " (coming soon)" if feature.get("isComingSoon") else ""
                items.append(f"{name}{soon}" + (f" — {sub}" if sub else ""))
        parsed.append({"name": clean(module.get("name")), "features": items})
    return parsed


def capability_bits(product: dict) -> list[str]:
    bits = []
    core = parse_maybe(product.get("coreCapabilitiesJson"))
    if isinstance(core, dict):
        for key in ("aiCapabilities", "automationManagement", "supportSection", "microsoftZeroTrust", "aiHighlights", "whyAgoneSafe"):
            block = core.get(key)
            bits.extend(flatten_cards(block))
        for key in ("packageSection", "businessSection", "challengeSection", "otherSection"):
            bits.extend(flatten_cards(core.get(key)))
    features = parse_maybe(product.get("featuresJson"))
    bits.extend(flatten_cards(features))
    points = parse_maybe(product.get("descriptionPointsJson"))
    if isinstance(points, list):
        bits.extend(clean(item) for item in points if clean(item))
    return [bit for bit in bits if bit]


def flatten_cards(value) -> list[str]:
    value = parse_maybe(value)
    found = []
    if isinstance(value, dict):
        title = clean(value.get("title") or value.get("heading") or value.get("name"))
        body = clean(value.get("description") or value.get("text") or value.get("subheading"))
        if title or body:
            found.append(" — ".join(part for part in (title, body) if part))
        for nested in value.values():
            if isinstance(nested, (dict, list)):
                found.extend(flatten_cards(nested))
    elif isinstance(value, list):
        for item in value:
            found.extend(flatten_cards(item) if isinstance(item, (dict, list)) else ([clean(item)] if clean(item) else []))
    elif isinstance(value, str) and clean(value):
        found.append(clean(value))
    # Keep order, drop duplicates and very short labels.
    unique = []
    seen = set()
    for item in found:
        key = item.lower()
        if len(item) < 8 or key in seen:
            continue
        seen.add(key)
        unique.append(item)
    return unique[:12]


def use_cases(product: dict) -> list[str]:
    block = parse_maybe(product.get("useCasesJson"))
    cards = block.get("cards") if isinstance(block, dict) else block
    return flatten_cards(cards)[:8]


def industries(product: dict) -> list[str]:
    block = parse_maybe(product.get("industriesServedJson"))
    if not isinstance(block, dict):
        return []
    names = []
    for tab in block.get("tabs") or []:
        if isinstance(tab, dict):
            name = clean(tab.get("title") or tab.get("name") or tab.get("label"))
            if name:
                names.append(name)
        elif clean(tab):
            names.append(clean(tab))
    return names[:8]


def display_name(product: dict) -> str:
    name = clean(product.get("name"))
    tag = clean(product.get("cardTag") or product.get("serviceType") or product.get("category"))
    if name.lower() in {"microsoft 365", "salesforce", "planview", "sap"} and tag:
        return f"{name} — {tag}"
    return name


def page_url(product: dict) -> str:
    code = product.get("code") or ""
    if product.get("isProgramOffer"):
        return f"{HOST}/program-offer-details/{code}"
    if product.get("isPartnerProduct"):
        return f"{HOST}/partner-product-details/{code}"
    return f"{HOST}/product-details/{code}"


def commercial_note(product: dict) -> str:
    if product.get("isComingSoon"):
        return "This listing is marked coming soon. Do not invent features or a price. Offer a conversation with the sales team."
    plans = plan_lines(product) or partner_price_lines(product)
    inactive = product.get("pricingPlans") or []
    inactive_only = isinstance(inactive, list) and inactive and not any(isinstance(p, dict) and p.get("isActive") for p in inactive)
    parts = []
    if plans:
        parts.append("Published marketplace plan figures: " + " | ".join(plans) + ".")
        parts.append("These figures are indicative catalogue prices. Personalized pricing needs a marketplace account, and the sales team confirms the quote, discount, and contract.")
    elif clean(product.get("cardStatus")).lower() == "request for quote" or product.get("getQuoteEmail"):
        parts.append("The marketplace asks the buyer to request a quote. The sales team confirms the price.")
    else:
        parts.append("The public listing does not publish a current price. The sales team confirms the commercial terms.")
    if inactive_only and not plans:
        parts.append("Older plan rows on the listing are inactive and are not current prices.")
    return " ".join(parts)


def product_summary(product: dict) -> str:
    name = display_name(product)
    code = clean(product.get("code"))
    bits = [f"{name} ({code}) is listed on the AG ONE marketplace."]
    if product.get("isComingSoon"):
        bits.append("Status: coming soon.")
    category = clean(product.get("category") or product.get("serviceType") or product.get("cardTag"))
    vendor = clean(product.get("vendor") or product.get("cardVendorLine"))
    if category:
        bits.append(f"Category: {category}.")
    if vendor:
        bits.append(f"Vendor: {vendor}.")
    tagline = useful_tagline(product.get("tagline"))
    if tagline:
        bits.append(tagline if tagline.endswith(".") else tagline + ".")
    description = clean(product.get("description") or product.get("cardDescription") or product.get("shortDescription"))
    if description:
        bits.append(description if description.endswith(".") else description + ".")
    elif product.get("isComingSoon"):
        bits.append("The marketplace has not published a full feature list for this listing yet.")
    modules = feature_modules(product)
    if modules:
        bits.append("Feature modules: " + "; ".join(module["name"] for module in modules if module["name"]) + ".")
    caps = capability_bits(product)
    if caps:
        bits.append("Published capabilities: " + "; ".join(caps[:6]) + ".")
    uses = use_cases(product)
    if uses:
        bits.append("Use cases: " + "; ".join(uses[:4]) + ".")
    served = industries(product)
    if served:
        bits.append("Industries named on the listing: " + ", ".join(served) + ".")
    included = product.get("includedProducts") or []
    if included:
        names = [clean(item.get("name")) for item in included if isinstance(item, dict) and clean(item.get("name"))]
        if names:
            bits.append("This package includes " + ", ".join(names) + ".")
    bits.append(commercial_note(product))
    bits.append("When the buyer is ready to buy, book a demo, or confirm a quote, hand the conversation to the AG ONE sales team.")
    return " ".join(bits)


def module_summary(product: dict, module: dict) -> str:
    name = display_name(product)
    features = module["features"]
    text = f"{name} module {module['name']}. "
    if features:
        text += "Published features: " + "; ".join(features) + ". "
    else:
        text += "The marketplace lists this module without published feature detail. "
    text += commercial_note(product)
    return text


def included_summaries(product: dict) -> list[dict]:
    docs = []
    for item in product.get("includedProducts") or []:
        if not isinstance(item, dict):
            continue
        child = {
            "code": item.get("code"),
            "name": item.get("name"),
            "planTiers": item.get("planTiers") or [],
            "featureModules": item.get("featureModules") or [],
            "isComingSoon": False,
            "cardStatus": "",
            "pricingPlans": [],
        }
        for module in feature_modules(child):
            docs.append({
                "id": f"agone-{clean(product.get('code')).lower()}-{clean(item.get('code')).lower()}-{slug(module['name'])}",
                "vendor": "ag-one",
                "title": f"{display_name(product)} includes {clean(item.get('name'))} — {module['name']}",
                "summary": module_summary(child, module),
                "source": page_url(product),
                "tags": tags_for(product, item.get("name"), module["name"]),
            })
        plans = plan_lines(child)
        if plans:
            docs.append({
                "id": f"agone-{clean(product.get('code')).lower()}-{clean(item.get('code')).lower()}-plans",
                "vendor": "ag-one",
                "title": f"{clean(item.get('name'))} plans inside {display_name(product)}",
                "summary": f"{clean(item.get('name'))} is included in {display_name(product)}. " + commercial_note(child),
                "source": page_url(product),
                "tags": tags_for(product, item.get("name"), "pricing plans"),
            })
    return docs


def slug(value: str) -> str:
    text = re.sub(r"[^a-z0-9]+", "-", clean(value).lower()).strip("-")
    return text or "item"


def tags_for(product: dict, *extra: str) -> list[str]:
    tags = ["ag one", "marketplace", clean(product.get("name")).lower(), display_name(product).lower(), clean(product.get("code")).lower()]
    for item in extra:
        if clean(item):
            tags.append(clean(item).lower())
    if product.get("isComingSoon"):
        tags.append("coming soon")
    return [tag for tag in tags if tag]


def load_catalog() -> list[dict]:
    CACHE.mkdir(parents=True, exist_ok=True)
    details_dir = CACHE / "details"
    details_dir.mkdir(parents=True, exist_ok=True)
    listing = unwrap(json.loads(fetch(f"{HOST}/api/products")))
    if isinstance(listing, dict):
        listing = listing.get("items") or listing.get("products") or []
    products = []
    for row in listing:
        code = row["code"]
        path = details_dir / f"{code}.json"
        path.write_bytes(fetch(f"{HOST}/api/products/{code}"))
        products.append(unwrap(json.loads(path.read_text())))
    (CACHE / "products.json").write_text(json.dumps(listing))
    return products


def marketplace_overview(products: list[dict]) -> dict:
    live = [clean(p.get("name")) for p in products if not p.get("isComingSoon")]
    soon = [clean(p.get("name")) + f" ({clean(p.get('code'))})" for p in products if p.get("isComingSoon")]
    summary = (
        "AG ONE Marketplace is Aventra Group's enterprise marketplace. It helps organizations discover, evaluate, and adopt digital solutions. "
        "The public about page describes AI-powered discovery through Nexa, catalogue evaluation, a buying decision, procurement, and activation. "
        "Sales Basic sells from this catalogue. She explains published products and features, qualifies the buyer, recommends a fit, and hands a ready buyer to the sales team. "
        "She does not take payment, sign a contract, or invent a feature the marketplace has not published. "
        f"Products with public detail: {', '.join(live)}. "
        f"Coming soon listings: {', '.join(soon)}. "
        "Support pages say a buyer can schedule a demo before purchase, and that personalized pricing is shown after an account is created. "
        "The sales team confirms quotes, contracts, and anything the listing does not publish. "
        "Marketplace support says data is hosted in secure cloud environments, with region-specific hosting on the Enterprise plan, and that the platform follows Singapore PDPA and, where applicable, GDPR."
    )
    return {
        "id": "agone-marketplace-overview",
        "vendor": "ag-one",
        "title": "AG ONE marketplace overview",
        "summary": summary,
        "source": f"{HOST}/about-ag-one",
        "tags": ["ag one", "marketplace", "nexa", "products", "catalog", "sales"],
    }


def build(products: list[dict]) -> list[dict]:
    docs = [marketplace_overview(products)]
    for product in products:
        code = clean(product.get("code"))
        docs.append({
            "id": f"agone-{code.lower()}",
            "vendor": "ag-one",
            "title": f"{display_name(product)} on AG ONE",
            "summary": product_summary(product),
            "source": page_url(product),
            "tags": tags_for(product, product.get("category"), product.get("serviceType"), "features"),
        })
        if plan_lines(product) or partner_price_lines(product):
            docs.append({
                "id": f"agone-{code.lower()}-plans",
                "vendor": "ag-one",
                "title": f"{display_name(product)} published plans",
                "summary": f"{display_name(product)} pricing on the AG ONE marketplace. " + commercial_note(product),
                "source": page_url(product),
                "tags": tags_for(product, "pricing", "plans", "price", "cost"),
            })
        for module in feature_modules(product):
            docs.append({
                "id": f"agone-{code.lower()}-{slug(module['name'])}",
                "vendor": "ag-one",
                "title": f"{clean(product.get('name'))} — {module['name']}",
                "summary": module_summary(product, module),
                "source": page_url(product),
                "tags": tags_for(product, module["name"], "features"),
            })
        docs.extend(included_summaries(product))
    return docs


def write_markdown(docs: list[dict]) -> str:
    lines = ["# AG ONE marketplace knowledge", "", "Public catalogue notes for Sales Basic.", ""]
    for doc in docs:
        lines.append(f"## {doc['title']}")
        lines.append("")
        lines.append(doc["summary"])
        lines.append("")
        lines.append(f"Source: {doc['source']}")
        lines.append("")
    return "\n".join(lines)


def main() -> None:
    products = load_catalog()
    docs = build(products)
    OUT_JSON.parent.mkdir(parents=True, exist_ok=True)
    OUT_JSON.write_text(json.dumps(docs, ensure_ascii=False, indent=2) + "\n")
    OUT_MD.write_text(write_markdown(docs))
    pages = OUT_JSON.parent / "pages"
    pages.mkdir(parents=True, exist_ok=True)
    for old in pages.glob("*.md"):
        old.unlink()
    grouped: dict[str, list[dict]] = {}
    for doc in docs:
        grouped.setdefault(doc["title"].split(" — ")[0].split(" on AG ONE")[0].split(" published")[0], []).append(doc)
    # One file per product keeps each search chunk on that product.
    by_code: dict[str, list[dict]] = {"overview": [docs[0]]}
    for product in products:
        code = product["code"]
        by_code[code] = [doc for doc in docs if doc["id"] == f"agone-{code.lower()}" or doc["id"].startswith(f"agone-{code.lower()}-")]
    for code, items in by_code.items():
        title = items[0]["title"]
        (pages / f"{code}.md").write_text(write_markdown(items).replace("# AG ONE marketplace knowledge", f"# {title}", 1))
    print(f"Wrote {len(docs)} notes for {len(products)} products to {OUT_JSON}")


if __name__ == "__main__":
    main()
