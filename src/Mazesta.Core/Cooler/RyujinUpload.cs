namespace Mazesta.Core.Cooler;

/// <summary>A Ryujin or Strix cooler as an upload sees it.</summary>
/// <remarks>The senders throw <see cref="IOException"/> when Windows does not deliver.</remarks>
public interface IRyujinWire
{
    void Send(byte[] report);
    /// <summary>The next report from the cooler, or null when none came within <paramref name="wait"/>.</summary>
    byte[]? Read(TimeSpan wait);
    /// <summary>Sends one piece of the file on the other interface.</summary>
    void Bulk(byte[] chunk);
}

/// <summary>
/// Storing a picture or an animation on a Ryujin and taking it off. The cooler confirms with events, and its plain answers are sometimes missing, so only the
/// events count. A file is never put on the screen unless its writing was confirmed, and only this app's own place is written or deleted.
/// </summary>
public sealed class RyujinUpload(RyujinModel model, IRyujinWire wire, Action<TimeSpan> wait)
{
    private static readonly TimeSpan Answer = TimeSpan.FromSeconds(3), Event = TimeSpan.FromSeconds(6);
    private readonly List<byte[]> _early = [];   // an event can come before the answer to the message that caused it
    private bool _erased, _open, _left;

    public UploadResult Send(byte[] file, bool gif, Action<int>? percent = null) => gif && model.Film ? new(false, false, "A Strix is sent no animation (see RyujinModel.Film).") : Guard(() =>
    {
        if (file.Length == 0 || file.Length > RyujinProtocol.MaxFile) throw new Refused(ScreenTrouble.Full, $"{file.Length} bytes");
        Leave();
        var stored = Table();
        if (stored.FreeKb is { } free && !stored.Used(model, gif, model.Slot) && free < file.Length / 1024 + 1) throw new Refused(ScreenTrouble.Full, $"{free} KB free, {file.Length} bytes to send");
        // the second generation is told to delete first, as Armoury Crate does; the others write over their own place
        if (model.Screen == RyujinScreen.Second) { Delete(gif); Table(); }
        Ask(RyujinProtocol.Select(model, gif));
        Open();
        var go = Ask(RyujinProtocol.Announce(file.Length));
        if (go[2] != 0 || go[3] != 0 || go[4] != 0x10) throw new IOException($"The size was refused ({Convert.ToHexString(go.AsSpan(0, 5))}).");
        int pieces = (file.Length + RyujinProtocol.Chunk - 1) / RyujinProtocol.Chunk;
        for (int i = 0; i < pieces; i++)
        {
            var piece = new byte[RyujinProtocol.Chunk]; int at = i * RyujinProtocol.Chunk;
            file.AsSpan(at, Math.Min(piece.Length, file.Length - at)).CopyTo(piece);
            wire.Bulk(piece);
            if (Await(r => r[0] == 0xEE && r[1] == 0x14, Event) is null) throw new IOException($"Piece {i + 1} of {pieces} was not confirmed.");
            if (model.Film) wait(TimeSpan.FromMilliseconds(50));   // ASUS's library rests this long after each piece
            else if (i % 4 == 3) wait(TimeSpan.FromMilliseconds(130));   // without this rest a Ryujin II restarted in the middle of a file
            percent?.Invoke((i + 1) * 100 / pieces);
        }
        wire.Send(RyujinProtocol.End());
        if (Await(Slot(0xFF), Event) is not { } end || end[2] != 0) throw new IOException("The end of the file was not confirmed.");
        _open = false;
        foreach (var message in RyujinProtocol.Show(model, gif)) if (Ask(message)[2] is not 0 and var status) throw new IOException($"The screen refused the file (message {message[1]:X2}, status {status:X2}).");
    });

    /// <summary>Puts the cooler's own animation back and deletes the files in this app's place.</summary>
    public UploadResult Clear() => Guard(() =>
    {
        Leave(); var stored = Table();
        foreach (bool gif in new[] { false, true }) if (stored.Used(model, gif, model.Slot)) Delete(gif);
        Ask(RyujinProtocol.BuiltIn());
    });

    /// <summary>The screen's brightness in percent, or null when the cooler does not say.</summary>
    public int? Brightness() { try { return RyujinProtocol.BrightnessOf(model, Ask(RyujinProtocol.AskDisplay())); } catch (IOException) { return null; } }

    public UploadResult SetBrightness(int percent) => Guard(() =>
    {
        Ask(RyujinProtocol.Brightness(model, Ask(RyujinProtocol.AskDisplay()), percent));
        if (Brightness() is { } now && now != percent) throw new IOException($"The brightness reads {now}%, not {percent}%.");
    });

