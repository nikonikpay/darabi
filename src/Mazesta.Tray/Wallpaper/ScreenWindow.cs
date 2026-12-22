using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Windows.Forms;
using Mazesta.Core.Wallpaper;
using Vortice.MediaFoundation;
namespace Mazesta.Tray.Wallpaper;

/// <summary>
/// One screen's wallpaper (or all screens', when spanning). The frame is the layered window the desktop's composition needs; what is drawn is
/// its child: a video's frames are decoded on the graphics card and presented by Media Foundation, a still picture is painted once, and nothing here wakes up while
/// it is paused. The frame is shown only once there is a picture in it, so a change never flashes black and a file that cannot be shown leaves
/// Windows' own wallpaper in sight.
/// </summary>
internal sealed class ScreenWindow : IDisposable
{
    private readonly NativeWindow _frame = new(); private readonly Surface _surface, _shade; private Surface? _video; private readonly DesktopLayer _layer;
    private readonly Control _post = new();
    private WallpaperPlace _place;
    private IMFMediaEngine? _engine; private IMFMediaEngineEx? _engineEx;
    private Image? _image; private System.Windows.Forms.Timer? _gif; private (int Frame, int Milliseconds)[] _frames = []; private int _at;
    private bool _paused, _disposed; private readonly double _start;

    public WallpaperPlace Place => _place;
    /// <summary>"missing", "unsupported", or "lost": it played and then stopped (a graphics driver replaced under it), worth another try.</summary>
    public string? Error { get; private set; }
    public bool Ready { get; private set; }
    public nint Handle => _frame.Handle;
    /// <summary>Where the video is, in seconds; it goes on from there after it was closed for a game.</summary>
    public double At => _engine is not null && Ready && Error is null ? _engine.CurrentTime : 0;
    /// <summary>The first picture is up, or it failed after all (both said by Media Foundation later).</summary>
    public event Action<ScreenWindow>? Changed;

    public ScreenWindow(DesktopLayer layer, WallpaperPlace place, bool paused, double at)
    {
        _layer = layer; _place = place; _paused = paused; _start = at; _ = _post.Handle;   // a window of this thread, to post to
        var corner = Origin();
        _frame.CreateHandle(new CreateParams
        {
            Parent = layer.Parent, Style = Native.WS_CHILD | Native.WS_CLIPCHILDREN, ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE,
            X = corner.X, Y = corner.Y, Width = place.Bounds.Width, Height = place.Bounds.Height,
        });
        Native.SetLayeredWindowAttributes(_frame.Handle, 0, 255, 2);
        var size = new Size(place.Bounds.Width, place.Bounds.Height);
        _surface = new Surface(_frame.Handle, size, 0, () => Paint);
        _shade = new Surface(_frame.Handle, size, Native.WS_EX_LAYERED, () => g => g.Clear(Color.Black));
        Open();
    }

    private Native.POINT Origin() { var p = new Native.POINT { X = _place.Bounds.Left, Y = _place.Bounds.Top }; Native.ScreenToClient(_layer.Parent, ref p); return p; }

    /// <summary>
    /// Puts the frame on its screen, just below the icons (24H2) or on top inside the picture's own window (older). Also called while it runs:
    /// Explorer moves its desktop's origin when a screen is added to the left, some time after Windows said the screens changed, and draws its own
    /// picture anew above ours when that is changed.
    /// </summary>
    public void Settle()
    {
        if (!Ready || Error is not null) return;
        bool above = _layer.Below != 0 && Native.GetWindow(_layer.Below, 2 /* GW_HWNDNEXT */) is var next && next != Handle && Native.ClassOf(next) == "WorkerW";
        if (Native.IsWindowVisible(Handle) && !above && Native.GetWindowRect(Handle, out var r) && new Box(r.Left, r.Top, r.Right, r.Bottom) == _place.Bounds) return;
        var at = Origin();
        Native.SetWindowPos(Handle, _layer.Below, at.X, at.Y, _place.Bounds.Width, _place.Bounds.Height, 0x0010 | 0x0040);   // NOACTIVATE | SHOWWINDOW
    }

    /// <summary>The same file on the same screen with another look or volume: changed as it plays.</summary>
    public void Update(WallpaperPlace place)
    {
        if (place == _place) return;
        _place = place;
        Shade(); Sound(); Arrange();
        if (_gif is not null) { _frames = Frames(); _at = 0; }
        if (_image is not null) _surface.Invalidate();
    }

