using OpenFPS.Client.Core;
using OpenFPS.Graphics;

namespace OpenFPS.Client.UI;

/// <summary>
/// The pictures in the game window (docs/GRAPHICS.md section 4). Filament draws into a pane that fills the window
/// and takes neither focus nor clicks, so every key still reaches the form and NVDA reads it as before.
/// </summary>
public sealed partial class MainWindow
{
    private ClientGraphicsSystem? _pictures;
    private View? _view;
    private Renderer? _renderer;
    private bool _fullScreen;
    private FormWindowState _windowedState = FormWindowState.Normal;

    /// <summary>A pane Filament draws into: no focus, no clicks, and nothing painted by Windows Forms over it.</summary>
    private sealed class View : Control
    {
        public View()
        {
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            TabStop = false;
            Dock = DockStyle.Fill;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "The world, drawn";
        }

        private const int WM_NCHITTEST = 0x0084, HTTRANSPARENT = -1;

        // Clicks go through to the form, which keeps focus.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST) { m.Result = HTTRANSPARENT; return; }
            base.WndProc(ref m);
        }
    }

    /// <summary>The session's pictures, which this window draws when they are on.</summary>
    public void SetGraphics(ClientGraphicsSystem pictures)
    {
        _pictures = pictures;
        VisibleChanged += (_, _) => { if (Visible) ApplyGraphics(); else StopGraphics(); };
        Resize += (_, _) => FollowSize();
        FormClosing += (_, _) => StopGraphics();
    }

    /// <summary>
    /// Brings the window into line with the settings (<see cref="Pictures"/>): full screen or not, and the world
    /// drawn in it or not. On the UI thread.
    /// </summary>
    public void ApplyGraphics()
    {
        if (_pictures == null || IsDisposed) return;
        if (Pictures.FullScreen != _fullScreen)
        {
            _fullScreen = Pictures.FullScreen;
            if (_fullScreen)
            {
                _windowedState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState;
                // Normal first: a window already maximised with a border keeps its border's size otherwise.
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                WindowState = _windowedState;
            }
        }
        if (!Pictures.Wanted) StopGraphics();
        else if (_renderer == null && Visible && IsHandleCreated) StartGraphics();
    }

    private void StartGraphics()
    {
        var view = new View();
        Controls.Add(view);
        view.BringToFront();
        var renderer = new Renderer { FrameCapOf = () => Pictures.Fps };
        renderer.Failed += why => BeginInvoke(new Action(() => { if (_renderer == renderer) GraphicsFailed(why); }));
        renderer.Post(ClientGraphicsSystem.Build);
        var (w, h) = PixelSize(view);
        // Readable, so F9 can save what the window shows (Renderer.Capture).
        OpenFPS.Graphics.Scene.FastGpu = Pictures.FastGpu;
        if (!renderer.Start((ulong)view.Handle.ToInt64(), w, h, Pictures.RendererBackend, readable: true))
        {
            string why = renderer.Failure ?? "Graphics could not start.";
            renderer.Dispose();
            Controls.Remove(view);
            view.Dispose();
            GraphicsFailed(why);
            return;
        }
        Serilog.Log.Information("Graphics: drawing with {Backend}.", renderer.Backend);
        if (renderer.FellBack is { } fellBack)
        {
            Serilog.Log.Warning("Graphics: {FellBack} {Because}", fellBack, renderer.FellBackBecause);
            _speech.Speak(fellBack, false);
        }
        _view = view;
        _renderer = renderer;
        _pictures!.Attach(renderer);
        if (RegisterRawMouse()) _mouse.PicturesRunning = true;
    }

    /// <summary>The picture follows the window's size; minimised, nothing is drawn.</summary>
    private void FollowSize()
    {
        if (_renderer == null || _view == null) return;
        _renderer.Paused = WindowState == FormWindowState.Minimized || _view.Width < 2 || _view.Height < 2;
        if (_renderer.Paused) return;
        var (w, h) = PixelSize(_view);
        _renderer.Resize(w, h);
    }

    private static (uint, uint) PixelSize(Control view) => ((uint)Math.Max(1, view.Width), (uint)Math.Max(1, view.Height));

    private void GraphicsFailed(string why)
    {
        Serilog.Log.Warning("Graphics: {Why}", why);
        Pictures.Failed = why;
        StopGraphics();
        _speech.Speak($"{why} Graphics are off until you turn them on again.", false);
    }

    /// <summary>Stops the pictures and frees Filament before the window hides or closes: left running at exit,
    /// its last cleanup crashed the process on Linux (12-07).</summary>
    private void StopGraphics()
    {
        _mouse?.Release();
        UnregisterRawMouse();
        if (_mouse != null) _mouse.PicturesRunning = false;
        _pictures?.Detach();
        _renderer?.Dispose();
        _renderer = null;
        if (_view != null)
        {
            Controls.Remove(_view);
            _view.Dispose();
            _view = null;
        }
    }
}
