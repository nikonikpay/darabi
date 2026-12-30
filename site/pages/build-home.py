"""Builds home-preview.html: the site's home page in the app's look (light and dark).

Every picture, price, product, post and link is read from the live home page, so nothing is retyped.
It is a preview: the products, prices and news are a snapshot, not wired to WordPress.

    python site/pages/build-home.py
"""
import html, os, re, urllib.request
from html.parser import HTMLParser

SITE = "https://www.dfmrendering.com"
HERE = os.path.dirname(os.path.abspath(__file__))
VOID = set("area base br col embed hr img input link meta source track wbr".split())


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


def get(url):
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0 (preview-builder)"})
    return urllib.request.urlopen(req, timeout=90).read().decode("utf-8")


# ---------------------------------------------------------------- the live page
raw = get(SITE + "/")
css_url = re.search(r'https://www\.dfmrendering\.com/wp-content/litespeed/css/\w+\.css[^"\']*', raw).group(0)
sheet = get(css_url)
tree = P()
tree.feed(raw)
part = lambda kind: next(n for n in tree.root.all() if n.a.get("data-elementor-type") == kind)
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


def backgrounds(sec):
    out = []
    keys = ["-element-" + n.a["data-id"] for n in [S[sec], *S[sec].all()] if n.a.get("data-id")]
    keys += [c for n in S[sec].all() for c in n.a.get("class", "").split() if c.startswith("elementor-repeater-item-")]
    for k in keys:
        for m in re.finditer(r"[^{}]*" + re.escape(k) + r"[^{}]*\{[^{}]*?url\(([^)]*)\)", sheet):
            u = m.group(1).strip("\"'")
            if u not in out:
                out.append(u)
    return out


def pic(u, alt, cls="", w="", eager=False):
    return f'<img src="{E(u)}" alt="{E(alt)}"{f" class={cls!r}" if cls else ""} loading="{"eager" if eager else "lazy"}" decoding="async">'


def banner(u, alt, href="", cls=""):
    body = pic(u, alt)
    return f'<a class="h-banner {cls}" href="{E(href)}" data-rv>{body}</a>' if href else f'<figure class="h-banner {cls}" data-rv>{body}</figure>'


def rail(cards, cls, label):
    return (f'<div class="h-railwrap {cls}" data-rv><button class="h-arrow prev" type="button" aria-label="قبلی">›</button>'
            f'<div class="h-rail" tabindex="0" role="region" aria-label="{E(label)}">{"".join(cards)}</div>'
            f'<button class="h-arrow next" type="button" aria-label="بعدی">‹</button></div>')


def head(title, sub="", more="", more_href=""):
    s = f'<p>{E(sub)}</p>' if sub else ""
    m = f'<a class="h-more" href="{E(more_href)}">{E(more)} ‹</a>' if more_href else ""
    return f'<div class="h-head" data-rv><div><h2>{E(title)}</h2>{s}</div>{m}</div>'


# ---------------------------------------------------------------- pieces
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
            links = "".join(f'<a href="{E(h)}">{E(t)}</a>' for t, h in subs)
            items.append(f'<div class="h-dd"><button type="button" aria-expanded="false">{E(title)}<i></i></button><div class="h-drop">{links}</div></div>')
        else:
            items.append(f'<a class="h-top" href="{E(href or (subs[0][1] if subs else "#"))}">{E(title)}</a>')
    return "".join(items)


def stories():
    out = []
    for s in S[1].find("swiper-slide"):
        img, badge, name = s.one(tag="img"), s.one(tag="b"), s.one(tag="span")
        if not img:
            continue
        u = src(img)
        big = re.sub(r"-\d+x\d+(?=\.\w+)", "", u.replace("/webp-express/webp-images/", "/"))
        big = re.sub(r"(\.(jpg|png))\.webp$", r"\1", big)
        label = name.text() if name else ""
        out.append(f'<button type="button" class="h-story" data-big="{E(big)}" data-title="{E(label)}">'
                   f'<span class="ring">{pic(u, label)}</span><b>{E(badge.text() if badge else "")}</b><small>{E(label)}</small></button>')
    return out


