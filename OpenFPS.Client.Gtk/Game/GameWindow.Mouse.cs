using Gtk;
using OpenFPS.Client.Core.Input;

namespace OpenFPS.Client.Gtk.Game;

/// <summary>
/// Mouse look in the GTK game window: GTK's motion and button controllers feed the shared
/// <see cref="MouseLook"/>; the X display the pictures already opened grabs and warps the pointer.
/// </summary>
internal sealed partial class GameWindow
{
    private MouseLook _mouse = null!;
    private bool _mouseTracking;
    private double _mouseX, _mouseY, _mouseCentreX, _mouseCentreY;

    private void HookMouse(MouseLook mouse)
    {
        _mouse = mouse;
        mouse.PicturesRunning = false;
        mouse.CapturePointer = () =>
        {
            if (_graphics == null || !_graphics.GrabPointer()) return false;
            BeginMouseTracking();
            return true;
        };
        mouse.ReleasePointer = () =>
        {
            _mouseTracking = false;
            // Releases can come from the game loop (Escape, menus, pictures off) as well as the UI
            // thread; the display's X calls belong on the UI thread. A capture before this runs
            // leaves _mouseTracking true, so the late release must not ungrab the new one.
            GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT, () =>
            {
                if (!_mouseTracking) _graphics?.ReleasePointer();
                return false;
            });
        };
    }

    private void InstallMouseControllers()
    {
        var left = GestureClick.New();
        left.SetButton(1);
        // X refuses a pointer grab while the button that GTK's own implicit grab holds is down, so the
        // capturing click takes the mouse on its release; once captured, presses and releases pass through.
        left.OnPressed += (_, _) => { if (_mouse?.Captured == true) _mouse.LeftDown(); };
        left.OnReleased += (_, _) =>
        {
            if (_mouse == null) return;
            if (_mouse.Captured) { _mouse.LeftUp(); return; }
            if (_mouse.LeftDown()) _mouse.LeftUp();   // the capturing click is not a shot
        };
        _window!.AddController(left);

        var right = GestureClick.New();
        right.SetButton(3);
        right.OnPressed += (_, _) => _mouse?.RightDown();
        _window.AddController(right);

        var motion = EventControllerMotion.New();
        motion.SetPropagationPhase(PropagationPhase.Capture);
        motion.OnMotion += (_, e) => OnMouseMotion(e.X, e.Y);
        _window.AddController(motion);
    }

    /// <summary>Warp to the window's centre and expect the next coordinates from there.</summary>
    private void BeginMouseTracking()
    {
        if (_window == null) { _mouseTracking = false; return; }
        _mouseCentreX = _window.GetWidth() / 2.0;
        _mouseCentreY = _window.GetHeight() / 2.0;
        _mouseX = _mouseCentreX;
        _mouseY = _mouseCentreY;
        _mouseTracking = true;
        _graphics?.WarpPointerToCentre(_window);
    }

    private void OnMouseMotion(double x, double y)
    {
        if (!_mouseTracking || !_mouse.Captured) return;
        // GTK reports scaled pixels; the counts are the screen's own, so a scaled desktop loses no slow movement.
        int scale = Math.Max(1, _window!.GetScaleFactor());
        int dx = (int)Math.Round((x - _mouseX) * scale);
        int dy = (int)Math.Round((y - _mouseY) * scale);
        if (dx != 0 || dy != 0) _mouse.AddMotion(dx, dy);
        _mouseX = x;
        _mouseY = y;
        // Warping leaves a motion event at the centre, whose delta from the centre is zero.
        if (Math.Abs(x - _mouseCentreX) > 2.0 || Math.Abs(y - _mouseCentreY) > 2.0)
        {
            _graphics?.WarpPointerToCentre(_window!);
            _mouseX = _mouseCentreX;
            _mouseY = _mouseCentreY;
        }
    }
}
