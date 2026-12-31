"""Builds home-preview.html: a new home page for the site, in the app's look (light and dark).

The page is built round what a visitor comes to do: find the system for their software, buy a part, see the work,
get service, read. Every product, price, post, link and software tier is read from the live site, so nothing is
retyped. It is a preview: those are a snapshot, not wired to WordPress.

    python site/pages/build-home-art.py                 # once, and when the app's model changes
    python site/pages/build-home.py [--cache FOLDER]    # FOLDER keeps the fetched pages, to spare the server
"""
import html, os, re, sys, urllib.parse, urllib.request
from html.parser import HTMLParser

SITE = "https://www.dfmrendering.com"
HERE = os.path.dirname(os.path.abspath(__file__))
VOID = set("area base br col embed hr img input link meta source track wbr".split())
CACHE = sys.argv[sys.argv.index("--cache") + 1] if "--cache" in sys.argv else ""


class N:
    def __init__(s, tag, a, p):
        s.tag, s.a, s.p, s.c = tag, a, p, []

    def all(s):
        for c in s.c:
            if isinstance(c, N):
                yield c
                yield from c.all()

    def find(s, cls=None, tag=None):
        return [n for n in s.all() if (not cls or cls in n.a.get("class", "").split()) and (not tag or n.tag == tag)]

    def one(s, cls=None, tag=None):
        r = s.find(cls, tag)
        return r[0] if r else None

    def text(s):
        if s.tag in ("script", "style"):
            return ""
        return re.sub(r"\s+", " ", " ".join(c if isinstance(c, str) else c.text() for c in s.c)).strip()


class P(HTMLParser):
    def __init__(s):
        super().__init__()
        s.root = s.cur = N("root", {}, None)

    def handle_starttag(s, t, a):
        n = N(t, {k: v or "" for k, v in a}, s.cur)
        s.cur.c.append(n)
        if t not in VOID:
            s.cur = n

    def handle_endtag(s, t):
        n = s.cur
        while n and n.tag != t:
            n = n.p
        if n:
            s.cur = n.p

    def handle_data(s, d):
        s.cur.c.append(d)


def get(path):
    name = (path.strip("/") or "home") + ".html"
    if CACHE and os.path.exists(os.path.join(CACHE, name)):
        return open(os.path.join(CACHE, name), encoding="utf-8").read()
    req = urllib.request.Request(SITE + path, headers={"User-Agent": "Mozilla/5.0 (preview-builder)"})
    text = urllib.request.urlopen(req, timeout=90).read().decode("utf-8")
    if CACHE:
        open(os.path.join(CACHE, name), "w", encoding="utf-8").write(text)
    return text


def parse(text):
    p = P()
    p.feed(text)
    return p.root


# ---------------------------------------------------------------- the live home page
tree = parse(get("/"))
part = lambda kind: next(n for n in tree.all() if n.a.get("data-elementor-type") == kind)
page, header, footer = part("wp-page"), part("header"), part("footer")
S = [c for c in page.c if isinstance(c, N) and c.tag not in ("style", "script")]
assert len(S) == 26, f"the home page changed: {len(S)} sections, this script expects 26"

E = lambda t: html.escape(t, quote=True)
FIX = {"رندینگ": "رندرینگ", "50000": "5000", "ضمینه": "زمینه"}  # typos on the live page


def fix(t):
    for a, b in FIX.items():
        t = t.replace(a, b)
    return t


def src(i):
    u = i.a.get("data-lazy-src") or i.a.get("data-src") or i.a.get("src", "")
    return "" if u.startswith("data:") else u


def imgs(node):
    out, seen = [], set()
    for i in node.find(tag="img"):
        u = src(i)
        if u and u not in seen:
            seen.add(u)
            a = i.p
            while a is not None and a.tag != "a":
                a = a.p
            out.append((u, a.a.get("href", "") if a is not None else ""))
    return out


def pic(u, alt, extra="", lazy=True):
    return f'<img src="{E(u)}" alt="{E(alt)}"{" loading=" + chr(34) + "lazy" + chr(34) if lazy else " fetchpriority=" + chr(34) + "high" + chr(34)} decoding="async"{extra}>'


def art(name, w=240, h=None):
    return pic(f"img3d/{name}.webp", "", f' width="{w}" height="{h or w}"')