    private UploadResult Guard(Action work)
    {
        _erased = _open = _left = false;
        try
        {
            if (model.Screen == RyujinScreen.None) throw new InvalidOperationException("No picture messages are known for this model.");
            Drain();
            string firmware = RyujinProtocol.Firmware(Ask(RyujinProtocol.AskFirmware()));
            if (!firmware.StartsWith(model.Firmware, StringComparison.Ordinal)) throw new Refused(ScreenTrouble.Firmware, firmware);
            work();
            return new(true, _erased, null);
        }
        catch (IOException e)
        {
            Tidy(e is Refused { Trouble: ScreenTrouble.Stuck });
            return new(false, _erased, e.Message, e is Refused r ? r.Trouble : ScreenTrouble.None);
        }
    }

    /// <summary>A session left open makes every later upload fail, and half a file must not stay: closed, deleted, and the cooler's own animation shown.</summary>
    private void Tidy(bool stuck)
    {
        if (!_left) return;
        try
        {
            if (_open)
            {
                wire.Send(RyujinProtocol.End()); wait(TimeSpan.FromMilliseconds(500)); Drain();
                if (!stuck) { wire.Send(RyujinProtocol.Delete()); Await(Slot(0x03), Answer); }   // the place is still the selected one
            }
            wire.Send(RyujinProtocol.BuiltIn());
        }
        catch (IOException) { }
        _open = false;
    }

    private void Leave() { _left = true; Ask(RyujinProtocol.Leave(model)); wait(TimeSpan.FromMilliseconds(400)); Drain(); }

    private RyujinStorage Table()
    {
        wire.Send(RyujinProtocol.RefreshStorage());
        if (Await(r => r[0] == 0xEE && r[1] == 0x12, Event) is null) throw new IOException("The list of stored files was not refreshed.");
        // the plain answer to the refresh carries the same number and can come after its event; only the list has anything in it
        return RyujinProtocol.Storage(model, Ask(RyujinProtocol.AskStorage(), r => r.AsSpan(3).ContainsAnyExcept((byte)0)));
    }

    private void Delete(bool gif)
    {
        Ask(RyujinProtocol.Select(model, gif));
        _erased = true; wire.Send(RyujinProtocol.Delete());
        if (Await(Slot(0x03), Event) is not { } gone) throw new IOException("The deletion was not confirmed.");
        // a Strix answers 10 for a file its player still holds, and keeps it; a Ryujin III was captured answering 10 to a deletion that did happen
        if (model.Screen == RyujinScreen.Strix && gone[2] != 0) throw new IOException("The file is in use and was not deleted.");
        wait(TimeSpan.FromMilliseconds(500)); Drain();
    }

    /// <summary>Opens the place for writing. A session left over from a broken upload swallows the first try, so it is closed and asked once more; a place that says
    /// it is not ready is never asked again: only cutting the power frees it, and asking on makes it worse.</summary>
    private void Open()
    {
        _open = _erased = true;
        for (int attempt = 0; ; attempt++)
        {
            wire.Send(RyujinProtocol.Begin());
            if (Await(Slot(0x01), Event) is { } answer) { if (answer[2] != 0) throw new Refused(ScreenTrouble.Stuck, $"Not ready ({Convert.ToHexString(answer.AsSpan(0, 4))})."); return; }
            if (attempt == 1) throw new IOException("The cooler did not open its storage.");
            wire.Send(RyujinProtocol.End()); wait(TimeSpan.FromMilliseconds(500)); Drain();
        }
    }

    private static Func<byte[], bool> Slot(byte step) => r => r[0] == 0xEE && r[1] == 0x13 && r[3] == step;

    /// <summary>Sends a message and reads its answer, which carries the same number with the top bit off.</summary>
    private byte[] Ask(byte[] message, Func<byte[], bool>? mine = null)
    {
        int id = message[1] & 0x7F; _early.RemoveAll(r => r[0] == 0xEC && r[1] == id);
        wire.Send(message);
        return Await(r => r[0] == 0xEC && r[1] == id && mine?.Invoke(r) != false, Answer) ?? throw new IOException($"No answer to message {message[1]:X2}.");
    }

    private byte[]? Await(Func<byte[], bool> match, TimeSpan limit)
    {
        int at = _early.FindIndex(r => match(r));
        if (at >= 0) { var found = _early[at]; _early.RemoveAt(at); return found; }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (limit - clock.Elapsed is var left && left > TimeSpan.Zero)
        {
            if (wire.Read(left) is not { } report) return null;
            if (report.Length < 32) continue;
            if (match(report)) return report;
            _early.Add(report);
        }
        return null;
    }

    private void Drain() { _early.Clear(); while (wire.Read(TimeSpan.Zero) is not null) { } }

    private sealed class Refused(ScreenTrouble trouble, string message) : IOException(message) { public ScreenTrouble Trouble => trouble; }
}
