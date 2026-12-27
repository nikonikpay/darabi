using System.Buffers.Binary; using System.Security.Cryptography; using System.Text;
namespace Mazesta.Core.Cooler;

/// <summary>One thing to do while uploading: a 48-byte command whose answer is read (on the second pipe pair when <see cref="StatusPipe"/>), or bytes written
/// to the first pipe with no answer. <see cref="Frame"/> is the frame the bytes belong to, for progress.</summary>
public sealed record UploadStep(byte[] Bytes, bool Command, bool StatusPipe = false, int SettleMs = 0, int Frame = -1);

/// <summary>The cooler as an upload sees it.</summary>
/// <remarks>Both throw <see cref="IOException"/> when the cooler does not take the bytes or answer.</remarks>
public interface ICoolerWire
{
    /// <summary>Sends a command and reads its answer.</summary>
    void Ask(byte[] packet, bool statusPipe);
    /// <summary>Sends picture bytes; the cooler answers nothing.</summary>
    void Write(byte[] bytes);
}

/// <summary>Why a cooler took nothing, where the person can do something about it.</summary>
public enum ScreenTrouble { None, Stuck, Firmware, Full }

public sealed record UploadResult(bool Done, bool Erased, string? Error, ScreenTrouble Trouble = ScreenTrouble.None);

/// <summary>
/// Putting pictures on a DeepCool MYSTIQUE: the order of messages published by NguyenPhan2810/deepcool-mystique-aio from a capture of the maker's program on a
/// 360 under Windows (docs/RESEARCH-COOLER-SCREEN.md): the maker's opening block, erase, begin, for each frame a 64-byte header and the JPEG in 64-byte pieces,
/// a finishing line, commit, then clock and status. Erase deletes what is stored on the cooler. Nothing here reaches its firmware.
/// </summary>
public static class MystiqueUpload
{
    public const int Piece = 64, FinishLength = 55, MaxFrames = 255, MinLoopMs = 20;
    public const byte Erase = 0x14, Begin = 0x0F, Commit = 0x08, Identity = 0x12, Clock = 0x0A;
    private const int StepMs = 10, ClockMs = 100;