# ---------------------------------------------------------------- software and the systems for it
def tiers_in(doc):
    """Every block that names a configuration: its spec line (dir=ltr), its product page and its pre-invoice link."""
    for n in doc.all():
        if n.tag not in ("div", "section"):
            continue
        spec = next((c for c in n.c if isinstance(c, N) and c.tag == "p" and c.a.get("dir") == "ltr"), None)
        if spec is None:
            continue
        links = n.find(tag="a")
        factor = next((a for a in links if "/factor/?" in a.a.get("href", "")), None)
        title = next((t for t in [*n.find(tag="h2"), *n.find(tag="strong")] if "|" in t.text()), None)
        full = next((a for a in links if a.text().startswith("مشخصات کامل")), None)
        if factor is None or title is None or full is None:
            continue
        q = urllib.parse.parse_qs(urllib.parse.urlparse(factor.a["href"]).query)
        level, code = [x.strip() for x in title.text().split("|", 1)]
        yield q["mz_app"][0], {"level": level, "code": code, "spec": re.sub(r"\s*\(.*?\)", "", spec.text()), "url": full.a["href"], "quote": factor.a["href"]}


SPEC = {}
for app, t in tiers_in(parse(get("/system-finder/"))):
    SPEC.setdefault(app, []).append(t)
for app, path in (("revit", "/mazesta-revit-workstations/"), ("vray", "/mazesta-vray-workstations/"), ("corona", "/mazesta-corona-workstations/"), ("lumion", "/mazesta-lumion-workstations/")):
    SPEC[app] = [t for a, t in tiers_in(parse(get(path))) if a == app]

# (family, its name, [(app, label, the part of the 3D tower that matters most for it)])
FAMILIES = [
    ("arch", "معماری", [("revit", "Revit", "cpu"), ("lumion", "Lumion", "gpu"), ("d5", "D5 Render", "gpu"), ("sketchup", "SketchUp / Rhino", "cpu"), ("unreal", "Unreal Engine", "gpu")]),
    ("render", "رندر", [("vray", "V-Ray", "gpu"), ("corona", "Corona", "cpu"), ("blender", "Blender Cycles", "gpu"), ("redshift", "Redshift / Octane", "gpu")]),
    ("vfx", "انیمیشن و VFX", [("max", "3ds Max", "cpu"), ("houdini", "Houdini / Maya", "ram")]),
    ("edit", "تدوین", [("adobe", "Premiere / After Effects", "cpu"), ("resolve", "DaVinci Resolve", "gpu")]),
    ("ai", "هوش مصنوعی", [("comfyui", "ComfyUI", "gpu")]),
]
for _, _, items in FAMILIES:
    for app, label, _p in items:
        assert SPEC.get(app), f"no configuration found for {label}"


def parts_of(spec):
    bits = [b.strip() for b in spec.split("·")]
    ram = next((b for b in bits if "RAM" in b), "")
    gpu = next((b for b in bits if "RTX" in b), "")
    return (bits[0] if bits else ""), ram, gpu


def usual(app):
    return min(1, len(SPEC[app]) - 1)  # the middle tier, when there is one


