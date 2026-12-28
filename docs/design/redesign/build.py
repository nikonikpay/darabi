"""Builds redesign.html: the WHOLE real app (every page and control, on the demo host) in one file that opens by double click,
with the proposed design (skin.css + skin.js) on top. Nothing in src/ is touched."""
import base64, json, pathlib, re, xml.etree.ElementTree as ET

here = pathlib.Path(__file__).parent
root = here.parents[2]
www = root / "src/Mazesta.App/wwwroot"
read = lambda p: p.read_text(encoding="utf-8-sig")
b64 = lambda b: base64.b64encode(b).decode()
data_url = lambda p, mime: f"data:{mime};base64,{b64(p.read_bytes())}"
MIME = {".png": "image/png", ".jpg": "image/jpeg", ".svg": "image/svg+xml", ".woff2": "font/woff2", ".ttf": "font/ttf"}

def patch(text, old, new):
    assert old in text, f"the app changed, patch no longer fits: {old[:70]}"
    return text.replace(old, new, 1)

# Strings: the app's own Persian table (the demo file lags behind it), plus the names of the new menu groups.
resx = ET.parse(root / "src/Mazesta.Desktop/Localization/Strings.fa.resx").getroot()
strings = json.loads(read(www / "js/demo-strings.json"))
strings.update({d.get("name"): d.findtext("value") or "" for d in resx.iter("data")})
GROUPS = {  # key: (name, what the help page says about the group)
    "R_Home": ("خانه", "وضعیت سیستم در یک نگاه و راه‌های سریع."),
    "R_Machine": ("سیستم من", "سنسورها، مشخصات و هر قطعه جداگانه."),
    "R_Test": ("تست و عیب‌یابی", "عیب‌یابی هوشمند، تست، بنچمارک و بررسی دستی."),
    "R_Perf": ("بازی و کارایی", "حالت بازی، نمایش روی صفحه و اورکلاک."),
    "R_Cool": ("فن و نور", "کنترل فن‌ها و نور RGB."),
    "R_Win": ("ویندوز", "ابزارها، ترفندها، درایورها و امنیت ویندوز."),
}
for k, (name, about) in GROUPS.items():
    strings[k] = name
    strings[f"HelpFam_{k}"] = about

FAMILIES = '''export const FAMILIES = [
  { key: "R_Home", icon: "home", pages: ["dashboard"] },
  { key: "R_Machine", icon: "cpu", pages: ["monitoring", "system", "cpu", "gpu", "ram", "storage", "network"] },
  { key: "R_Test", icon: "flask", pages: ["checkup", "tests", "benchmarks", "checks"] },
  { key: "R_Perf", icon: "gamepad", pages: ["play", "games", "overlay", "tuning"] },
  { key: "R_Cool", icon: "fan", pages: ["fans", "lights"] },
  { key: "R_Win", icon: "win", pages: ["tools", "tweaks", "updates", "drivers", "autorun", "wake", "shield", "wallpaper"] },
  { key: "Nav_Group_Apps", icon: "apps", pages: ["apps", "ai"] },
  { key: "Nav_Reports", icon: "doc", pages: ["reports"] },
  { key: "Nav_Messages", icon: "mail", pages: ["messages"], badge: "messages" },
  { key: "Nav_Settings", icon: "gear", pages: ["settings", "appupdate"] },
  { key: "Nav_Help", icon: "bulb", pages: ["help"] },
];
'''

def app_js(s):
    a, b = s.index("export const FAMILIES = ["), s.index("// each tab in a colour of its own")
    s = s[:a] + FAMILIES + s[b:]
    # The pages of a group move from a tab strip over the page into the side bar, under their group: no strip that overflows.
    s = patch(s, 'if (family.pages.length > 1) stage.append(h("nav"', 'document.querySelector(".index .tabs")?.remove();\n    if (family.pages.length > 1) index.querySelector(`a[data-family="${FAMILIES.indexOf(family)}"]`).parentElement.append(h("nav"')
    s = patch(s, '`${stage.querySelector(".tabs")?.offsetHeight || 0}px`', '"0px"')
    s = patch(s, "i === 2 || i === 6 ?", 'f.key === "Nav_Messages" ?')
    s = patch(s, 'data-family="${FAMILIES.length - 1}"', 'data-family="${FAMILIES.findIndex((f) => f.pages.includes("appupdate"))}"')
    s = patch(s, "const TAB_HUE", "export const TAB_HUE")
    return s

