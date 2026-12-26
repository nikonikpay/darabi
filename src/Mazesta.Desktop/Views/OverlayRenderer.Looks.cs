using System.Drawing; using Mazesta.Core.Overlay; using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>"Cards", "Column" and "Heat table": three looks of the owner's pages. Like the other fixed looks each has its own places and draws only the readings the user kept (a missing one is left out).</summary>
public static partial class OverlayRenderer
{
    private sealed partial class Sheet
    {
        private static readonly Color Violet = Hex("#B7A3FF"), Sky = Hex("#7FBFFF"), Aqua = Hex("#5EDCC8"), Rose = Hex("#FF9DBB"), Amber2 = Hex("#FF9A4D");

        /// <summary>The rate with its trace, then the two lows, then the frame-generation line: the head of Cards and Column.</summary>
        private float FrameHead(float x, float y, float w, Color rule, float big)
        {
            Rule(x, y, x + w, y, rule); y += 8;
            if (Has("fps")) { FrameRow(x, y, w, Color.White, Yellow, big); y += big + 10; }
            if (Has("low1") || Has("low01"))
            {
                if (Has("low1")) { float a = T("1% LOW", 10.5f, Soft, x, y + 10); T(N("low1"), 16, Color.White, x + a + 10, y + 10, num: true); }
                if (Has("low01")) { T("0.1% LOW", 10.5f, Soft, x + w / 2, y + 10); T(N("low01"), 16, Color.White, x + w, y + 10, 1, num: true); }
                y += 26;
            }
            if (FgLine() is var fg && fg.Length > 0) { T(fg, 10.5f, Yellow, x, y + 8); y += 18; }
            return y;
        }

        // ——— Cards: the rate, the two lows, then graphics card and processor as two cards of their figures, the memory and the link as two tiles ———
        private SizeF Cards()
        {
            const float Wd = 430, x = 14, w = Wd - 28, gap = 10;
            Card(Hex("#161B22"), 14);
            float y = Header(x, 12, w, Color.White, Say("Performance"), Soft) + 9;
            y = FrameHead(x, y, w, Hex("#333A45"), 50) + 6;
            var devices = new[] { (OverlayPart.Gpu, "gpu", "GPU", Violet), (OverlayPart.Cpu, "cpu", "CPU", Sky) }.Where(d => Section(d.Item1) is not null).ToList();
            (string Key, string Label)[] keys = [("load", Say("LoadLabel")), ("temp", Say("Temp")), ("clock", Say("Clock")), ("power", Say("Power")), ("voltage", Say("Voltage"))];
            // The processor's clock is a row for each clock it has (P-cores, E-cores, effective), under the reading's own name.
            List<(string Id, string Label)> Figures(string p) => [.. keys.SelectMany(k => p == "cpu" && k.Key == "clock" ? OverlayCatalog.CpuClocks.Select(id => (id, R(id)?.Label ?? "")) : [($"{p}.{k.Key}", k.Label)]).Where(f => Has(f.Item1))];
            if (devices.Count > 0)
            {
                float cw = devices.Count == 1 ? w : (w - gap) / 2, h = 36 + devices.Max(d => Figures(d.Item2).Count) * 23 + 10;
                for (int i = 0; i < devices.Count; i++)
                {
                    var (part, p, tag, hue) = devices[i]; float cx = x + i * (cw + gap);
                    Box(new RectangleF(cx, y, cw, h), Hex("#1F252D"), 10); Box(new RectangleF(cx + 10, y + 11, 3, 16), hue, 1);
                    float a = T(tag, 14, hue, cx + 19, y + 19); T(Name(part), 10.5f, Soft, cx + cw - 10, y + 19, 1, false, max: cw - a - 40);
                    float ry = y + 36;
                    foreach (var (id, label) in Figures(p)) { float vw = T(V(id), 14, Color.White, cx + cw - 12, ry + 10, 1, num: true); T(label, 12, Soft, cx + 12, ry + 10, bold: false, max: cw - vw - 30); ry += 23; }
                }
                y += h + gap;
            }
            var tiles = new List<(string Tag, Color Hue, string Main, string Sub)>();
            if (Has("ram.used")) tiles.Add(("RAM", Aqua, V("ram.used"), vm.RamTotalText is { } total ? Say("Of") + " " + total : Has("ram.load") ? V("ram.load") : ""));
            if (Has("net.ping")) tiles.Add((Say("Net"), Rose, V("net.ping"), Has("net.loss") ? V("net.loss") + " " + Say("PacketLoss") : Has("net.down") ? $"↓ {V("net.down")}  ↑ {V("net.up")}" : ""));
            if (tiles.Count > 0)
            {
                float tw = tiles.Count == 1 ? w : (w - gap) / 2;
                for (int i = 0; i < tiles.Count; i++)
                {
                    var t = tiles[i]; float cx = x + i * (tw + gap);
                    Box(new RectangleF(cx, y, tw, 62), Hex("#1F252D"), 10); Box(new RectangleF(cx + 10, y + 11, 3, 16), t.Hue, 1);
                    T(t.Tag, 14, t.Hue, cx + 19, y + 19); T(t.Main, 21, Color.White, cx + tw - 12, y + 19, 1, num: true); if (t.Sub.Length > 0) T(t.Sub, 11, Soft, cx + tw - 12, y + 45, 1, false);
                }
                y += 62 + gap;
            }
            return new SizeF(Wd, y + 4);
        }

