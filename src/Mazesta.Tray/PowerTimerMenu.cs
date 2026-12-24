using System.Diagnostics; using Mazesta.Core.Tray;
namespace Mazesta.Tray;

/// <summary>
/// "Sleep or shut down the computer in so long", in the tray's menu: for each of the two a few ready waits and one the technician types (minutes, or hours:minutes).
/// One at a time; setting another replaces it, and the menu shows how long is left and cancels it. A minute before it happens a notification says so. It is kept in
/// memory only (a tray built again in another language goes on with it): if the tray ends, so does the plan (a shutdown nobody can see coming must never survive a restart). One timer, set to the moment it is next needed.
/// </summary>
internal sealed class PowerTimerMenu : IDisposable
{
    private static readonly int[] Presets = [15, 30, 60, 120, 180, 300];
    private readonly Action<string, ToolTipIcon> _notify; private readonly System.Windows.Forms.Timer _timer = new();
    private static PowerSchedule? _plan; private static bool _warned;
    public ToolStripMenuItem Menu { get; }

    public PowerTimerMenu(Action<string, ToolTipIcon> notify)
    {
        _notify = notify; _timer.Tick += (_, _) => Tick();
        Menu = new ToolStripMenuItem(TrayText.PowerTimer);
        Menu.DropDownOpening += (_, _) => Build();
        Build(); Arm();
    }

    /// <summary>The same menu to open on its own (from the round menu), filled now.</summary>
    public ToolStripDropDown Alone() => Radial.WheelForm.Alone(Menu, Build);

    private void Build()
    {
        Menu.DropDownItems.Clear();
        if (_plan is { } plan)
        {
            Menu.DropDownItems.Add(new ToolStripMenuItem(TrayText.PowerPlanned(plan.Action, PowerSchedule.Format(plan.Left(DateTimeOffset.Now)))) { Enabled = false });
            Menu.DropDownItems.Add(new ToolStripMenuItem(TrayText.PowerCancel, null, (_, _) => Cancel()));
            Menu.DropDownItems.Add(new ToolStripSeparator());
        }
        foreach (var action in new[] { PowerAction.Sleep, PowerAction.Shutdown })
        {
            var sub = new ToolStripMenuItem(TrayText.PowerAfter(action));
            foreach (int minutes in Presets) sub.DropDownItems.Add(new ToolStripMenuItem(TrayText.PowerWait(minutes), null, (_, _) => Set(action, TimeSpan.FromMinutes(minutes))));
            sub.DropDownItems.Add(new ToolStripSeparator());
            sub.DropDownItems.Add(new ToolStripMenuItem(TrayText.PowerCustom, null, (_, _) => Ask(action)));
            Menu.DropDownItems.Add(sub);
        }
    }

    private void Ask(PowerAction action)
    {
        using var form = new WaitForm(TrayText.PowerAfter(action));
        if (form.ShowDialog() == DialogResult.OK && form.Wait is { } wait) Set(action, wait);
    }

    /// <summary>Asks for a time in the technician's own words; one that cannot be read is said so under the box, which stays open.</summary>
    private sealed class WaitForm : Popup
    {
        public TimeSpan? Wait { get; private set; }
        public WaitForm(string title)
        {
            Glassy = false; Text = title; Sizable = false; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(U(420), U(252));
            var help = new Label { Text = TrayText.PowerCustomHelp, Dock = DockStyle.Top, Height = 48, ForeColor = Theme.Paper2, RightToLeft = TrayText.Dir };
            var box = new TextBox { Text = "60", RightToLeft = RightToLeft.No, AccessibleName = TrayText.PowerCustomHelp }; var field = Theme.Boxed(box, 380); field.Dock = DockStyle.Top;
            var wrong = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Fail, Font = Theme.Reg(9f), RightToLeft = TrayText.Dir, Padding = new Padding(0, 4, 0, 0) }; box.TextChanged += (_, _) => wrong.Text = "";
            var ok = Theme.Button(TrayText.PowerSet, true); var no = Theme.Button(TrayText.PowerNo); no.DialogResult = DialogResult.Cancel; AcceptButton = ok; CancelButton = no;
            ok.Click += (_, _) => { Wait = PowerSchedule.ParseWait(box.Text); if (Wait is null) { wrong.Text = TrayText.PowerBadWait; box.Focus(); box.SelectAll(); } else DialogResult = DialogResult.OK; };
            var bar = Foot(); bar.Controls.AddRange([ok, no]); var inside = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 0) }; inside.Controls.Add(wrong); inside.Controls.Add(field); inside.Controls.Add(help);
            Controls.Add(inside); Controls.Add(new HairLine(DockStyle.Bottom)); Controls.Add(bar); Controls.Add(new HairLine(DockStyle.Top)); Controls.Add(Theme.Banner("\uE7E8", title));
            Shown += (_, _) => { Front(this); box.Focus(); box.SelectAll(); };
        }
    }

    private void Set(PowerAction action, TimeSpan wait)
    {
        _plan = new(action, DateTimeOffset.Now + wait); _warned = false;
        Arm(); _notify(TrayText.PowerSetNote(action, PowerSchedule.Format(wait)), ToolTipIcon.Info);
    }

    private void Cancel() { _timer.Stop(); _plan = null; _notify(TrayText.PowerCancelled, ToolTipIcon.Info); }

    /// <summary>The timer waits for the warning, then for the moment itself: nothing wakes in between.</summary>
    private void Arm()
    {
        if (_plan is not { } p) return;
        var now = DateTimeOffset.Now; var next = !_warned && p.Left(now) > PowerSchedule.Warning ? p.Left(now) - PowerSchedule.Warning : p.Left(now);
        _timer.Stop(); _timer.Interval = (int)Math.Clamp(next.TotalMilliseconds, 1000, int.MaxValue); _timer.Start();
    }

    private void Tick()
    {
        _timer.Stop();
        if (_plan is not { } p) return;
        var now = DateTimeOffset.Now;
        if (p.IsDue(now) || (_warned && p.Left(now) <= TimeSpan.FromSeconds(2))) { _plan = null; Run(p.Action); return; }
        if (!_warned) { _warned = true; _notify(TrayText.PowerSoon(p.Action), ToolTipIcon.Warning); }
        Arm();
    }

    private void Run(PowerAction action)
    {
        try
        {
            if (action == PowerAction.Sleep) Application.SetSuspendState(PowerState.Suspend, false, false);
            else Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { _notify(TrayText.PowerFailed(e.Message), ToolTipIcon.Error); }
    }

    public void Dispose() => _timer.Dispose();
}