def finder_panel():
    fams = [(k, n) for k, n, _ in FAMILIES] + [("game", "گیمینگ")]
    tabs = "".join(f'<button type="button" role="tab" aria-selected="{"true" if i == 0 else "false"}" data-fam="{k}">{E(n)}</button>' for i, (k, n) in enumerate(fams))
    apps, panes = [], []
    for i, (fam, _, items) in enumerate(FAMILIES):
        chips = "".join(f'<button type="button" aria-pressed="{"true" if i + j == 0 else "false"}" data-app="{a}" data-part="{p}">{E(n)}</button>' for j, (a, n, p) in enumerate(items))
        apps.append(f'<div class="h-apps" data-fam="{fam}"{"" if i == 0 else " hidden"}>{chips}</div>')
        for app, label, _p in items:
            rows = []
            for j, t in enumerate(SPEC[app]):
                cpu, ram, gpu = parts_of(t["spec"])
                bits = "".join(f"<i>{E(x)}</i>" for x in (cpu, gpu, ram) if x)
                on = j == usual(app)
                rows.append(f'<div class="h-cfg{" on" if on else ""}" data-cpu="{E(cpu)}" data-gpu="{E(gpu)}" data-ram="{E(ram)}" data-quote="{E(t["quote"])}">'
                            f'<button type="button" class="pick" aria-pressed="{"true" if on else "false"}"><span class="lvl">{E(t["level"])}</span><b class="num">{E(t["code"])}</b><span class="spec num">{bits}</span></button>'
                            f'<a class="more" href="{E(t["url"])}">مشخصات</a></div>')
            panes.append(f'<div class="h-cfgs" data-app="{app}"{"" if app == "revit" else " hidden"}>{"".join(rows)}'
                         f'<a class="h-custom" href="{SITE}/factor/?mz_app={app}&amp;mz_system=custom">سیستم سفارشی برای {E(label)}</a></div>')
    panes.append(f'<div class="h-cfgs" data-app="game" hidden><p class="h-gametext">سیستم‌های گیمینگ آماده و سفارشی مازستا، با گارانتی بدون قید و شرط سیستم.</p>'
                 f'<a class="h-btn key" href="{SITE}/product-category/systems/gaming-systems/">دیدن سیستم‌های گیمینگ</a>'
                 f'<a class="h-custom" href="{SITE}/pre-invoice-application-form/">سیستم گیمینگ سفارشی</a></div>')
    return f'<div class="h-seg fam" role="tablist" aria-label="نوع کار">{tabs}</div>{"".join(apps)}<div class="h-cfgbox">{"".join(panes)}</div>'


# ---------------------------------------------------------------- pieces of the old page
def menu():
    ul = next(n for n in header.find("menu", "ul"))
    items = []
    for li in [c for c in ul.c if isinstance(c, N) and c.tag == "li"]:
        a = li.one(tag="a")
        title = li.one("el_text").text().replace("🔧", "").strip()
        subs = [x for x in (l.one(tag="a") for l in li.find(tag="li")) if x is not None]
        subs = [(x.text(), x.a.get("href", "")) for x in subs]
        subs = [(t, h) for t, h in subs if t and h not in ("", "#")]
        href = a.a.get("href", "")
        if len(subs) > 1:
            inner = "".join(f'<a href="{E(h)}">{E(t)}</a>' for t, h in subs)
            items.append(f'<details name="h-menu"><summary>{E(title)}</summary><div>{inner}</div></details>')
        else:
            items.append(f'<a class="solo" href="{E(href or (subs[0][1] if subs else "#"))}">{E(title)}</a>')
    assert len(items) >= 4, "the site's menu was not found"
    return "".join(items)


def prices(sec):
    out = []
    for w in S[sec].find("elementor-widget-price-table"):
        t = lambda c: fix(w.one(c).text()) if w.one(c) else ""
        feats = "".join(f"<li>{E(fix(li.text()))}</li>" for li in w.one("elementor-price-table__features-list").find(tag="li"))
        btn = w.one("elementor-price-table__button")
        out.append(f'<article class="h-price"><h3>{E(t("elementor-price-table__heading"))}</h3><p class="from">شروع قیمت <b class="num">{E(t("elementor-price-table__integer-part"))}</b> {E(t("elementor-price-table__currency"))}</p>'
                   f'<ul>{feats}</ul><a class="h-btn key" href="{E(btn.a.get("href", "#"))}">{E(btn.text())}</a><small>{E(t("elementor-price-table__additional_info"))}</small></article>')
    assert len(out) == 3, "price table not found"
    return "".join(out)


def products(*secs):
    """(is it a whole system, card) for every product the old page showed, each once."""
    out, seen = [], set()
    for sec in secs:
        for s in S[sec].find("swiper-slide"):
            name, img = s.one("product-name"), s.one(tag="img")
            if not name or not img or not name.one(tag="a"):
                continue
            a = name.one(tag="a")
            href = a.a.get("href", "")
            if href in seen:
                continue
            seen.add(href)
            price = s.one("price")
            nums = re.findall(r"[\d,]{5,}", price.text()) if price else []
            cost = f'<b class="num">{nums[-1]}</b> <span>تومان</span>' if nums else '<span class="call">تماس بگیرید</span>'
            system = "/shop/systems/" in href
            out.append((system, f'<a class="h-prod{" system" if system else ""}" href="{E(href)}"><span class="shot">{pic(src(img), "")}</span><h3>{E(a.text())}</h3><p>{cost}</p></a>'))
    return out