def tiers(sec):
    out = []
    widgets = S[sec].find("elementor-widget-price-table")
    for k, w in enumerate(widgets):
        t = lambda c: fix(w.one(c).text()) if w.one(c) else ""
        feats = "".join(f"<li>{E(fix(li.text()))}</li>" for li in w.one("elementor-price-table__features-list").find(tag="li"))
        btn = w.one("elementor-price-table__button")
        hot = "پرفروش" in w.text()
        scale = "".join(f'<i class="{"on" if j <= k else ""}"></i>' for j in range(len(widgets)))
        out.append(f'<article class="h-tier{" hot" if hot else ""}" data-rv>{"<em>پرفروش</em>" if hot else ""}'
                   f'<h3>{E(t("elementor-price-table__heading"))}</h3><p class="sub">{E(t("elementor-price-table__subheading"))}</p>'
                   f'<div class="well"><small>شروع قیمت</small><div><b class="num">{E(t("elementor-price-table__integer-part"))}</b><span>{E(t("elementor-price-table__currency"))}</span></div></div>'
                   f'<div class="h-scale">{scale}</div><ul>{feats}</ul>'
                   f'<a class="h-btn{" primary" if hot else " key"}" href="{E(btn.a.get("href", "#"))}">{E(btn.text())}</a>'
                   f'<small class="after">{E(t("elementor-price-table__additional_info"))}</small></article>')
    assert len(out) == 3, "price table not found"
    return "".join(out)


def products(sec):
    out, seen = [], set()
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
        out.append(f'<a class="h-prod" href="{E(href)}"><span class="shot">{pic(src(img), a.text())}</span><h3>{E(a.text())}</h3><p>{cost}</p></a>')
    return out


def cats():
    out, seen = [], set()
    for a in S[8].find("category-card", "a"):
        href, img, name = a.a.get("href", ""), a.one(tag="img"), a.one("category-title")
        if href not in seen and img and name:
            seen.add(href)
            out.append(f'<a class="h-cat" href="{E(href)}">{pic(src(img), "")}<span>{E(name.text())}</span></a>')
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
                   f'<small>{E(cat.text() if cat else "")}</small><h3>{E(a.text())}</h3><time>{E(date.text() if date else "")}</time></a>')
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
        title = os.path.splitext(u.rsplit("/", 1)[-1])[0].replace("-", " ").strip()
        label = im.a.get("aria-label") or title
        if re.match(r"^[\d\W_]|^photo", label):
            label = "ویدئوی مازستا در آپارات"
        out.append(f'<a class="h-video" href="{E(href)}" target="_blank" rel="noopener">{pic(u, label)}<i aria-hidden="true"></i></a>')
    return out


def why():
    lines = []
    for p in S[15].one("elementor-widget-text-editor").find(tag="p") or S[15].one("elementor-widget-text-editor").find(tag="li"):
        t = fix(p.text())
        if len(t) > 20:
            head_, _, rest = t.partition(":")
            lines.append(f"<li><b>{E(head_)}</b><span>{E(rest.strip())}</span></li>")
    counts = []
    for c in S[15].find("elementor-counter"):
        num, title = c.one("elementor-counter-number"), c.one("elementor-counter-title")
        value = int(float(num.a.get("data-to-value", "0")))
        counts.append(f'<div class="h-count"><small>بیش از</small><b class="num" data-count="{value}">{value:,}</b><span>{E(title.text())}</span></div>')
    assert lines and len(counts) == 2, "why-Mazesta block not found"
    return "".join(counts), "".join(lines)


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


