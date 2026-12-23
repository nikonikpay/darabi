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

# 3D pictures for storage (M.2, hard disk or SATA SSD, by the drive's own name) and the network card.
modules["js/model3d.js"] = patch(modules["js/model3d.js"], " }else{\n box(0,0,0,2.7,3.26,.1,0x18272b)", r""" }else if(kind==='drive'){
 if(/nvme|9[6-9]0 (pro|evo)|990|m\.2|sn[0-9]{3}/i.test(partName)){
 box(0,0,0,3.7,1.15,.08,0x14503a)
 for(let i=0;i<14;i++)if(i!==3)box(-1.93,-.46+i*.07,0,.2,.045,.07,gold)
 box(-1.2,0,.12,.62,.72,.14,black);box(-1.2,0,.2,.4,.45,.02,metal)
 for(let x of [-.2,.85]){box(x,0,.11,.9,.86,.12,black);box(x,0,.18,.7,.6,.01,0x303743)}
 for(let i=0;i<12;i++){light(i,12,-1.3+i*.24,-.6,.06,.22,.035,.05);box(-1.55+i*.26,.49,.07,.09,.05,.04,metal)}
 disc(1.7,0,.05,.14,edge,.06)
 }else if(/wd[0-9]{2}|wdc|^st[0-9]|toshiba|barracuda|hdd|ironwolf/i.test(partName)){
 box(0,0,0,2.4,3.4,.42,metal);box(0,0,.22,2.24,3.24,.02,0x2f3a45)
 disc(0,.45,.25,1.04,edge,0,64);disc(0,.45,.256,.98,0xc0c7ca,.3,64);disc(0,.45,.262,.3,metal,0,32);disc(0,.45,.268,.11,black)
 meta=[0,.45,1];for(let k of [-1,1]){box(k*.62,.45,.27,.34,.016,.002,0xffffff);box(0,.45+k*.62,.27,.016,.34,.002,0xffffff)}meta=[0,0,0]
 quad([.78,-1.2,.34],[.56,-1.34,.34],[.06,-.28,.34],[.18,-.22,.34],0x10161d);disc(.67,-1.27,.35,.26,black);disc(.67,-1.27,.36,.08,edge)
 for(let x of [-1.03,1.03])for(let y of [-1.52,1.52])bolt(x,y,.24)
 }else{
 box(0,0,0,2.5,3.3,.26,0x2a313c);box(0,.2,.14,2.2,2.5,.01,0x3a4452);box(0,.2,.155,1.4,.2,.01,edge)
 for(let i=0;i<22;i++)box(-.8+i*.07,-1.72,0,.045,.16,.07,gold)
 for(let x of [-1.08,1.08])for(let y of [-1.45,1.48])bolt(x,y,.14)
 }
 }else if(kind==='nic'){
 box(0,0,0,3.4,1.9,.08,0x14503a);box(-1.78,.05,.16,.08,2.35,.75,0xb5c3cc)
 box(-1.48,.3,.34,.55,.72,.55,metal);box(-1.78,.3,.34,.05,.46,.36,black);for(let j=0;j<8;j++)box(-1.81,.14+j*.046,.22,.02,.02,.1,gold)
 light(0,2,-1.83,.78,.34,.04,.1,.12);light(1,2,-1.83,-.2,.34,.04,.1,.12)
 for(let j=0;j<26;j++)box(-.75+j*.072,-1.04,0,.05,.2,.06,gold)
 box(.35,.12,.14,.95,.95,.18,dark);for(let j=0;j<9;j++)box(-.07+j*.105,.12,.34,.05,.95,.22,metal)
 for(let j=0;j<5;j++){box(1.25,-.55+j*.27,.1,.22,.14,.12,black);disc(-.7,-.55+j*.24,.1,.075,edge)}
 if(/wi-?fi|wireless|802\.11/i.test(partName))for(let y of [-.55,.85]){box(-2.05,y,.3,.5,.16,.16,black);box(-2.32,y+.42,.3,.11,.95,.11,black)}
 for(let x of [-1.5,1.55])for(let y of [-.75,.75])bolt(x,y,.09)
 }else{
 box(0,0,0,2.7,3.26,.1,0x18272b)""")
modules["js/ribbon.js"] = patch(patch(modules["js/ribbon.js"], 'network: [null, null, "net"], storage: [null, null, "drive"]', 'network: ["nic", "Network", "net"], storage: ["drive", "Storage", "drive"]'), 'model3d(orbit, k[0], {', 'model3d(orbit, k[0], {')
modules["js/hybrid.js"] = patch(modules["js/hybrid.js"], 'Memory: "ram" };', 'Memory: "ram", Storage: "drive", Network: "nic" };')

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