# twelve, so the grid fills its rows at 6, 4, 3 and 2 across
CATS = [("سیستم‌های آماده", "tower", "systems"), ("پردازنده", "cpu", "cpu"), ("کارت گرافیک", "gpu", "graphic-card"), ("مادربرد", "board", "motherboard"), ("حافظه رم", "ram", "ram-memory"), ("حافظه SSD", "drive", "ssd-drive"),
        ("خنک‌کننده", "fan", "cooling-systems"), ("منبع تغذیه", "psu", "power-supply"), ("کیس", "chassis", "case"), ("مانیتور", "monitor", "monitor"), ("قلم نوری", "tablet", "pen-tablet"), ("لوازم جانبی", "cable", "accessory")]


def stories():
    out = []
    for s in S[1].find("swiper-slide"):
        img, badge, name = s.one(tag="img"), s.one(tag="b"), s.one(tag="span")
        if not img:
            continue
        u = src(img)
        big = re.sub(r"-\d+x\d+(?=\.\w+)", "", u.replace("/webp-express/webp-images/", "/"))
        big = re.sub(r"(\.(jpg|png))\.webp$", r"\1", big)
        out.append({"thumb": u, "big": big, "name": name.text() if name else "", "badge": badge.text() if badge else ""})
    return out


def posts(sec):
    out, seen = [], set()
    for s in S[sec].find("swiper-slide"):
        h4, img = s.one(tag="h4"), s.one(tag="img")
        if not h4 or not img:
            continue
        a = h4.one(tag="a")
        href = a.a.get("href", "")
        if href in seen:
            continue
        seen.add(href)
        cat, date = s.one("blog_category"), s.one("post-date")
        out.append(f'<a class="h-post" href="{E(href)}"><span class="shot">{pic(src(img), "")}</span>'
                   f'<h3>{E(a.text())}</h3><p><span>{E(cat.text() if cat else "")}</span><time>{E(date.text() if date else "")}</time></p></a>')
    return out


def videos():
    out, seen = [], set()
    for a in S[17].find(tag="a"):
        href, im = a.a.get("href", ""), a.one("elementor-carousel-image")
        if "aparat.com" not in href or href in seen or not im:
            continue
        seen.add(href)
        m = re.search(r"url\(['\"]?(.*?)['\"]?\)", im.a.get("style", ""))
        u = m.group(1) if m else im.a.get("data-bg", "")
        if not u:
            continue
        label = im.a.get("aria-label") or os.path.splitext(u.rsplit("/", 1)[-1])[0].replace("-", " ").strip()
        if re.match(r"^[\d\W_]|^photo", label):
            label = "ویدئوی مازستا در آپارات"
        out.append(f'<a class="h-video" href="{E(href)}" target="_blank" rel="noopener">{pic(u, label)}<i aria-hidden="true"></i></a>')
    return out


def why():
    lines = []
    box = S[15].one("elementor-widget-text-editor")
    for p in box.find(tag="p") or box.find(tag="li"):
        t = fix(p.text())
        if len(t) > 20:
            head_, _, rest = t.partition(":")
            lines.append(f"<li><b>{E(head_)}</b><span>{E(rest.strip())}</span></li>")
    counts = []
    for c in S[15].find("elementor-counter"):
        num, title = c.one("elementor-counter-number"), c.one("elementor-counter-title")
        counts.append((int(float(num.a.get("data-to-value", "0"))), title.text()))
    assert lines and len(counts) == 2, "why-Mazesta block not found"
    return counts, "".join(lines)


def footer_bits():
    text = footer.text()
    about = re.search(r"مازستا: ما .*?فراهم می‌?\s?کنیم\.?", text)
    addr = re.search(r"تهران،? .*?واحد \S+", text)
    seal = next((a for a in footer.find(tag="a") if "enamad" in a.a.get("href", "")), None)
    seal_html = ""
    if seal is not None and seal.one(tag="img"):
        seal_html = (f'<a class="seal" href="{E(seal.a["href"])}" target="_blank" rel="noopener" referrerpolicy="origin">'
                     f'<img src="{E(src(seal.one(tag="img")))}" alt="نماد اعتماد الکترونیک" referrerpolicy="origin" loading="lazy"></a>')
    return (about.group(0) if about else ""), (addr.group(0) if addr else ""), seal_html