    /// <summary>The 64-byte header of one frame. <paramref name="frames"/> is 1 for a still picture, which is marked as such and carries no count or time.
    /// <paramref name="loopMs"/> is the time of one whole round of the animation, the same in every frame: the published projects call the field the
    /// frame's delay, but a 360 played 60 frames marked 1000 in a few seconds, and the maker's program, which plays correctly, works from the total.</summary>
    public static byte[] Header(ReadOnlySpan<byte> jpeg, int frames, int loopMs, int index, string contentId)
    {
        if (contentId.Length != 32) throw new ArgumentException("A content id is 32 characters.", nameof(contentId));
        var h = new byte[Piece];
        "DCLd"u8.CopyTo(h);
        h[4] = (byte)(frames > 1 ? 2 : 1);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(5), (uint)jpeg.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(9), Sum(jpeg));
        if (frames > 1) { h[13] = (byte)frames; BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(15), (ushort)Math.Clamp(loopMs, MinLoopMs, ushort.MaxValue)); }
        h[17] = (byte)index;
        Encoding.ASCII.GetBytes(contentId, h.AsSpan(20));
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(62), Sum(h.AsSpan(0, 62)));
        return h;
    }

    public static byte[] Finish() { var f = new byte[FinishLength]; "dcldfinish"u8.CopyTo(f); return f; }

    /// <summary>Everything to send, in order, to replace what the cooler shows with <paramref name="frames"/> (already checked with <see cref="ScreenJpeg"/>).</summary>
    public static IReadOnlyList<UploadStep> Plan(IReadOnlyList<ScreenFrame> frames, DateTime now)
    {
        if (frames.Count is 0 or > MaxFrames) throw new ArgumentException($"1 to {MaxFrames} frames.", nameof(frames));
        if (frames.Any(f => f.Jpeg.Length == 0)) throw new ArgumentException("A frame is empty.", nameof(frames));
        var plan = new List<UploadStep>();
        void Send(byte command, byte[] payload, int settle = StepMs, bool status = false) => plan.Add(new(MystiqueProtocol.Packet(command, payload), true, status, settle));
        // the maker's opening block, as captured: identity, display (tilt sensor on, 70%), mode, areas, graphs, empty labels, clock
        Send(Identity, []);
        plan.Add(new(MystiqueProtocol.DisplayRequest(new(true, 0, 70)), true, false, StepMs));
        Send(0x03, [0x01]); Send(0x04, [0, 0, 0, 0]); Send(0x07, []); Send(0x08, []); Send(0x05, [0x01, 0x01]); Send(0x0B, []); Send(0x06, [0x01]);
        foreach (byte label in new byte[] { 0x15, 0x16, 0x17 }) Send(label, "--"u8.ToArray());
        Send(Clock, Time(now), ClockMs);
        Send(Erase, []); Send(Begin, []);
        string id = ContentId(frames);
        // the screen spreads the frames evenly over the round; a round longer than the field holds (65.5 s) is played faster
        int loop = (int)Math.Min(ushort.MaxValue, frames.Sum(f => (long)Math.Max(0, f.DelayMs)));
        for (int i = 0; i < frames.Count; i++)
        {
            var jpeg = frames[i].Jpeg;
            plan.Add(new(Header(jpeg, frames.Count, loop, i, id), false, Frame: i));
            for (int at = 0; at < jpeg.Length; at += Piece) plan.Add(new(jpeg[at..Math.Min(at + Piece, jpeg.Length)], false, Frame: i));
        }
        plan.Add(new(Finish(), false, Frame: frames.Count - 1));
        Send(Commit, [0x01]);
        Send(Clock, Time(now), ClockMs);
        Send(MystiqueProtocol.Status, [], status: true);
        Send(Identity, []);
        return plan;
    }

    /// <summary>Taking the stored pictures off again: the erase on its own, after which the screen shows the maker's readings.</summary>
    public static IReadOnlyList<UploadStep> ClearPlan() => [new(MystiqueProtocol.Packet(Erase, []), true)];

    /// <summary>
    /// Sends a plan, stopping at the first message the cooler does not take. <paramref name="frame"/> is told each frame as it starts. It is not cancellable:
    /// a picture cut off halfway is worse than waiting the seconds it takes.
    /// </summary>
    public static UploadResult Run(IReadOnlyList<UploadStep> plan, ICoolerWire wire, Action<TimeSpan> wait, Action<int>? frame = null)
    {
        bool erased = false; int at = -1;
        try
        {
            foreach (var step in plan)
            {
                if (step.Frame > at) frame?.Invoke(at = step.Frame);
                if (!step.Command) { wire.Write(step.Bytes); continue; }
                if (step.Bytes[2] == Erase) erased = true;   // from the moment it is sent, what was on the screen cannot be counted on
                wire.Ask(step.Bytes, step.StatusPipe);
                if (step.SettleMs > 0) wait(TimeSpan.FromMilliseconds(step.SettleMs));
            }
            return new(true, erased, null);
        }
        catch (IOException e) { return new(false, erased, e.Message); }
    }

    private static byte[] Time(DateTime t) => [(byte)t.Year, (byte)(t.Year >> 8), (byte)t.Month, (byte)t.Day, (byte)t.Hour, (byte)t.Minute, (byte)t.Second];

    private static ushort Sum(ReadOnlySpan<byte> bytes) { int sum = 0; foreach (byte b in bytes) sum += b; return (ushort)sum; }

    /// <summary>One id for a whole upload; the cooler does not check it.</summary>
    private static string ContentId(IReadOnlyList<ScreenFrame> frames)
    {
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        foreach (var f in frames) md5.AppendData(f.Jpeg);
        return Convert.ToHexStringLower(md5.GetHashAndReset());
    }
}
