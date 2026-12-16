using System.Runtime.InteropServices;
using OpenFPS.Graphics;

namespace OpenFPS.Client.Gtk.Game;

/// <summary>
/// The pictures inside the game window on X11 (docs/GRAPHICS.md section 4). Filament draws into an X window of
/// its own, a child of the game window's, sized to fill it. The child asks for no input, so every key and click
/// goes on to the game window as before and keyboard focus never moves: Orca reads the window as it did. GTK does
/// not know the child is there; it only covers what GTK would have drawn. On anything but X11 it says so and
/// draws nothing.
/// </summary>
internal sealed partial class GraphicsHost : IDisposable
{
    private readonly Renderer _renderer = new() { FrameCapOf = () => OpenFPS.Client.Core.Pictures.Fps };
    private IntPtr _display;
    private ulong _parentWindow;
    private ulong _child;
    private ulong _colormap;
    private int _width, _height;
    private uint _poll;
    private long _framesAtLog;
    private int _gc0, _gc1, _gc2;
    // The threads' time on the cores and waiting for them, beside each frame-rate line.
    private readonly OpenFPS.Native.Platform.ThreadCensus _census = new();
    private DateTime _lastLog = DateTime.UtcNow;

    /// <summary>Said if the pictures cannot start or stop on a fault.</summary>
    public event Action<string>? Failed
    {
        add => _renderer.Failed += value;
        remove => _renderer.Failed -= value;
    }

    /// <summary>The renderer drawing into the window, for the session to follow the player in.</summary>
    public Renderer Renderer => _renderer;

    /// <summary>The backend drawing, once started.</summary>
    public string Backend => _renderer.Backend;

