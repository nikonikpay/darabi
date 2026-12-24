using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>The simulations against answers known on paper, and what the benchmark's own scenes leave over. Nothing here is timed, so a busy
/// computer does not matter: CfdMeasure.exe accuracy still|slosh|dam|water|blast|blast-light|blast-pro</summary>
static class Accuracy
{
    const double Dt = 0.25 * 1.3 / 17.6, Sound = 16;

    public static void Run(string what, Action<string> say)
    {
        if (what == "still") Still(say); else if (what == "slosh") Slosh(say); else if (what == "dam") Dam(say); else if (what == "water") Water(say); else Blast(say, what == "blast-pro" ? 0 : what == "blast-light" ? CfdKind.LightBlast : BlastScene.FullScale);
    }

    /// <summary>Water at rest: the density at each height against Tait's under the weight of the water above it.</summary>
    static void Still(Action<string> say)
    {
        const float g = 0.15f; const int wide = 40, deep = 20;
        using var s = new WaterSolver(new(wide + 2, 90, deep, (x, y) => x is >= 1 and <= wide && y is >= 1 and < 88, 0.3, g, Unfed: 1), 60 / 87.0, PinnedCrew.OnePerCore());
        for (int k = 0; k < 6; k++) { s.Step(3000); var m = s.Measure(); say($"t {s.Time:F0}: top speed {m.TopSpeed:F3}, densest {m.TopDensity:F3}, outside {m.Outside}"); }
        var layer = new int[90]; double top = 0; for (int i = 0; i < s.Particles; i++) { var p = s.Particle(i); if (p.X is > 6 and < wide - 4 && p.Z is > 5 and < deep - 5) layer[(int)p.Y]++; top = Math.Max(top, p.Y); }
        double area = (wide - 10) * (deep - 10.0), sum = 0; int n = 0;
        // The surface: where the counted water ends, from the mass over the area.
        for (int y = 6; y < 50; y += 5)
        {
            double got = Enumerable.Range(y, 5).Average(j => layer[j]) / area, above = Enumerable.Range(y, 84 - y).Sum(j => layer[j]) / area - 2.5 * got;
            double want = Math.Pow(1 + 7 * g * above / (Sound * Sound), 1.0 / 7);
            say($"height {y + 2.5,5:F1}: density {got:F3}, by theory {want:F3}, {100 * (got / want - 1):+0.0;-0.0} %"); sum += Math.Abs(got / want - 1); n++;
        }
        say($"mean error {100 * sum / n:F1} %; surface at {top:F1} (60 poured)");
    }

    /// <summary>A box tipped to and fro: the water's natural frequency, found from how its weight moves, against linear wave theory.</summary>
    static void Slosh(Action<string> say)
    {
        const float g = 0.15f, tilt = 0.05f; const int wide = 80, deep = 12, period = 3000, every = 25; const double fill = 40;
        using var s = new WaterSolver(new(wide + 2, 80, deep, (x, y) => x is >= 1 and <= wide && y is >= 1 and < 78, 0.3, g, tilt, period, Unfed: 1), fill / 77, PinnedCrew.OnePerCore());
        var at = new List<double>();
        for (int k = 0; k < 480; k++) { s.Step(every); double sum = 0; for (int i = 0; i < s.Particles; i++) sum += s.Particle(i).X; at.Add(sum / s.Particles - 1 - wide / 2.0); }
        double Model(double w, double damp, double gain)
        {
            double x = 0, v = 0, off = 0; int k = 0; long step = 0;
            foreach (double seen in at) { for (int i = 0; i < every; i++, step++) { double turn = tilt * Math.Sin(2 * Math.PI * step / period); v += Dt * (-w * w * (x + gain * Math.Tan(turn)) - damp * v); x += Dt * v; } off += (x - seen) * (x - seen); k++; }
            return Math.Sqrt(off / k);
        }
        double theory = Math.Sqrt(g * Math.PI / wide * Math.Tanh(Math.PI * fill / wide)), lean = wide * wide / (12 * fill), best = double.MaxValue, bw = 0, bd = 0, bg = 0;
        for (double w = 0.6; w <= 1.4; w += 0.01) foreach (double d in new[] { 0, .005, .01, .02, .03, .05, .08 }) for (double q = 0.7; q <= 1.3; q += 0.05)
        { double off = Model(w * theory, d, q * lean); if (off < best) (best, bw, bd, bg) = (off, w, d, q); }
        say($"natural frequency {bw * theory:F4}, by theory {theory:F4}: {100 * (bw - 1):+0.0;-0.0} %; lean {100 * (bg - 1):+0.0;-0.0} %; damping {bd}; the fit is off by {best:F3} of a swing of {at.Max(Math.Abs):F3} spacings; densest {s.Measure().TopDensity:F3}");
    }

