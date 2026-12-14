using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Windows.Forms;
using Mazesta.Core.Wallpaper;
using Vortice.MediaFoundation;
namespace Mazesta.Tray.Wallpaper;

/// <summary>
/// One screen's wallpaper (or all screens', when spanning). The frame is the layered window the desktop's composition needs; what is drawn is
/// its child: a video's frames are decoded on the graphics card and presented by Media Foundation, a still picture is painted once, and
/// nothing here wakes up while it is paused.
/// </summary>
internal sealed class ScreenWindow : IDisposable
{
    private readonly NativeWindow _frame = new(); private readonly Surface _surface;
    private readonly WallpaperSettings _settings; private readonly bool _sound;
    private IMFMediaEngine? _engine; private IMFMediaEngineEx? _engineEx;
    private Image? _image; private System.Windows.Forms.Timer? _gif; private int[] _delays = []; private int _at;
    private bool _paused, _disposed;

    public string Monitor { get; }
    public Rectangle Bounds { get; }
    public string Source { get; }
    public string? Error { get; private set; }
    public nint Handle => _frame.Handle;
    /// <summary>The video could not be played after all (said by Media Foundation later).</summary>
    public event Action? Failed;

    public ScreenWindow(DesktopLayer layer, string monitor, Rectangle bounds, string source, WallpaperSettings settings, bool sound)
    {
        Monitor = monitor; Bounds = bounds; Source = source; _settings = settings; _sound = sound;
        var at = new Native.POINT { X = bounds.X, Y = bounds.Y };
        Native.ScreenToClient(layer.Parent, ref at);
        _frame.CreateHandle(new CreateParams
        {
            Parent = layer.Parent, Style = Native.WS_CHILD | Native.WS_CLIPCHILDREN, ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE,
            X = at.X, Y = at.Y, Width = bounds.Width, Height = bounds.Height,
        });
        Native.SetLayeredWindowAttributes(_frame.Handle, 0, 255, 2);
        _surface = new Surface(this, _frame.Handle, bounds.Size);
        // NOMOVE | NOSIZE | NOACTIVATE | SHOWWINDOW: just below the icons (24H2), or on top inside the picture's own window (older)
        Native.SetWindowPos(_frame.Handle, layer.Below, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);
        Open();
    }

    private void Open()
    {
        if (!File.Exists(Source)) { Error = "missing"; return; }
        var kind = WallpaperSettings.KindOf(Source);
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
        attributes.Set(MediaEngineAttributeKeys.PlaybackHwnd.Guid, (ulong)_surface.Handle);
        _engine = factory.CreateInstance(MediaEngineCreateFlags.None, attributes, OnEvent);
        _engineEx = _engine.QueryInterfaceOrNull<IMFMediaEngineEx>();
        _engine.Loop = true; _engine.AutoPlay = true;
        _engine.Muted = !_sound || _settings.Volume == 0; _engine.Volume = _settings.Volume / 100.0;
        _engine.DefaultPlaybackRate = _engine.PlaybackRate = _settings.SpeedPercent / 100.0;
        _engine.SetSource(new Uri(Source).AbsoluteUri);
    }

    // Raised on Media Foundation's own thread.
    private void OnEvent(MediaEngineEvent e, nuint param1, int param2)
    {
        if (_disposed) return;
        if (e == MediaEngineEvent.Error) _surface.Post(() => { if (_disposed) return; Error = "unsupported"; Failed?.Invoke(); });
        else if (e is MediaEngineEvent.LoadedMetadata or MediaEngineEvent.FormatChange or MediaEngineEvent.Playing) _surface.Post(Arrange);
    }

    private void Arrange()
    {
        if (_disposed || _engine is null || _engineEx is null) return;
        _engine.PlaybackRate = _settings.SpeedPercent / 100.0;   // loading a source puts it back to the default
        _engine.GetNativeVideoSize(out int w, out int h);
        if (w <= 0 || h <= 0) return;
        var p = WallpaperLayout.Place(_settings.Fit, w, h, Bounds.Width, Bounds.Height);
        _engineEx.UpdateVideoStream(
            new VideoNormalizedRect { Left = (float)p.X, Top = (float)p.Y, Right = (float)(p.X + p.Width), Bottom = (float)(p.Y + p.Height) },
            new Vortice.RawRect(p.Target.Left, p.Target.Top, p.Target.Right, p.Target.Bottom), null);
        if (_paused) _engine.Pause();
    }