logo = imgs(header)[0][0]
counts, firsts = why()
about, address, seal = footer_bits()
cases = stories()
goods = products(8, 12, 19)
parts_cards = [c for system, c in goods if not system]
system_cards = [c for system, c in goods if system]
news, arch, clips = posts(10), posts(23), videos()
repair_links = [h for _, h in imgs(S[11]) if "maintenance" in h]
REPAIR = repair_links[0] if repair_links else SITE + "/dfm-vip/professional-service-maintenance-pc/"

QUOTE = SITE + "/pre-invoice-application-form/"
QUICK = [("درخواست پیش فاکتور", QUOTE), ("پیگیری سفارش", SITE + "/order-tracking/"), ("فرم پرداخت آنلاین", SITE + "/online-payment/"), ("فروش اقساطی", SITE + "/instalments/"),
         ("مراحل خرید سیستم", SITE + "/purchasing-steps-from-mazesta/"), ("دانلود درایورها", SITE + "/downloads/"), ("گالری تصاویر", SITE + "/image-gallery/"), ("تماس با ما", SITE + "/contactus/")]
SOCIAL = [("اینستاگرام", "https://www.instagram.com/dfm.rendering/"), ("تلگرام", "https://t.me/DFMRendering"), ("واتساپ", "https://wa.me/989197588700"), ("یوتیوب", "https://www.youtube.com/channel/UCTNEAnPXK_FBlG9PUWYO7_g"),
          ("آپارات", "https://www.aparat.com/DFM"), ("روبیکا", "http://rubika.ir/mazzesta"), ("بله", "http://ble.ir/join/DjEi5p9iS5"), ("چت سایت", "http://goftino.com/c/URVG2q"), ("ترب", "https://torob.com/shop/22008")]


def links(pairs):
    return "".join(f'<a href="{E(u)}">{E(n)}</a>' for n, u in pairs)


def ico(d):
    return f'<svg viewBox="0 0 24 24" aria-hidden="true">{d}</svg>'


I_SEARCH = ico('<circle cx="11" cy="11" r="6.5"/><path d="m16 16 4.500 4.500"/>')
I_MENU = ico('<path d="M4 7h16M4 12h16M4 17h10"/>')
I_USER = ico('<circle cx="12" cy="8" r="4"/><path d="M4 21c1-5 4-7 8-7s7 2 8 7"/>')
I_CART = ico('<path d="M5 8h14l-1 13H6zM9 8V6a3 3 0 0 1 6 0v2"/>')
I_PC = ico('<rect x="5" y="3" width="14" height="18" rx="3"/><path d="M9 8h6M9 12h6"/><circle cx="12" cy="17" r="1"/>')
I_SHOP = ico('<path d="M4 9l1.500-5h13L20 9M4 9h16M5 9v11h14V9M10 20v-6h4v6"/>')
I_TAG = ico('<path d="M3 12V4h8l10 10-8 8z"/><circle cx="8" cy="9" r="1.400"/>')
I_TOOL = ico('<path d="M14.500 6.500a4.500 4.500 0 0 0-6 6L3 18l3 3 5.500-5.500a4.500 4.500 0 0 0 6-6l-3 3-3-3z"/>')
I_CALL = ico('<path d="M5 4h4l2 5-2.500 1.500a11 11 0 0 0 5 5L15 13l5 2v4a2 2 0 0 1-2 2A15 15 0 0 1 3 6a2 2 0 0 1 2-2z"/>')

