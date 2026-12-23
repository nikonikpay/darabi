"""Builds redesign.html (one file, opens by double click) from redesign.src.html and the app's own fonts, logo and Persian strings."""
import base64, json, pathlib, re, xml.etree.ElementTree as ET

here = pathlib.Path(__file__).parent
root = here.parents[2]
www = root / "src/Mazesta.App/wwwroot"
src = (here / "redesign.src.html").read_text(encoding="utf-8")

fa = {d.get("name"): d.findtext("value") for d in ET.parse(root / "src/Mazesta.Desktop/Localization/Strings.fa.resx").getroot().iter("data")}

# The lists the app itself uses for its help and side search: the mockup must show every one of them.
def rows(path, start):
    text = (www / path).read_text(encoding="utf-8")
    block = text[text.index(start):]
    block = block[:block.index("\n];")]
    return [[None if a == "null" else a.strip('"'), None if b == "null" else b.strip('"'), c]
            for a, b, c in re.findall(r'\[(null|"[\w.]+"), (null|"[\w.]+"), "(\w+)"\]', block)]

topics = rows("js/pages/help.js", "const TOPICS = [")
boxes = rows("js/search.js", "const BOXES = [")
keys = {k for _, _, k in topics + boxes}
keys |= {f"Help_{k}" for k in keys}

b64 = lambda p: base64.b64encode((www / p).read_bytes()).decode()
data = {"s": {k: fa[k] for k in keys if k in fa}, "topics": topics, "boxes": boxes}
out = (src.replace("__VAZIR__", b64("fonts/Vazirmatn-Variable.woff2"))
          .replace("__ARCHIVO__", b64("fonts/Archivo-Variable.ttf"))
          .replace("__LOGO__", b64("img/logo.png"))
          .replace("__DATA__", json.dumps(data, ensure_ascii=False).replace("</", "<\\/")))
(here / "redesign.html").write_text(out, encoding="utf-8", newline="\n")
print(len(out) // 1024, "KB;", len(topics), "help topics,", len(boxes), "boxes; strings missing:", sorted(k for _, _, k in topics + boxes if k not in fa))