    /// <summary>
    /// Starts drawing into a realized GTK window. Returns false, with the reason, if it cannot. On success the
    /// first scene is built by <paramref name="build"/> on the render thread.
    /// </summary>
    public bool Start(global::Gtk.Window window, Action<OpenFPS.Graphics.Scene> build, out string why, string? shot = null)
    {
        why = "";
        IntPtr surface = gtk_native_get_surface(window.Handle.DangerousGetHandle());
        if (surface == IntPtr.Zero || !IsX11(surface))
        {
            why = "Graphics need an X11 session for now; this one is not.";
            return false;
        }
        ulong parent = gdk_x11_surface_get_xid(surface);
        _parentWindow = parent;
        // GTK's own X connection: the pointer grab mouse look makes then belongs to the same X
        // client as GTK's motion and button events, so GTK keeps receiving them as usual.
        IntPtr gdkDisplay = gdk_surface_get_display(surface);
        _display = gdk_x11_display_get_xdisplay(gdkDisplay);
        if (_display == IntPtr.Zero) { why = "Graphics could not read the X display."; return false; }

        (_width, _height) = PixelSize(window);
        _child = CreateChild(parent);
        XMapWindow(_display, _child);
        XFlush(_display);

        _renderer.Post(build);
        if (shot != null) ShotLater(shot);
        // Readable, so F9 can save what the window shows (Renderer.Capture).
        OpenFPS.Graphics.Scene.FastGpu = OpenFPS.Client.Core.Pictures.FastGpu;
        if (!_renderer.Start(_child, (uint)_width, (uint)_height, OpenFPS.Client.Core.Pictures.RendererBackend, readable: true))
        {
            why = _renderer.Failure ?? "Graphics could not start.";
            Close();
            return false;
        }

        // GTK 4 has no size signal on a window that gir.core 0.6 exposes, so the size is read five times a second
        // on the UI thread; the child and the picture follow it.
        _poll = GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 200, () =>
        {
            if (_child == 0) return false;
            var (w, h) = PixelSize(window);
            // Hidden or minimised: nothing to draw into until it is shown again.
            _renderer.Paused = !window.GetMapped() || w < 2 || h < 2;
            if (_renderer.Paused) return true;
            if (w != _width || h != _height)
            {
                _width = w; _height = h;
                XResizeWindow(_display, _child, (uint)w, (uint)h);
                XFlush(_display);
                _renderer.Resize((uint)w, (uint)h);
            }
            LogRate();
            return true;
        });
        return true;
    }

    /// <summary>Frames a second over the last ten seconds, in the log: the stage-0 frame-time figure.</summary>
    private void LogRate()
    {
        double seconds = (DateTime.UtcNow - _lastLog).TotalSeconds;
        if (seconds < 10) return;
        long frames = Interlocked.Read(ref _renderer.Frames);
        var s = _renderer.TakeStats();
        int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
        double n = Math.Max(1, s.Frames);
        // Where a frame's time goes, mean ms: the posted commands and the per-frame hook, textures, beginFrame, render
        // and endFrame (the swap), the pacing sleep; and the worst gap, beginFrame, endFrame and commands. The frames
        // Filament refused while the GPU was still behind, and the GPU's own mean time, say when the card is the limit.
        Serilog.Log.Information(
            "Graphics: {Fps:F1} frames a second at {W}x{H} ({Backend}); a frame in ms: commands {Cmd:F1}, hook {Hook:F1}, textures {Pump:F1}, begin {Begin:F1}, "
            + "render {Render:F1}, end {End:F1}, sleep {Sleep:F1}; worst gap {Gap:F0}, begin {MaxBegin:F0}, end {MaxEnd:F0}, commands and hook {MaxWork:F0}; "
            + "{Slow} frames over 50 ms; {Refused} refused; GPU {Gpu:F1} mean; GC {G0}/{G1}/{G2}.",
            (frames - _framesAtLog) / seconds, _width, _height, _renderer.Backend, s.Commands / n, s.Every / n, s.Pump / n, s.Begin / n,
            s.Render / n, s.End / n, s.Sleep / n, s.MaxWall, s.MaxBegin, s.MaxEnd, s.MaxWork, s.Slow,
            s.Refused, s.Gpu / Math.Max(1, s.GpuFrames), gen0 - _gc0, gen1 - _gc1, gen2 - _gc2);
        // Whether the render thread and Filament's are slow in themselves or kept off the cores: off this thread, as
        // reading every thread's files takes milliseconds.
        Task.Run(() =>
        {
            string census = _census.Since(8, "Render", "FEngine::loop", "JobSystem::loop");
            if (census.Length > 0) Serilog.Log.Information("Graphics threads, in cores: {Census}", census);
            // What the pool's cores were spent on, by job name, so the next log says which job to cut.
            string jobs = OpenFPS.Native.Platform.WorkPool.Current.Census();
            if (jobs.Length > 0) Serilog.Log.Information("Work pool, in cores: {Jobs}", jobs);
        });
        _gc0 = gen0; _gc1 = gen1; _gc2 = gen2;
        _framesAtLog = frames;
        _lastLog = DateTime.UtcNow;
    }

    /// <summary>
    /// A picture of the window as Filament drew it, saved as a PNG two seconds after starting: how the pictures
    /// are checked without anyone looking at the screen (OPENFPS_GRAPHICS_SHOT).
    /// </summary>
    private void ShotLater(string path)
    {
        var due = DateTime.UtcNow.AddSeconds(2);
        bool taken = false;
        _renderer.Post(Wait);
        void Wait(OpenFPS.Graphics.Scene scene)
        {
            if (taken) return;
            if (DateTime.UtcNow < due) { _renderer.Post(Wait); return; }
            taken = true;
            byte[]? rgba = scene.Read(out string error);
            if (rgba == null) { Serilog.Log.Warning("Graphics: no picture of the window: {Why}", error); return; }
            Png.Save(path, rgba, (int)scene.Width, (int)scene.Height);
            Serilog.Log.Information("Graphics: picture of the window saved to {Path}.", path);
        }
    }

    /// <summary>Runs a command on the render thread before the next frame.</summary>
    public void Post(Action<OpenFPS.Graphics.Scene> command) => _renderer.Post(command);

    private static (int, int) PixelSize(global::Gtk.Window window)
    {
        int scale = Math.Max(1, window.GetScaleFactor());
        return (Math.Max(1, window.GetWidth() * scale), Math.Max(1, window.GetHeight() * scale));
    }

    private static bool IsX11(IntPtr surface)
    {
        try
        {
            IntPtr display = gdk_surface_get_display(surface);
            return g_type_check_instance_is_a(display, gdk_x11_display_get_type());
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { return false; }
    }

    /// <summary>
    /// The child the picture is drawn into, in the screen's default visual rather than the parent's. GTK 4 gives its
    /// window a 32-bit visual with alpha under a compositor; Mesa draws into a child of that depth, but NVIDIA's GLX,
    /// on its own or offloaded from another card, refuses it (GLXBadDrawable) and the window stays black (12-11).
    /// </summary>
    private ulong CreateChild(ulong parent)
    {
        int screen = XDefaultScreen(_display);
        IntPtr visual = XDefaultVisual(_display, screen);
        _colormap = XCreateColormap(_display, XRootWindow(_display, screen), visual, 0);
        var attributes = new XSetWindowAttributes { colormap = _colormap };
        return XCreateWindow(_display, parent, 0, 0, (uint)_width, (uint)_height, 0, XDefaultDepth(_display, screen),
                             InputOutput, visual, CWBackPixel | CWBorderPixel | CWColormap, ref attributes);
    }

    private void Close()
    {
        if (_poll != 0) { GLib.Functions.SourceRemove(_poll); _poll = 0; }
        if (_child != 0) { XDestroyWindow(_display, _child); _child = 0; }
        if (_colormap != 0) { XFreeColormap(_display, _colormap); _colormap = 0; }
        // The display belongs to GTK; only forget it.
        _display = IntPtr.Zero;
    }

    /// <summary>Stops drawing, then takes the child window away. Call on the UI thread.</summary>
    public void Dispose()
    {
        ReleasePointer();
        _renderer.Dispose();
        Close();
    }

    private const string Gtk = "libgtk-4.so.1", X11 = "libX11.so.6";

    [DllImport(Gtk)] private static extern IntPtr gtk_native_get_surface(IntPtr native);
    [DllImport(Gtk)] private static extern IntPtr gdk_surface_get_display(IntPtr surface);
    [DllImport(Gtk)] private static extern IntPtr gdk_x11_display_get_xdisplay(IntPtr display);
    [DllImport(Gtk)] private static extern ulong gdk_x11_surface_get_xid(IntPtr surface);
    [DllImport(Gtk)] private static extern IntPtr gdk_x11_display_get_type();
    [DllImport("libgobject-2.0.so.0")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool g_type_check_instance_is_a(IntPtr instance, IntPtr type);

    [DllImport(X11)]
    private static extern ulong XCreateWindow(IntPtr display, ulong parent, int x, int y, uint width, uint height,
                                              uint borderWidth, int depth, uint windowClass, IntPtr visual,
                                              ulong valueMask, ref XSetWindowAttributes attributes);
    [DllImport(X11)] private static extern int XDefaultScreen(IntPtr display);
    [DllImport(X11)] private static extern IntPtr XDefaultVisual(IntPtr display, int screen);
    [DllImport(X11)] private static extern int XDefaultDepth(IntPtr display, int screen);
    [DllImport(X11)] private static extern ulong XRootWindow(IntPtr display, int screen);
    [DllImport(X11)] private static extern ulong XCreateColormap(IntPtr display, ulong window, IntPtr visual, int alloc);
    [DllImport(X11)] private static extern int XFreeColormap(IntPtr display, ulong colormap);
    [DllImport(X11)] private static extern int XMapWindow(IntPtr display, ulong window);
    [DllImport(X11)] private static extern int XResizeWindow(IntPtr display, ulong window, uint width, uint height);
    [DllImport(X11)] private static extern int XDestroyWindow(IntPtr display, ulong window);
    [DllImport(X11)] private static extern int XFlush(IntPtr display);

    private const uint InputOutput = 1;
    private const ulong CWBackPixel = 1 << 1, CWBorderPixel = 1 << 3, CWColormap = 1 << 13;

    /// <summary>Xlib's XSetWindowAttributes on 64-bit Linux, field for field; only the colormap is set.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct XSetWindowAttributes
    {
        public ulong background_pixmap, background_pixel, border_pixmap, border_pixel;
        public int bit_gravity, win_gravity, backing_store;
        public ulong backing_planes, backing_pixel;
        public int save_under;
        public long event_mask, do_not_propagate_mask;
        public int override_redirect;
        public ulong colormap, cursor;
    }
}