# The app's own pictures, inlined wherever a page names them.
images = {f"img/{p.relative_to(www / 'img').as_posix()}": data_url(p, MIME[p.suffix]) for p in (www / "img").rglob("*") if p.suffix in MIME}

modules = {p.relative_to(www).as_posix(): read(p) for p in sorted((www / "js").rglob("*.js")) if p.name != "theme-boot.js"}
modules["js/skin.js"] = read(here / "skin.js")
modules["js/app.js"] = app_js(modules["js/app.js"])
# a fresh key: the assistant starts closed even where the app's own preview left it open
# ...nor any game: sample games with the app's own covers, so the games page shows its cards.
modules["js/demo.js"] = patch(modules["js/demo.js"], 'case "apps.state": return demoApps();', """case "apps.state": { const d = demoApps();
      const tier = (kind, ram, vram, gpu, met) => ({ kind, name: strings[`Soft_Level_${kind}`], ram, vram, cores: null, rt: false, gpu, cpu: null, met, target: null });
      d.categories.push({ id: "Game", name: strings.Nav_Games });
      for (const [id, name, vendor, level] of [["cs2", "Counter-Strike 2", "Valve", "HighEnd"], ["cyberpunk", "Cyberpunk 2077", "CD PROJEKT RED", "HighEnd"], ["eldenring", "Elden Ring", "FromSoftware", "Recommended"], ["bg3", "Baldur's Gate 3", "Larian", "Recommended"], ["bf6", "Battlefield 6", "EA", "Minimum"], ["apex", "Apex Legends", "Respawn", "HighEnd"], ["dota2", "Dota 2", "Valve", "HighEnd"]])
        d.apps.push({ id, name, vendor, category: "Game", icon: `${id}.jpg`, mono: name[0], color: "#333", level, label: level, next: null, missing: [], note: null, source: "sample", purpose: "", suits: null,
          tiers: [tier("Minimum", 8, 4, "GTX 1060", true), tier("Recommended", 16, 8, "RTX 3060", level !== "Minimum")] });
      return d; }""")
modules["js/assistant.js"] = modules["js/assistant.js"].replace('"mazesta.asst"', '"mazesta.r2.asst"')
modules["js/search.js"] = patch(modules["js/search.js"], "const BOXES = [", "export const BOXES = [")
modules["js/demo.js"] = patch(modules["js/demo.js"], 'await (await fetch("js/demo-strings.json")).json()', "window.MZ_STRINGS")
modules["js/pages/apps.js"] = modules["js/pages/apps.js"].replace("`img/apps/${a.icon}`, document.baseURI", "window.MZ_IMG[`img/apps/${a.icon}`]").replace("src: `img/apps/${a.icon}`", "src: window.MZ_IMG[`img/apps/${a.icon}`]")

# The app's own demo host has no answer for these, so their boxes stayed empty. Sample values, mockup only (the band says demo data).
DEMO = """case "wake.state": return { readError: null, errors: [], devices: [{ name: "HID Keyboard Device", kind: "input", armed: true }, { name: "HID-compliant mouse", kind: "input", armed: true }, { name: "Intel Ethernet I211", kind: "network", armed: false }],
      timers: { ac: 1, dc: 1 }, tasks: [{ name: "Reboot", path: "\\\\Microsoft\\\\Windows\\\\UpdateOrchestrator\\\\" }], maintenance: 1, active: [], nics: [{ name: "Ethernet", description: "Intel I211 Gigabit", magic: true, pattern: false }], last: [], canUndo: false };
    case "lan.state": return { listening: false, port: 5201, sessions: 0, addresses: ["192.168.1.20"], error: null };
    case "rename.last": return { count: 0 };
    case "search.state": return { key: "Ctrl+Alt+Shift+F", quick: "Ctrl+Alt+F", on: true, tray: true };
    case "drivers.state": return { checking: false, checkedAt: "1405/10/02 11:20", busy: null, job: { state: "idle" },
      gpus: [{ name: "NVIDIA GeForce RTX 3090", vendor: "nvidia", version: "580.88", date: "1405/05/09", ageDays: 146 }],
      nvidia: { geforce: true, installedLine: "GameReady", newerGameReady: true, newerStudio: true, gameReady: { version: "591.44", date: "1405/09/12", size: "820 MB" }, studio: { version: "591.10", date: "1405/08/28", size: "815 MB" } },
      advice: { suggested: "Studio", creative: ["Blender", "Lumion"], games: ["Cyberpunk 2077"] },
      board: { maker: "ASUS", model: "ROG STRIX X570-E GAMING", bios: "5021", errors: [], support: true, cpu: "amd", amdDesktop: true, asus: true, job: { state: "idle" },
        items: [{ id: "1", part: "Chipset", source: "Asus", title: "AMD Chipset Driver", version: "7.11.0", date: "1405/07/01", size: "65 MB", newer: true, installed: "6.10.0" }] },
      wu: { state: "idle", updates: [{ id: "a", title: "Intel - net - 14.1.1.3", cls: "Net", date: "1405/06/01", mb: 4 }], searchedAt: "1405/10/02" }, problems: [] };
    default: return null;"""
