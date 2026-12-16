using System.Runtime.InteropServices;

namespace OpenFPS.Client.Gtk.Game;

/// <summary>
/// The pointer grab for mouse look on X11. GTK 4 has no pointer lock, so the X display
/// <see cref="GraphicsHost"/> already opened grabs the pointer on the game window with a transparent
/// cursor and confines it there; GTK keeps receiving the motion and buttons as before (owner_events),
/// so keyboard focus and Orca do not move. The shell warps the pointer back to the centre after each
/// motion event, so motion never runs out at the window's edge.
/// </summary>
internal sealed partial class GraphicsHost
{
    private const int GrabModeAsync = 1;
    private const int GrabSuccess = 0;

    private ulong _pointerCursor;
    private bool _pointerGrabbed;

    /// <summary>Grabs the pointer on the game window with a blank cursor; false if X refuses.</summary>
    internal bool GrabPointer()
    {
        if (_display == IntPtr.Zero || _parentWindow == 0) return false;
        if (_pointerGrabbed) return true;

        ulong root = XRootWindow(_display, XDefaultScreen(_display));
        ulong bitmap = XCreateBitmapFromData(_display, root, new byte[] { 0 }, 1, 1);
        if (bitmap == 0) return false;
        var color = new XColor();
        ulong cursor = XCreatePixmapCursor(_display, bitmap, bitmap, ref color, ref color, 0, 0);
        XFreePixmap(_display, bitmap);
        if (cursor == 0) return false;

        // Same X client as GTK's own connection, so owner_events reports motion and buttons to GTK
        // as usual; an empty mask here keeps this grab's fallback delivery out of the way. The
        // confine_to window keeps the pointer in the game window, and the blank cursor hides it.
        int status = XGrabPointer(_display, _parentWindow, true, 0, GrabModeAsync, GrabModeAsync,
                                  _parentWindow, cursor, 0);
        if (status != GrabSuccess)
        {
            Serilog.Log.Warning("Mouse look: X refused the pointer grab (status {Status}).", status);
            XFreeCursor(_display, cursor);
            return false;
        }
        _pointerCursor = cursor;
        _pointerGrabbed = true;
        XFlush(_display);
        return true;
    }

    /// <summary>Lets go of the pointer and frees the blank cursor, restoring the window's own cursor.</summary>
    internal void ReleasePointer()
    {
        if (_display == IntPtr.Zero) return;
        if (_pointerGrabbed)
        {
            XUngrabPointer(_display, 0);
            _pointerGrabbed = false;
            XFlush(_display);
        }
        if (_pointerCursor != 0)
        {
            XFreeCursor(_display, _pointerCursor);
            _pointerCursor = 0;
        }
    }

    /// <summary>Puts the pointer at the window's centre in pixels, ready for the next motion.</summary>
    internal void WarpPointerToCentre(global::Gtk.Window window)
    {
        if (_display == IntPtr.Zero || _parentWindow == 0) return;
        var (w, h) = PixelSize(window);
        XWarpPointer(_display, 0, _parentWindow, 0, 0, 0, 0, w / 2, h / 2);
        XFlush(_display);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XColor
    {
        public ulong pixel;
        public ushort red, green, blue;
        public byte flags, pad;
    }

    [DllImport(X11)]
    private static extern ulong XCreateBitmapFromData(IntPtr display, ulong drawable, byte[] data, uint width, uint height);
    [DllImport(X11)]
    private static extern ulong XCreatePixmapCursor(IntPtr display, ulong source, ulong mask, ref XColor foreground,
                                                     ref XColor background, uint x, uint y);
    [DllImport(X11)]
    private static extern int XFreePixmap(IntPtr display, ulong pixmap);
    [DllImport(X11)]
    private static extern int XFreeCursor(IntPtr display, ulong cursor);
    [DllImport(X11)]
    private static extern int XGrabPointer(IntPtr display, ulong grabWindow, [MarshalAs(UnmanagedType.Bool)] bool ownerEvents,
                                            uint eventMask, int pointerMode, int keyboardMode, ulong confineTo,
                                            ulong cursor, ulong time);
    [DllImport(X11)]
    private static extern int XUngrabPointer(IntPtr display, ulong time);
    [DllImport(X11)]
    private static extern int XWarpPointer(IntPtr display, ulong srcW, ulong destW, int srcX, int srcY,
                                             uint srcWidth, uint srcHeight, int destX, int destY);
}