    private void Shade()
    {
        if (!Ready) return;   // shown before the frame is in sight, it would not be drawn over a video
        Native.SetLayeredWindowAttributes(_shade.Handle, 0, (byte)((100 - _place.Look.Brightness) * 255 / 100), 2);
        Native.SetWindowPos(_shade.Handle, 0, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | (_place.Look.Brightness < 100 ? 0x0040u : 0x0080u));   // on top; shown only when it dims
    }

    private void Fail(string error) { Error = error; Native.SetWindowPos(Handle, 0, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0080); _gif?.Stop(); Changed?.Invoke(this); }
    private void Show() { if (Ready) return; Ready = true; Settle(); Shade(); Native.UpdateWindow(_surface.Handle); Changed?.Invoke(this); }

    private void Open()
    {
        if (!File.Exists(_place.Source)) { Error = "missing"; return; }
        var kind = WallpaperSettings.KindOf(_place.Source);
        try
        {
            if (kind == WallpaperKind.Video) OpenVideo();
            else if (kind != WallpaperKind.None) OpenImage(kind == WallpaperKind.Gif);
        }
        catch (Exception e) when (e is SharpGen.Runtime.SharpGenException or ArgumentException or IOException or UnauthorizedAccessException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException or DllNotFoundException) { Error = "unsupported"; }
    }

    private void OpenVideo()
    {
        using var factory = new IMFMediaEngineClassFactory();
        using var attributes = MediaFactory.MFCreateAttributes(2);
        // a window of its own, the size of the picture: Media Foundation takes which part of the video to show, but not where to put it
        _video = new Surface(_surface.Handle, new Size(_place.Bounds.Width, _place.Bounds.Height), 0, () => null);
        attributes.Set(MediaEngineAttributeKeys.PlaybackHwnd.Guid, (ulong)_video.Handle);
        _engine = factory.CreateInstance(MediaEngineCreateFlags.None, attributes, OnEvent);
        _engineEx = _engine.QueryInterfaceOrNull<IMFMediaEngineEx>();
        _engine.Loop = true; _engine.AutoPlay = true;   // also when paused: it is stopped at its first picture, not before there is one
        Sound();
        _engine.SetSource(new Uri(_place.Source).AbsoluteUri);
    }

    // Raised on Media Foundation's own thread.
    private void OnEvent(MediaEngineEvent e, nuint param1, int param2)
    {
        if (_disposed) return;
        if (e == MediaEngineEvent.Error) Post(() => Fail(Ready ? "lost" : "unsupported"));
        // no codec for its picture (HEVC without the Store's extension): the sound alone would play, with no error said
        else if (e == MediaEngineEvent.LoadedMetadata) Post(() => { if (_engine?.HasVideo() == true) { if (_start > 0) _engine.CurrentTime = _start; Arrange(); } else { _engine?.Pause(); Fail("unsupported"); } });
        else if (e is MediaEngineEvent.FormatChange or MediaEngineEvent.Playing) Post(Arrange);
        else if (e == MediaEngineEvent.FirstFrameReady) Post(() => { Show(); if (_paused) _engine?.Pause(); Sound(); });
    }
    private void Post(Action action) { try { _post.BeginInvoke(() => { if (!_disposed) action(); }); } catch (InvalidOperationException) { } }

    private void Sound()
    {
        if (_engine is null) return;
        _engine.Muted = _place.Volume == 0 || (_paused && !Ready); _engine.Volume = _place.Volume / 100.0;
    }

    private void Arrange()
    {
        if (_engine is null || _engineEx is null || _video is null) return;
        _engine.DefaultPlaybackRate = _engine.PlaybackRate = _place.Look.SpeedPercent / 100.0;   // loading a source puts it back to the default
        _engine.GetNativeVideoSize(out int w, out int h);
        if (w <= 0 || h <= 0) return;
        var p = WallpaperLayout.Place(_place.Look.Fit, _place.Look.Align, w, h, _place.Bounds.Width, _place.Bounds.Height);
        Native.SetWindowPos(_video.Handle, 0, p.Target.Left, p.Target.Top, p.Target.Width, p.Target.Height, 0x0004 | 0x0010);   // NOZORDER | NOACTIVATE
        _engineEx.UpdateVideoStream(
            new VideoNormalizedRect { Left = (float)p.X, Top = (float)p.Y, Right = (float)(p.X + p.Width), Bottom = (float)(p.Y + p.Height) },
            new Vortice.RawRect(0, 0, p.Target.Width, p.Target.Height), null);
    }