# the services: (css name, 3D picture, title, words, link, what the link does)
SERVICES = [
    ("repair", "board", "سرویس، عیب‌یابی و تعمیرات", "تخصصی و تضمینی، برای سیستم شما از هر کجا که خریده باشید.", REPAIR, "درخواست سرویس"),
    ("test", "pc", "نرم‌افزار تست و عیب‌یابی مازستا", "وضعیت زنده‌ی قطعات، تست سلامت، بنچمارک و گزارش تحویل سیستم.", SITE + "/mazesta-test/", "معرفی و دانلود"),
    ("tune", "gpu", "اورکلاک و آندرولت", "تنظیم ولتاژ، دما و صدای سیستم.", REPAIR, "مشاوره بگیرید"),
    ("cool", "fan", "کاستوم واترکولینگ", "سیستم خنک‌کننده‌ی آبی سفارشی، همراه با گارانتی.", SITE + "/product-category/cooling-systems/", "دیدن خنک‌کننده‌ها"),
    ("farm", "tower", "رندرباکس و رندرفارم", "توان پردازشی اضافه برای پروژه‌های بزرگ؛ رندرباکس تا ۳۲ واحد تجمیع می‌شود.", SITE + "/renderfarm-cluster-rendering-render-farm-solution/", "آشنایی با رندرفارم"),
    ("case", "chassis", "کیس سفارشی و قابل حمل", "کیس دست‌ساز با ایده و سلیقه‌ی شما، و کیس قابل حمل رندرینگ.", QUOTE, "سفارش کیس"),
]
services = "".join(
    f'<article class="h-svc {k}"><div class="art">{art(a, 640, 720) if a == "pc" else art(a) * (3 if k == "farm" else 1)}</div><div class="txt"><h3>{E(t)}</h3><p>{E(w)}</p><a class="h-go" href="{E(u)}">{E(b)}</a></div></article>'
    for k, a, t, w, u, b in SERVICES)

first = cases[0]
thumbs = "".join(f'<button type="button" class="h-thumb" aria-pressed="{"true" if i == 0 else "false"}" data-big="{E(c["big"])}" data-title="{E(c["name"])}" data-badge="{E(c["badge"])}">{pic(c["thumb"], c["name"])}</button>' for i, c in enumerate(cases))
cats = "".join(f'<a class="h-cat" href="{SITE}/product-category/{slug}/">{art(a)}<span>{E(n)}</span></a>' for n, a, slug in CATS)
trust = "".join(f'<li><b class="num" data-count="{v}">{v:,}</b><span>{E(t)}</span></li>' for v, t in counts)
poster = pic("img3d/pc.webp", "مدل سه‌بعدی یک سیستم مازستا", ' width="640" height="720"', lazy=False)