modules["js/demo.js"] = patch(modules["js/demo.js"], "default: return null;", DEMO)
modules["js/assistant.js"] = modules["js/assistant.js"].replace("setOpen(true);", "/* mockup: the demo's waiting question does not open it */", 1)

# The demo's tests start idle (the list shown); start and cancel switch between the list and the running sample.
demo = modules["js/demo.js"]
demo = patch(demo, "const tests = () => ({", """let tsRun = false; const tsPick = new Map();
const tests = () => { const s = runningTests(); for (const r of s.rows) { if (tsPick.has(r.id)) r.selected = tsPick.get(r.id); if (!tsRun) Object.assign(r, { outcome: "NotRun", outcomeText: strings.Test_Outcome_NotRun, percent: 0, status: "", detail: null }); }
  if (!tsRun) Object.assign(s, { running: false, canStart: s.rows.some((r) => r.selected), current: null }); return s; };
const runningTests = () => ({""")
demo = patch(demo, 'case "tests.state": return tests();', """case "tests.state": return tests();
    case "tests.set": if (p.field === "selected") tsPick.set(p.id, !!p.value); setTimeout(() => emit("tests", tests()), 0); return null;
    case "tests.exec": if (p.cmd === "start") tsRun = true; else if (p.cmd === "cancel") tsRun = false; else if (p.cmd === "clear" || p.cmd === "selectAll") for (const r of runningTests().rows) tsPick.set(r.id, p.cmd === "selectAll"); setTimeout(() => emit("tests", tests()), 0); return null;""")
# The whole-machine specification list (the system page) with the board in it: the demo only had the processor there.
demo = patch(demo, 'DEMO_SPECS[p.kind || "Cpu"] || DEMO_SPECS.Cpu', """(p.kind ? DEMO_SPECS[p.kind] || DEMO_SPECS.Cpu : [{ title: strings.Web_Kind_Motherboard, rows: [R("سازنده", "ASUSTeK COMPUTER INC."), R("مدل", "ROG STRIX X570-E GAMING"), R("چیپست", "AMD X570"), R("نسخهٔ BIOS", "4602")] }, ...Object.values(DEMO_SPECS).flat(), ...demoDrives()])""")
modules["js/demo.js"] = demo
# The overlay page hides its settings while the overlay is off; the mockup opens with it on so they can be seen.
# Same for lights: the mockup opens with them started, so the parts and effects are there.
modules["js/demo.js"] = patch(modules["js/demo.js"], "let rgbOn = false", "let rgbOn = true")
modules["js/demo-overlay.js"] = patch(modules["js/demo-overlay.js"], "visible = false", "visible = true")