    private void OpenImage(bool animated)
    {
        _image = Image.FromStream(new MemoryStream(File.ReadAllBytes(Source)));   // from memory: the file stays free to delete or replace
        if (animated && _image.FrameDimensionsList.Length > 0)
        {
            var dimension = new FrameDimension(_image.FrameDimensionsList[0]);
            int frames = _image.GetFrameCount(dimension);
            if (frames > 1)
            {
                byte[] d = _image.PropertyIdList.Contains(0x5100) ? _image.GetPropertyItem(0x5100)!.Value! : [];   // each frame's delay in 1/100 s
                _delays = [.. Enumerable.Range(0, frames).Select(i => Math.Max(50, (d.Length >= (i + 1) * 4 ? BitConverter.ToInt32(d, i * 4) : 10) * 1000 / _settings.SpeedPercent))];
                _gif = new System.Windows.Forms.Timer { Interval = _delays[0] };
                _gif.Tick += (_, _) => { _at = (_at + 1) % frames; _image!.SelectActiveFrame(dimension, _at); _gif.Interval = _delays[_at]; _surface.Invalidate(); };
                _gif.Start();
            }
        }
        _surface.Invalidate();
    }

    private void Paint(Graphics g)
    {
        g.Clear(Color.Black);
        if (_image is null) return;
        var p = WallpaperLayout.Place(_settings.Fit, _image.Width, _image.Height, Bounds.Width, Bounds.Height);
        g.InterpolationMode = _gif is null ? InterpolationMode.HighQualityBicubic : InterpolationMode.Bilinear;
        g.CompositingMode = CompositingMode.SourceOver; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_image, new Rectangle(p.Target.Left, p.Target.Top, p.Target.Width, p.Target.Height),
            new RectangleF((float)(p.X * _image.Width), (float)(p.Y * _image.Height), (float)(p.Width * _image.Width), (float)(p.Height * _image.Height)), GraphicsUnit.Pixel);
    }

    public void SetPaused(bool paused)
    {
        if (paused == _paused) return;
        _paused = paused;
        if (paused) { _engine?.Pause(); _gif?.Stop(); }
        else { if (_engine is not null) { _engine.Play(); _engine.PlaybackRate = _settings.SpeedPercent / 100.0; } _gif?.Start(); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _gif?.Dispose();
        try { _engine?.Shutdown(); } catch (SharpGen.Runtime.SharpGenException) { }
        _engineEx?.Dispose(); _engine?.Dispose(); _image?.Dispose();
        _surface.Close(); _frame.DestroyHandle();
    }

    private sealed class Surface : NativeWindow
    {
        private readonly ScreenWindow _owner; private readonly Control _post = new();
        public Surface(ScreenWindow owner, nint parent, Size size)
        {
            _owner = owner; _ = _post.Handle;   // a window of this thread, to post to
            CreateHandle(new CreateParams { Parent = parent, Style = Native.WS_CHILD | Native.WS_VISIBLE, ExStyle = Native.WS_EX_NOACTIVATE, Width = size.Width, Height = size.Height });
        }
        public void Post(Action action) { try { if (_post.IsHandleCreated) _post.BeginInvoke(action); } catch (InvalidOperationException) { } }
        public void Invalidate() => Native.InvalidateRect(Handle, 0, false);
        public void Close() { _post.Dispose(); DestroyHandle(); }

        protected override void WndProc(ref Message m)
        {
            const int WM_PAINT = 0x000F, WM_ERASEBKGND = 0x0014;
            if (m.Msg == WM_ERASEBKGND) { m.Result = 1; return; }
            // A video presents into this window by itself; only pictures (and the black where there is none) are painted here.
            if (m.Msg == WM_PAINT && _owner._engine is null)
            {
                nint hdc = Native.BeginPaint(Handle, out var ps);
                // drawn off screen and put up at once: a GIF's next frame would otherwise show the black under it for a moment
                try { using var frame = BufferedGraphicsManager.Current.Allocate(hdc, new Rectangle(Point.Empty, _owner.Bounds.Size)); _owner.Paint(frame.Graphics); frame.Render(); }
                finally { Native.EndPaint(Handle, ref ps); }
                m.Result = 0; return;
            }
            base.WndProc(ref m);
        }
    }
}