BODY = f"""
<header class="h-header">
  <div class="h-wrap bar">
    <a class="h-logo" href="{SITE}/" aria-label="مازستا، صفحه‌ی اول">{pic(logo, "مازستا", lazy=False)}</a>
    <nav class="h-nav" aria-label="بخش‌های صفحه"><a href="#finder">انتخاب سیستم</a><a href="#shop">فروشگاه</a><a href="#work">نمونه‌کارها</a><a href="#services">خدمات</a><a href="#mag">مجله</a><i class="mark" aria-hidden="true"></i></nav>
    <div class="tools">
      <button class="h-ico" type="button" data-open="search" aria-label="جستجو">{I_SEARCH}</button>
      <button class="h-ico" id="h-theme" type="button" aria-label="تغییر تم روشن و تیره"><span></span></button>
      <a class="h-ico account" href="{SITE}/my-account/" aria-label="ورود به حساب">{I_USER}</a>
      <a class="h-ico" href="{SITE}/cart/" aria-label="سبد خرید">{I_CART}</a>
      <button class="h-ico" type="button" data-open="menu" aria-label="همه‌ی بخش‌های سایت">{I_MENU}</button>
      <a class="h-btn primary quote" href="{QUOTE}">پیش فاکتور</a>
    </div>
  </div>
</header>

<main>
<section class="h-finder h-wrap" id="finder">
  <div class="panel">
    <h1>سیستمتان را برای چه کاری می‌خواهید؟</h1>
    <p class="lead">نرم‌افزارتان را انتخاب کنید، پیکربندی‌های پیشنهادی مازستا را ببینید و همان‌جا پیش‌فاکتور بگیرید.</p>
    {finder_panel()}
    <div class="h-acts"><a class="h-btn primary" id="h-quote" href="{E(SPEC["revit"][usual("revit")]["quote"])}">درخواست پیش‌فاکتور</a><button class="h-btn" type="button" data-open="prices">لیست قیمت ۱۴۰۵</button></div>
  </div>
  <div class="stage">
    <div class="h-model">{poster}</div>
    <span class="h-tag cpu num" hidden></span><span class="h-tag gpu num" hidden></span><span class="h-tag ram num" hidden></span>
    <p class="h-pickline" aria-live="polite">کیس را بکشید تا بچرخد؛ روی هر قطعه بزنید.</p>
  </div>
  <ul class="h-trust">{trust}<li><b>بدون قید و شرط</b><span>گارانتی سیستم</span></li><li><b>پیش از اسمبل</b><span>بررسی قطعات نو و پلمپ</span></li></ul>
</section>

<section class="h-sec" id="shop"><div class="h-wrap">
  <div class="h-head"><h2>فروشگاه</h2><a class="h-more" href="{SITE}/online-shopping/">همه‌ی محصولات</a></div>
  <div class="h-cats">{cats}</div>
  <div class="h-shelfbar"><div class="h-seg" role="tablist" aria-label="ویترین"><button type="button" role="tab" aria-selected="true" data-tab="parts">تازه‌های فروشگاه</button><button type="button" role="tab" aria-selected="false" data-tab="systems">سیستم‌های آماده</button></div>
    <div class="h-pager"><button type="button" class="h-ico prev" aria-label="قبلی">›</button><button type="button" class="h-ico next" aria-label="بعدی">‹</button></div></div>
  <div class="h-shelf" data-pane="parts" tabindex="0" role="region" aria-label="تازه‌های فروشگاه">{"".join(parts_cards)}</div>
  <div class="h-shelf" data-pane="systems" tabindex="0" role="region" aria-label="سیستم‌های آماده" hidden>{"".join(system_cards)}</div>
</div></section>

<section class="h-sec" id="work"><div class="h-wrap">
  <div class="h-head"><h2>ساخته‌ی دست مازستا</h2><a class="h-more" href="{SITE}/image-gallery/">گالری تصاویر</a></div>
  <div class="h-work">
    <figure class="h-screen"><img id="h-big" src="{E(first["big"])}" data-thumb="{E(first["thumb"])}" alt="{E(first["name"])}" loading="lazy" decoding="async"><figcaption><b>{E(first["name"])}</b><span>{E(first["badge"])}</span></figcaption></figure>
    <div class="side">
      <p>کیس‌های دست‌ساز، طرح‌های اختصاصی و سیستم‌های تحویل‌شده. هر طرح را انتخاب کنید تا بزرگ ببینید.</p>
      <div class="h-thumbs">{thumbs}</div>
      <a class="h-btn key" href="{QUOTE}">طرح خودتان را سفارش دهید</a>
    </div>
  </div>
  <h3 class="h-mini">ویدئوها</h3>
  <div class="h-shelf videos" tabindex="0" role="region" aria-label="ویدئوها">{"".join(clips)}</div>
</div></section>

<section class="h-sec" id="services"><div class="h-wrap">
  <div class="h-head"><h2>خدمات مازستا</h2><a class="h-more" href="{E(REPAIR)}">سرویس و تعمیرات</a></div>
  <div class="h-svcs">{services}</div>
  <details class="h-why"><summary>چرا مازستا؟</summary><ul>{firsts}</ul></details>
</div></section>

<section class="h-sec" id="mag"><div class="h-wrap">
  <div class="h-head"><h2>مجله‌ی مازستا</h2><div class="h-seg" role="tablist" aria-label="دسته‌ی مطالب"><button type="button" role="tab" aria-selected="true" data-tab="news">خبرها</button><button type="button" role="tab" aria-selected="false" data-tab="arch">معماری</button></div><a class="h-more" href="{SITE}/category/dfm-news/">همه‌ی مطالب</a></div>
  <div class="h-posts" data-pane="news">{"".join(news[:4])}</div>
  <div class="h-posts" data-pane="arch" hidden>{"".join(arch[:4])}</div>
  <div class="h-lab"><div><h3>Performance Lab</h3><p>مقایسه‌ی پردازنده و کارت گرافیک با اعداد دیتابیس بنچمارک مازستا، برای Blender، Revit، Premiere و نرم‌افزارهای دیگر.</p></div><a class="h-btn key" href="{SITE}/">مقایسه‌ی قطعات</a></div>
</div></section>
</main>

<footer class="h-footer" id="contact">
  <div class="h-wrap grid">
    <div><a class="h-logo" href="{SITE}/">{pic(logo, "مازستا")}</a><p>{E(about)}</p>{seal}</div>
    <nav aria-label="دسترسی سریع"><h4>دسترسی سریع</h4>{links(QUICK)}</nav>
    <div><h4>تماس</h4><a class="num big" href="tel:+982141139">021-41139</a><a class="num" href="mailto:info@dfmrendering.com">info@dfmrendering.com</a><p>{E(address)}</p><div class="h-social">{links(SOCIAL)}</div></div>
  </div>
</footer>

<nav class="h-dock" aria-label="دسترسی سریع در موبایل"><a href="#finder">{I_PC}<span>سیستم</span></a><a href="#shop">{I_SHOP}<span>فروشگاه</span></a><button type="button" data-open="prices">{I_TAG}<span>قیمت</span></button><a href="#services">{I_TOOL}<span>خدمات</span></a><a href="tel:+982141139">{I_CALL}<span>تماس</span></a></nav>

<dialog class="h-dlg prices" data-dlg="prices" aria-label="لیست قیمت"><div class="top"><h2>قیمت سیستم‌ها در سال ۱۴۰۵</h2><button type="button" class="h-ico close" aria-label="بستن">✕</button></div>
  <p class="note">شروع قیمت هر رده؛ پیکربندی نهایی با مشاوره‌ی رایگان.</p>
  <div class="h-seg" role="tablist"><button type="button" role="tab" aria-selected="true" data-tab="pr">رندرینگ</button><button type="button" role="tab" aria-selected="false" data-tab="pa">هوش مصنوعی</button></div>
  <div class="h-prices" data-pane="pr">{prices(3)}</div><div class="h-prices" data-pane="pa" hidden>{prices(22)}</div>
</dialog>
<dialog class="h-dlg search" data-dlg="search" aria-label="جستجو"><div class="top"><h2>جستجو</h2><button type="button" class="h-ico close" aria-label="بستن">✕</button></div>
  <form action="{SITE}/" method="get" role="search"><input type="search" name="s" placeholder="نام قطعه، نرم‌افزار یا موضوع …" aria-label="عبارت جستجو"><button type="submit" class="h-btn primary">بگرد</button></form>
  <div class="h-quick">{links(QUICK)}</div>
</dialog>
<dialog class="h-dlg menu" data-dlg="menu" aria-label="همه‌ی بخش‌ها"><div class="top"><h2>همه‌ی بخش‌ها</h2><button type="button" class="h-ico close" aria-label="بستن">✕</button></div>
  <div class="h-menu">{menu()}</div><div class="h-quick">{links(QUICK)}</div>
</dialog>
"""