    private void OpenImage(bool animated)
    {
        _image = Image.FromStream(new MemoryStream(File.ReadAllBytes(_place.Source)));   // from memory: the file stays free to delete or replace
        // a phone's photo is stored lying down, with a note of which way is up
        if (_image.PropertyIdList.Contains(0x0112) && _image.GetPropertyItem(0x0112)?.Value is { Length: >= 2 } turned)
            _image.RotateFlip(BitConverter.ToUInt16(turned) switch
            {
                2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone, 4 => RotateFlipType.RotateNoneFlipY, 5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone,
            });
        if (animated && (_frames = Frames()).Length > 1)
        {
            var dimension = new FrameDimension(_image.FrameDimensionsList[0]);
            _gif = new System.Windows.Forms.Timer { Interval = _frames[0].Milliseconds };
            _gif.Tick += (_, _) => { _at = (_at + 1) % _frames.Length; _image!.SelectActiveFrame(dimension, _frames[_at].Frame); _gif.Interval = _frames[_at].Milliseconds; _surface.Invalidate(); };
            if (!_paused) _gif.Start();
        }
        Show();
    }

    private (int, int)[] Frames()
    {
        if (_image is null || _image.FrameDimensionsList.Length == 0) return [];
        int count = _image.GetFrameCount(new FrameDimension(_image.FrameDimensionsList[0]));
        byte[] d = _image.PropertyIdList.Contains(0x5100) ? _image.GetPropertyItem(0x5100)!.Value! : [];   // each frame's delay in 1/100 s
        return WallpaperGif.Schedule([.. Enumerable.Range(0, count).Select(i => d.Length >= (i + 1) * 4 ? BitConverter.ToInt32(d, i * 4) : 0)], _place.Look.SpeedPercent);
    }

    private void Paint(Graphics g)
    {
        g.Clear(Color.Black);
        if (_image is null) return;
        var p = WallpaperLayout.Place(_place.Look.Fit, _place.Look.Align, _image.Width, _image.Height, _place.Bounds.Width, _place.Bounds.Height);
        g.InterpolationMode = _gif is null ? InterpolationMode.HighQualityBicubic : InterpolationMode.Bilinear;
        g.CompositingMode = CompositingMode.SourceOver; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_image, new Rectangle(p.Target.Left, p.Target.Top, p.Target.Width, p.Target.Height),
            new RectangleF((float)(p.X * _image.Width), (float)(p.Y * _image.Height), (float)(p.Width * _image.Width), (float)(p.Height * _image.Height)), GraphicsUnit.Pixel);
    }

    public void SetPaused(bool paused)
    {
        if (paused == _paused) return;
        _paused = paused;
        if (_engine is not null && Ready) { if (paused) _engine.Pause(); else { _engine.Play(); _engine.PlaybackRate = _place.Look.SpeedPercent / 100.0; } }
        if (paused) _gif?.Stop(); else _gif?.Start();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _gif?.Dispose();
        try { _engine?.Shutdown(); } catch (SharpGen.Runtime.SharpGenException) { }
        _engineEx?.Dispose(); _engine?.Dispose(); _image?.Dispose();
        _post.Dispose(); _shade.DestroyHandle(); _video?.DestroyHandle(); _surface.DestroyHandle(); _frame.DestroyHandle();
    }

    /// <summary>A child filling the frame, painted by <paramref name="painter"/>; when that gives nothing, a video presents into it by itself.</summary>
    private sealed class Surface : NativeWindow
    {
        private readonly Size _size; private readonly Func<Action<Graphics>?> _painter;
        public Surface(nint parent, Size size, int exStyle, Func<Action<Graphics>?> painter)
        {
            _size = size; _painter = painter;
            CreateHandle(new CreateParams { Parent = parent, Style = Native.WS_CHILD | Native.WS_CLIPCHILDREN | (exStyle == 0 ? Native.WS_VISIBLE : 0), ExStyle = Native.WS_EX_NOACTIVATE | exStyle, Width = size.Width, Height = size.Height });
        }
        public void Invalidate() => Native.InvalidateRect(Handle, 0, false);

        protected override void WndProc(ref Message m)
        {
            const int WM_PAINT = 0x000F, WM_ERASEBKGND = 0x0014;
            if (m.Msg == WM_ERASEBKGND) { m.Result = 1; return; }
            if (m.Msg == WM_PAINT && _painter() is { } paint)
            {
                nint hdc = Native.BeginPaint(Handle, out var ps);
                // drawn off screen and put up at once: a GIF's next frame would otherwise show the black under it for a moment
                try { using var frame = BufferedGraphicsManager.Current.Allocate(hdc, new Rectangle(Point.Empty, _size)); paint(frame.Graphics); frame.Render(); }
                finally { Native.EndPaint(Handle, ref ps); }
                m.Result = 0; return;
            }
            base.WndProc(ref m);
        }
    }
}