# The new 3D engine: better models, and one of its own for storage (hard disk beside an M.2), the network (a router) and the whole tower.
modules["js/model3d.js"] = read(here / "model3d.js")
modules["js/pages/benchmarks.js"] = patch(modules["js/pages/benchmarks.js"], 'into.replaceChildren(sub ? h("p", { class: "caption" }, sub) : null, ...[].concat(body).filter(Boolean))', 'into.replaceChildren(...[sub ? h("p", { class: "caption" }, sub) : null, ...[].concat(body)].filter(Boolean))')
# replaceChildren writes a missing piece as the word "null": the app's own slip, to be fixed there too
modules["js/pages/benchmarks.js"] = patch(modules["js/pages/benchmarks.js"], 'r.best ? h("div", { class: "spread" }, h("span", {}, t("Hy_Record"))', '...[r.best ? h("div", { class: "spread" }, h("span", {}, t("Hy_Record"))')
modules["js/pages/benchmarks.js"] = patch(modules["js/pages/benchmarks.js"], 'icon("chart"), t("Hy_Details")), stand);', 'icon("chart"), t("Hy_Details")), stand].filter(Boolean));')
modules["js/ribbon.js"] = patch(modules["js/ribbon.js"], 'network: [null, null, "net"], storage: [null, null, "drive"]', 'network: ["modem", "Network", "net"], storage: ["drive", "Storage", "drive"]')
modules["js/hybrid.js"] = patch(modules["js/hybrid.js"], 'Memory: "ram" };', 'Memory: "ram", Storage: "drive", Network: "modem" };')

# The browser's own yes/no box cannot be styled: the app's questions wait for the design's dialog instead (mzAsk in skin.js).
for name, code in modules.items():
    if name.startswith("js/pages/") or name == "js/assistant.js":
        lines = code.split("\n")
        for i, l in enumerate(lines):
            if re.search(r"(?<![.\w])confirm\(", l):
                head, tail = re.split(r"(?<![.\w])confirm\(", l, maxsplit=1)
                lines[i] = f"{head}await window.mzAsk({tail}"
                for k in range(i, max(-1, i - 4), -1):   # the function around it must be able to wait
                    x = head if k == i else lines[k]
                    m = list(re.finditer(r"(async )?(\(\) => \{|function \w+\()", x))
                    if m:
                        if not m[-1][1]: lines[k] = lines[k][:m[-1].start()] + "async " + lines[k][m[-1].start():]
                        break
        modules[name] = "\n".join(lines)

def spec(frm, rel):
    parts = frm.split("/")[:-1]
    for seg in rel.split("/"):
        if seg == "..": parts.pop()
        elif seg != ".": parts.append(seg)
    return "mz/" + "/".join(parts)

imports = {}
for name, code in modules.items():
    code = re.sub(r'(\bfrom\s+|\bimport\s*\(\s*|^\s*import\s+)"(\.{1,2}/[^"]+)"', lambda m: f'{m[1]}"{spec(name, m[2])}"', code, flags=re.M)
    code = code.replace('"img/logo.png"', "window.MZ_IMG['img/logo.png']")
    imports["mz/" + name] = "data:text/javascript;charset=utf-8;base64," + b64(code.encode())
missing = sorted({s for u in imports.values() for s in re.findall(r'(?:from |import\()"(mz/[^"]+)"', base64.b64decode(u.split(",")[1]).decode()) if s not in imports})
assert not missing, missing

css = "\n".join(read(www / "css" / f) for f in ("app.css", "hybrid.css")) + "\n" + read(here / "skin.css")
for font in ("Vazirmatn-Variable.woff2", "Archivo-Variable.ttf"):
    css = css.replace(f"../fonts/{font}", data_url(www / "fonts" / font, MIME[pathlib.Path(font).suffix]))

safe = lambda o: json.dumps(o, ensure_ascii=False).replace("</", "<\\/")
page = read(www / "index.html")
body = page[page.index("<body>") + 6:page.index("</body>")]
html = f'''<!DOCTYPE html>
<html lang="fa" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Mazesta — طرح تازه</title>
<style>{css}</style>
<script>{read(www / "js/theme-boot.js")}
window.MZ_STRINGS={safe(strings)};window.MZ_IMG={safe(images)};</script>
<script type="importmap">{safe({"imports": imports})}</script>
<script type="module">import "mz/js/app.js"; import "mz/js/skin.js";</script>
</head><body>{body}</body></html>
'''
(here / "redesign.html").write_text(html, encoding="utf-8", newline="\n")
print(len(html.encode()) // 1024, "KB,", len(modules), "modules,", len(images), "images")