        // ——— Column: the rate, the two lows, each device's figures big over their names, the memories as bars, the link ———
        private SizeF Column()
        {
            const float Wd = 340, x = 16, w = Wd - 32;
            Color rule = Hex("#333A45"), track = Hex("#343A44");
            Card(Hex("#161B22"), 14);
            float y = Header(x, 12, w, Color.White, Say("Performance"), Soft) + 9;
            y = FrameHead(x, y, w, rule, 46) + 4;
            (string Key, string Label)[] keys = [("load", Say("LoadLabel")), ("temp", Say("Temp")), ("clock", Say("Clock")), ("power", Say("Power"))];
            foreach (var (part, p, tag, hue) in new[] { (OverlayPart.Gpu, "gpu", "GPU", Violet), (OverlayPart.Cpu, "cpu", "CPU", Sky) })
            {
                // The processor's clocks (up to four of them) take a line under its figures instead of a column.
                string clocks = p == "cpu" ? CpuClockLine() : ""; var cols = keys.Where(k => Has($"{p}.{k.Key}") && (p, k.Key) is not ("cpu", "clock")).ToList(); if (Section(part) is null || cols.Count == 0 && clocks.Length == 0) continue;
                Rule(x, y, x + w, y, rule); y += 8;
                Box(new RectangleF(x, y + 3, 3, 15), hue, 1); float a = T(tag, 14, hue, x + 10, y + 10); T(Name(part), 11.5f, Soft, x + w, y + 10, 1, false, max: w - a - 30); y += 26;
                float cwid = w / cols.Count;
                for (int i = 0; i < cols.Count; i++) { float cx = x + i * cwid; T(V($"{p}.{cols[i].Key}"), cols.Count > 3 ? 18 : 23, Color.White, cx, y + 13, num: true, max: cwid - 6); T(cols[i].Label, 11.5f, Soft, cx, y + 37, bold: false); }
                if (cols.Count > 0) y += 54;
                if (clocks.Length > 0) { T(clocks, 12, Soft, x, y + 4, bold: false); y += 20; }
            }
            var bars = new[] { ("ram.used", "ram.load", "RAM", vm.RamTotalText, Aqua), ("gpu.vram", "gpu.vramload", "VRAM", vm.VramTotalText, Violet) }.Where(b => Has(b.Item1)).ToList();
            if (bars.Count > 0)
            {
                Rule(x, y, x + w, y, rule); y += 8;
                foreach (var (used, load, label, total, hue) in bars)
                {
                    Box(new RectangleF(x, y + 3, 3, 15), hue, 1); T(label, 14, hue, x + 10, y + 10);
                    string text = Of(used, total); float tw = W(text, 13.5f, num: true), bx = x + 68, bw = Math.Max(20, w - 68 - tw - 12);
                    Box(new RectangleF(bx, y + 6, bw, 8), track, 4); if (Share(load) > 0) Box(new RectangleF(bx, y + 6, Math.Max(8, (float)(bw * Share(load))), 8), hue, 4);
                    T(text, 13.5f, Color.White, x + w, y + 10, 1, num: true); y += 26;
                }
                y += 2;
            }
            if (Has("net.ping"))
            {
                Rule(x, y, x + w, y, rule); y += 8;
                Box(new RectangleF(x, y + 5, 3, 15), Rose, 1); T(Say("Net"), 14, Rose, x + 10, y + 12); T(V("net.ping"), 20, Color.White, x + 76, y + 12, num: true);
                string side = Has("net.down") ? $"↓ {V("net.down")}  ↑ {V("net.up")}" : Has("net.loss") ? V("net.loss") + " " + Say("PacketLoss") : "";
                if (side.Length > 0) T(side, 11.5f, Soft, x + w, y + 12, 1, false); y += 30;
            }
            return new SizeF(Wd, y + 8);
        }