STYLE = open(os.path.join(HERE, "home.css"), encoding="utf-8").read()
SCRIPT = open(os.path.join(HERE, "home.js"), encoding="utf-8").read()
assert "&" not in SCRIPT, "WordPress mangles '&' in inline scripts"
assert os.path.exists(os.path.join(HERE, "home3d.js")), "run build-home-art.py first"

out = ('<!doctype html>\n<html lang="fa" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">'
       '<title>مازستا · پیش‌نمایش صفحه‌ی اول</title>'
       '<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin><link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=Archivo:wdth,wght@62..125,400..800&family=Vazirmatn:wght@300..900&display=swap">'
       f'</head><body style="margin:0">\n<style>\n{STYLE}</style>\n<div id="mzh">{BODY}</div>\n<script>\n{SCRIPT}</script>\n</body></html>\n')
with open(os.path.join(HERE, "home-preview.html"), "w", encoding="utf-8", newline="\n") as f:
    f.write(out)

# self-check: nothing the old page offered has gone missing on the way
for name, n, least in (("software", sum(len(a) for _, _, a in FAMILIES), 14), ("cases", len(cases), 8), ("parts", len(parts_cards), 6), ("systems", len(system_cards), 5),
                       ("news", len(news), 4), ("architecture", len(arch), 3), ("videos", len(clips), 6), ("categories", len(CATS), 12)):
    print(f"{name}: {n}")
    assert n >= least, f"{name}: only {n}"
print("home-preview.html", len(out.encode()) // 1024, "KB")