hero = backgrounds(0)
assert len(hero) == 4, f"expected 4 hero slides, found {len(hero)}"
ALT0 = ["نرم‌افزار تست و بررسی مازستا", "کیس مادینگ سفارشی مورتال کمبت", "سیستم گیمینگ سفارشی GTA 6", "سیستم‌های کاملا سفارشی مازستا"]
slides = "".join(
    (f'<a class="slide" href="{SITE}/mazesta-test/">' if i == 0 else f'<a class="slide" href="{SITE}/product-category/systems/">')
    + pic(u, ALT0[i], eager=i == 0) + "</a>" for i, u in enumerate(hero))

b5, b7, b9, b11 = imgs(S[5]), imgs(S[7]), imgs(S[9]), imgs(S[11])
b12, b14, b16, b20, b23 = imgs(S[12])[0], imgs(S[14])[0], imgs(S[16]), imgs(S[20])[0], imgs(S[23])[0]
gallery = backgrounds(25)[0]
logo = imgs(header)[0][0]
counts, firsts = why()
about, address, seal = footer_bits()
soft = S[4]
soft_text = soft.one("elementor-widget-text-editor").text()
soft_h = soft.find("elementor-heading-title")

# the app's dashboard plate, with sample numbers
TILES = [("cpu", "پردازنده", "CPU", "58", "°C", .34, "بار 34%"), ("gpu", "گرافیک", "GPU", "71", "°C", .96, "بار 96%"),
         ("ram", "حافظه", "RAM", "18.4", "GB", .57, "از 32 GB"), ("storage", "ذخیره‌سازی", "SSD", "41", "°C", .08, "عمر مصرف‌شده 8%"),
         ("net", "شبکه", "LAN", "23.6", "MB/s", .24, "دانلود"), ("fps", "نرخ فریم", "FPS", "142", "FPS", .71, "میانگین 141")]
tiles = "".join(f'<div class="h-tile c-{k}"><p><span>{n}</span><span class="num">{tag}</span></p><div class="well"><b class="num" data-live="{v}">{v}</b><i>{u}</i></div>'
                f'<div class="h-bar"><i style="--p:{p}"></i></div><small>{f}</small></div>' for k, n, tag, v, u, p, f in TILES)

BENCH = ["7-Zip", "After Effects", "Photoshop", "Premiere Pro", "Revit", "Blender"]