        // ——— Heat table: every temperature now, its trace and its highest since the overlay came on, in groups ———
        private SizeF Heat()
        {
            const float Wd = 300, x = 14, w = Wd - 28;
            Color rule = Hex("#333A45");
            Card(Hex("#171C23"), 14);
            float y = Header(x, 12, w, Color.White, Say("Thermals"), Soft) + 12;
            Rule(x, y, x + w, y, rule); y += 8;
            T(Say("Sensor"), 11, Soft, x, y + 9, bold: false); T(Say("NowTitle"), 11, Soft, x + w - 62, y + 9, 1, false); T(Say("Max"), 11, Soft, x + w, y + 9, 1, false); y += 24;
            var groups = new (string Name, string Sub, Color Hue, (string Id, string Label)[] Rows)[]
            {
                ("CPU", Name(OverlayPart.Cpu), Sky, [("cpu.temp", Say("Package")), ("cpu.hotcore", Say("HotCore")), ("cpu.tctl", "Tctl/Tdie"), .. Enumerable.Range(1, 8).Select(n => ($"cpu.ccdtemp{n}", $"CCD {n}"))]),
                ("GPU", Name(OverlayPart.Gpu), Violet, [("gpu.temp", Say("Core")), ("gpu.hotspot", Say("HotSpot")), ("gpu.vramtemp", "VRAM")]),
                ("RAM", vm.RamTotalText is { } total ? total + " " + Say("Installed") : "", Aqua, [("ram.temp", "DIMM")]),
                (Say("Disk"), "", Amber2, [("storage.temp", Say("HottestDrive"))]),
            };
            bool first = true;
            foreach (var (name, sub, hue, list) in groups)
            {
                var rows = list.Where(r => Has(r.Id)).ToList(); string clocks = name == "CPU" ? CpuClockLine() : ""; if (rows.Count == 0 && clocks.Length == 0) continue;
                if (!first) { Rule(x - 2, y, x + w + 2, y, rule); y += 8; } first = false;
                Box(new RectangleF(x, y + 3, 3, 15), hue, 1); float a = T(name, 13.5f, hue, x + 10, y + 10); T(sub, 11, Soft, x + w, y + 10, 1, false, max: w - a - 30); y += 26;
                if (clocks.Length > 0) { T(clocks, 11.5f, Soft, x, y + 6, bold: false); y += 20; }
                foreach (var (id, label) in rows)
                {
                    T(label, 13, Color.White, x, y + 12, bold: false, max: 92); Swing(new RectangleF(x + 100, y + 5, 56, 14), R(id)!.Trend is { } ? Trend(id) : [], hue);
                    T(V(id), 16, Color.White, x + w - 62, y + 12, 1, num: true); T(Tight(R(id)!.PeakText), 14, Soft, x + w, y + 12, 1, false, num: true); y += 26;
                }
                y += 4;
            }
            return new SizeF(Wd, y + 6);
        }
    }
}