    /// <summary>A column of water let go in a long channel, twice as high as wide, against the measurements of Martin and Moyce (1952, Phil.
    /// Trans. R. Soc. A 244, 312-324): the front along the floor (table 2, a = 2.25 in, mean; their clock is set at Z = 1.44) and the height left
    /// at the wall (table 6, mean).</summary>
    static void Dam(Action<string> say)
    {
        const int a = 60, high = 2 * a, deep = 14, wide = 8 * a; const float g = 5f / high;
        (double Z, double T)[] front = [(1.89, 1.63), (2.33, 1.98), (2.78, 2.32), (3.22, 2.65), (3.67, 2.97), (4.11, 3.33), (5, 4.02), (5.89, 4.44), (7, 5.09)];
        (double H, double T)[] fall = [(.89, .77), (.78, 1.08), (.67, 1.46), (.56, 1.84), (.44, 2.21), (.33, 2.70)];
        using var s = new WaterSolver(new(wide, high + 20, deep, (_, _) => true, Gravity: g) { Start = (x, y, _) => x < a && y < high }, 0, PinnedCrew.OnePerCore());
        var z = new List<(double T, double Z, double H)>(); double unit = Math.Sqrt(g / a);
        while (z.Count == 0 || z[^1].Z < 7.2 && s.StepsDone < 12000)
        {
            s.Step(20); var along = new List<float>(); var up = new int[high + 20];
            for (int i = 0; i < s.Particles; i++) { var p = s.Particle(i); if (p.Y < 4) along.Add(p.X); if (p.X < 5) up[(int)p.Y]++; }
            along.Sort(); int top = Array.FindLastIndex(up, n => n > 5 * deep / 2); z.Add((s.StepsDone * WaterSolver.TankDt * unit, along[^(2 * deep)] / (double)a, (top + 1.0) / high));
        }
        double At(Func<(double T, double Z, double H), bool> past) => z.First(past).T;
        double off = 1.19 - Math.Sqrt(2) * At(v => v.Z >= 1.44), sum = 0;
        foreach (var (Z, T) in front) { double got = Math.Sqrt(2) * At(v => v.Z >= Z) + off; say($"front at {Z:F2} widths: T {got:F2}, measured {T:F2}, {100 * (got / T - 1):+0.0;-0.0} %"); sum += Math.Abs(got / T - 1); }
        double fastest = 0; for (int k = 25; k < z.Count; k++) fastest = Math.Max(fastest, (z[k].Z - z[k - 25].Z) / (z[k].T - z[k - 25].T) / Math.Sqrt(2)); 
        double fell = 0; foreach (var (H, T) in fall) { double got = At(v => v.H <= H); say($"height at the wall {H:F2}: {got:F2}, measured {T:F2}, {100 * (got / T - 1):+0.0;-0.0} %"); fell += Math.Abs(got / T - 1); }
        say($"mean error: front {100 * sum / front.Length:F1} %, height {100 * fell / fall.Length:F1} %; fastest front {fastest:F2}, measured 1.71, shallow-water theory 2; {s.Measure()}");
    }

    /// <summary>The benchmark's water: how fast and how squeezed it gets.</summary>
    static void Water(Action<string> say)
    {
        using var scene = CfdKind.Water.Create(PinnedCrew.OnePerCore()); var s = ((WaterScene)scene).Solver;
        for (int k = 0; k < 10; k++)
        {
            scene.Step(750); var speed = new double[s.Particles]; for (int i = 0; i < speed.Length; i++) speed[i] = s.Particle(i).Speed;
            Array.Sort(speed); var rho = s.Densities(); Array.Sort(rho);
            say($"step {scene.StepsDone}: speed median {speed[speed.Length / 2]:F2}, 99.9 % {speed[(int)(speed.Length * .999)]:F2}, top {speed[^1]:F2}, at the limit {100.0 * speed.Count(v => v > 7.99) / speed.Length:F4} %; density 1 % {rho[rho.Length / 100]:F3}, median {rho[rho.Length / 2]:F3}, 99 % {rho[(int)(rho.Length * .99)]:F3}, top {rho[^1]:F3}");
        }
    }

    /// <summary>The benchmark's explosion: how much divergence its pressure solve leaves.</summary>
    static void Blast(Action<string> say, float scale)
    {
        if (scale == 0)   // the professional size, every step of its first forty and the round's end
        {
            using var pro = CfdKind.ProBlast.Create(PinnedCrew.OnePerCore()); var g = ((BlastStage)pro).Solver; double worst = 0; int at = 0;
            for (int k = 1; k <= 40; k++) { pro.Step(1); double r = g.Measure().Residual; if (r > worst) (worst, at) = (r, k); if (k <= 3 || k % 10 == 0) say($"step {k}: divergence left {100 * r:F2} %"); }
            say($"most left in the first 40 steps: {100 * worst:F2} % at step {at}"); return;
        }
        using var scene = CfdKind.BlastAt(scale).Create(PinnedCrew.OnePerCore()); var s = ((BlastScene)scene).Solver;
        for (int k = 0; k < 16; k++) { scene.Step(15); var m = s.Measure(); say($"step {scene.StepsDone}: divergence left {100 * m.Residual:F1} %, top speed {m.TopSpeed:F2} cells a step, least {m.LeastDensity:G3}"); }
    }
}