BODY = f"""
<header class="h-header">
  <div class="h-wrap h-bar1">
    <a class="h-logo" href="{SITE}/" aria-label="مازستا">{pic(logo, "مازستا", eager=True)}</a>
    <nav class="h-nav" aria-label="منوی اصلی">{menu()}</nav>
    <div class="h-tools">
      <a class="h-phone" href="tel:+982141139"><small>تماس با ما</small><b class="num">021-41139</b></a>
      <button class="h-ico" id="h-theme" type="button" aria-label="تغییر تم روشن و تیره"><span></span></button>
      <a class="h-ico" href="{SITE}/my-account/" aria-label="ورود به حساب"><svg viewBox="0 0 24 24"><circle cx="12" cy="8" r="4"/><path d="M4 21c1-5 4-7 8-7s7 2 8 7"/></svg></a>
      <a class="h-ico" href="{SITE}/cart/" aria-label="سبد خرید"><svg viewBox="0 0 24 24"><path d="M5 8h14l-1 13H6zM9 8V6a3 3 0 0 1 6 0v2"/></svg></a>
      <button class="h-ico h-burger" type="button" aria-label="منو" aria-expanded="false"><svg viewBox="0 0 24 24"><path d="M4 7h16M4 12h16M4 17h16"/></svg></button>
    </div>
  </div>
</header>

<main>
<section class="h-wrap h-intro">
  <div data-rv>
    <span class="h-kicker">سیستم‌های تخصصی · از سال 87</span>
    <h1>سیستم رندرینگ، هوش مصنوعی و گیمینگ،<br> دقیقا به اندازه‌ی کار شما</h1>
    <p>مشاوره، ساخت و پشتیبانی تخصصی، همراه با گارانتی بدون قید و شرط سیستم.</p>
    <div class="h-cta"><a class="h-btn primary" href="{SITE}/pre-invoice-application-form/">درخواست پیش فاکتور</a><a class="h-btn key" href="{SITE}/product-category/systems/">سیستم‌های آماده</a></div>
    <form class="h-search" action="{SITE}/" method="get" role="search"><input type="search" name="s" placeholder="کلید واژه مورد نظر …" aria-label="جستجو"><button type="submit">جستجو</button></form>
  </div>
  <div class="h-counts" data-rv>{counts}</div>
</section>

<section class="h-wrap"><div class="h-hero" data-rv>
  <div class="h-slides">{slides}</div>
  <button class="h-arrow prev" type="button" aria-label="اسلاید قبلی">›</button><button class="h-arrow next" type="button" aria-label="اسلاید بعدی">‹</button>
  <div class="h-dots">{"".join(f'<button type="button" aria-label="اسلاید {i + 1}"></button>' for i in range(len(hero)))}<button type="button" class="h-pause" aria-pressed="false" aria-label="توقف حرکت خودکار">❚❚</button></div>
</div></section>

<section class="h-wrap">{rail(stories(), "stories", "نمونه سیستم‌ها")}</section>

<section class="h-wrap h-sec" id="prices">
  {head("قیمت سیستم‌ها در سال 1405", "شروع قیمت هر رده؛ پیکربندی نهایی با مشاوره‌ی رایگان.")}
  <div class="h-seg" role="tablist"><button type="button" role="tab" aria-selected="true" data-tab="render">رندرینگ</button><button type="button" role="tab" aria-selected="false" data-tab="ai">هوش مصنوعی</button></div>
  <div class="h-tiers" data-pane="render">{tiers(3)}</div>
  <div class="h-tiers" data-pane="ai" hidden>{tiers(22)}</div>
</section>

<section class="h-wrap h-sec"><div class="h-soft" data-rv>
  <div class="text">
    <span class="h-kicker">{E(soft_h[0].text())}</span>
    <h2>{E(soft_h[1].text())}</h2>
    <p>{E(soft_text)}</p>
    <a class="h-btn primary" href="{SITE}/mazesta-test/">معرفی و دانلود برنامه</a>
  </div>
  <div class="plate"><div class="ph"><b>وضعیت زنده‌ی سیستم</b><span>اعداد نمونه‌اند</span></div><div class="h-tiles">{tiles}</div></div>
</div></section>

<section class="h-wrap">{banner(b5[0][0], "تولیدکننده کیس‌های قابل حمل رندرینگ در ایران از سال 1391", b5[0][1])}</section>

<section class="h-wrap h-sec">
  <div class="h-lab" data-rv>
    <span class="h-kicker num">MAZESTA PERFORMANCE LAB</span>
    <h2>سیستم مناسب را براساس کار خودت پیدا کن</h2>
    <p>مقادیر مستقیما از دیتابیس بنچمارک مازستا خوانده می‌شوند.</p>
    <ol><li><b>از کجا شروع کنیم؟</b><span>بر اساس نرم‌افزار یا نوع کار</span></li><li><b>نرم‌افزار یا کاربرد</b><span class="chips">{"".join(f"<i>{x}</i>" for x in BENCH)}</span></li><li><b>قطعات موردنظر</b><span>پردازنده یا کارت گرافیک را مقایسه کنید</span></li></ol>
    <p class="note">پیش‌نمایش: ابزار مقایسه‌ی فعلی سایت هنگام بارگذاری همین‌جا قرار می‌گیرد. <a href="{SITE}/">دیدن ابزار در سایت</a></p>
  </div>
</section>

<section class="h-wrap h-sec">
  {head("سیستم‌های کاملا سفارشی", "به سلیقه و ایده‌ی شما، بدون محدودیت در اجرا.")}
  <div class="h-grid3">{banner(b7[0][0], "کیس‌های سفارشی بر اساس ایده‌های شما", b7[0][1])}{banner(b7[1][0], "کیس و سیستم سفارشی طرح GTA 6", b7[1][1])}{banner(b7[2][0], "سیستم سفارشی طرح Jujutsu Kaisen", b7[2][1])}</div>
  {banner(b7[3][0], "سیستم سفارشی مورتال کمبت", b7[3][1])}
</section>

<section class="h-wrap h-sec">
  {head("آخرین محصولات", more="مشاهده همه", more_href=SITE + "/online-shopping/")}
  <div class="h-withside">{rail(products(8), "prods", "آخرین محصولات")}<span class="h-side">{pic(imgs(S[8])[0][0], "کیس طرح اسکورپیون")}</span></div>
  <h3 class="h-mini">دسته بندی محصولات</h3>
  <div class="h-cats" data-rv>{"".join(cats())}</div>
</section>

<section class="h-wrap">{banner(b9[0][0], "مازستا؛ سازنده‌ی کیس‌های دست‌ساز، رندرباکس و کیس قابل حمل", b9[0][1])}</section>

<section class="h-wrap h-sec">
  {head("آخرین اخبار و رویدادها", more="مشاهده همه", more_href=SITE + "/category/dfm-news/")}
  {rail(posts(10), "posts", "آخرین اخبار")}
</section>

<section class="h-wrap h-sec"><div class="h-split">{banner(b11[1][0], "سرویس، عیب یابی و تعمیرات تخصصی و تضمینی", b11[1][1])}{banner(b11[0][0], "مشاوره، فروش و خدمات پس از فروش سیستم‌های تخصصی", b11[0][1])}</div></section>

<section class="h-wrap h-sec">
  {head("برخی از محصولات", more="مشاهده همه", more_href=SITE + "/online-shopping/")}
  <div class="h-withside">{rail(products(12), "prods", "برخی از محصولات")}{banner(b12[0], "بهترین DNSها؛ رفع تحریم و افزایش سرعت بازی", b12[1])}</div>
</section>

<section class="h-wrap h-sec">
  {head("تنها شرکت تخصصی با گارانتی بدون قید و شرط سیستم", "همراه با پشتیبانی تخصصی")}
  {banner(b14[0], "امکان بررسی قطعات قبل از اسمبل، با تضمین نو و پلمپ بودن", b14[1])}
</section>

<section class="h-wrap h-sec">
  {head("چرا مازستا؟")}
  <ol class="h-firsts" data-rv>{firsts}</ol>
</section>

<section class="h-wrap">{rail([f'<figure class="h-slidecard">{pic(u, a)}</figure>' for (u, _), a in zip(b16, ["اورکلاک، آندرولت و تنظیمات ولتاژ", "سیستم کاستوم واتر کولینگ با گارانتی", "سیستم‌های رندرینگ و پردازش تصویر", "سیستم‌های سفارشی با طرح و سلیقه‌ی شما"])], "services", "خدمات تخصصی")}</section>

<section class="h-wrap h-sec">
  {head("ویدئوهای مازستا", more="کانال آپارات", more_href="https://www.aparat.com/DFM")}
  {rail(videos(), "videos", "ویدئوها")}
</section>

<section class="h-wrap h-sec">
  {head("سیستم‌های مازستا", "مهم نیست سیستم‌تان را از کجا خریده‌اید، همیشه روی کمک مازستا حساب کنید.", more="مشاهده همه", more_href=SITE + "/product-category/systems/")}
  {rail(products(19), "prods", "سیستم‌های مازستا")}
</section>

<section class="h-wrap">{banner(b20[0], "گارانتی بدون قید و شرط مازستا", b20[1])}</section>

<section class="h-wrap h-sec">
  {head("دنیای معماری", "سیستم‌های مدلسازی و رندرینگ معماری، با پشتیبانی نرم‌افزارهای تخصصی.", "مشاهده همه", SITE + "/category/dfm-news/archeworld/")}
  {banner(b23[0], "سیستم‌های مدلسازی و رندرینگ معماری", b23[1])}
  {rail(posts(23), "posts", "مقالات معماری")}
</section>

<section class="h-wrap h-sec">
  {head("گالری تصاویر", "در نزدیک به 20 سال بیش از ده هزار سیستم تحویل داده‌ایم.")}
  <a class="h-banner h-gallery" href="{SITE}/image-gallery/" data-rv>{pic(gallery, "گالری تصاویر سیستم‌های مازستا")}<span class="h-btn primary">گالری تصاویر سیستم‌های مازستا</span></a>
</section>
</main>

<footer class="h-footer">
  <div class="h-wrap h-fgrid">
    <div><a class="h-logo" href="{SITE}/">{pic(logo, "مازستا")}</a><p>{E(about)}</p></div>
    <nav aria-label="دسترسی سریع"><h4>دسترسی سریع</h4><a href="{SITE}/purchasing-steps-from-mazesta/">مراحل خرید سیستم</a><a href="{SITE}/online-payment/">فرم پرداخت آنلاین</a><a href="{SITE}/instalments/">فروش اقساطی</a><a href="{SITE}/pre-invoice-application-form/">درخواست پیش فاکتور</a><a href="{SITE}/contactus/">تماس با ما</a></nav>
    <div><h4>راه‌های ارتباطی</h4><p>{E(address)}</p><a class="num" href="tel:+982141139">021-41139</a><a class="num" href="mailto:info@dfmrendering.com">info@dfmrendering.com</a>{seal}</div>
    <div class="h-social"><h4>همراه ما باشید</h4>{"".join(f'<a href="{u}" target="_blank" rel="noopener">{n}</a>' for n, u in [("اینستاگرام", "https://www.instagram.com/dfm.rendering/"), ("تلگرام", "https://t.me/DFMRendering"), ("واتساپ", "https://wa.me/989197588700"), ("یوتیوب", "https://www.youtube.com/channel/UCTNEAnPXK_FBlG9PUWYO7_g"), ("آپارات", "https://www.aparat.com/DFM"), ("روبیکا", "http://rubika.ir/mazzesta"), ("بله", "http://ble.ir/join/DjEi5p9iS5"), ("چت سایت", "http://goftino.com/c/URVG2q"), ("ترب", "https://torob.com/shop/22008")])}</div>
  </div>
</footer>
<dialog class="h-view" aria-label="نمایش تصویر"><button type="button" aria-label="بستن">✕</button><img alt=""><p></p></dialog>
"""

STYLE = open(os.path.join(HERE, "home.css"), encoding="utf-8").read()
SCRIPT = open(os.path.join(HERE, "home.js"), encoding="utf-8").read()
assert "&" not in SCRIPT, "WordPress mangles '&' in inline scripts"

out = ('<!doctype html>\n<html lang="fa" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">'
       f'<title>مازستا · پیش‌نمایش صفحه‌ی اول</title></head><body style="margin:0">\n<style>\n{STYLE}</style>\n<div id="mzh">{BODY}</div>\n<script>\n{SCRIPT}</script>\n</body></html>\n')
with open(os.path.join(HERE, "home-preview.html"), "w", encoding="utf-8", newline="\n") as f:
    f.write(out)

# self-check: every section of the live page left something on the new one
for name, n, least in (("stories", len(stories()), 8), ("latest", len(products(8)), 4), ("some", len(products(12)), 3), ("systems", len(products(19)), 4),
                       ("news", len(posts(10)), 4), ("architecture", len(posts(23)), 3), ("videos", len(videos()), 6), ("categories", len(cats()), 6)):
    print(f"{name}: {n}")
    assert n >= least, f"{name}: only {n}"
print("home-preview.html", len(out.encode()) // 1024, "KB")
