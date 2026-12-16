using System.Runtime.InteropServices;
using OpenFPS.Client.Core.Input;

namespace OpenFPS.Client.UI;

/// <summary>
/// Mouse look in the WinForms game window: Raw Input delivers relative counts and the mouse's
/// button transitions (the form's child label and graphics view receive clicks, so the form's
/// window messages do not see them), and <see cref="Cursor.Clip"/> keeps the hidden pointer inside
/// the window while <see cref="MouseLook"/> is captured. Nothing is registered while the pictures
/// are not running.
/// </summary>
public sealed partial class MainWindow
{
    private const int WM_INPUT = 0x00FF;
    private const uint RID_INPUT = 0x10000003;
    private const uint RIDEV_REMOVE = 0x00000001;
    private const uint RIM_TYPEMOUSE = 0;
    private const ushort MOUSE_MOVE_ABSOLUTE = 0x0001;
    private const uint RI_MOUSE_LEFT_BUTTON_DOWN = 0x0001, RI_MOUSE_LEFT_BUTTON_UP = 0x0002;
    private const uint RI_MOUSE_RIGHT_BUTTON_DOWN = 0x0004;

    private MouseLook _mouse = null!;
    private bool _rawMouseRegistered;
    private bool _pointerClipped, _pointerHidden;
    private int _pointerReleaseGeneration;
    private IntPtr _rawBuffer;
    private static readonly int RawInputHeaderSize = Marshal.SizeOf<RAWINPUTHEADER>();

    private void HookMouse(MouseLook mouse)
    {
        _mouse = mouse;
        _rawBuffer = Marshal.AllocHGlobal(128);
        mouse.CapturePointer = () =>
        {
            if (IsDisposed || !IsHandleCreated || !_rawMouseRegistered) return false;
            if (!InvokeRequired) return CapturePointerOnUi();
            try { return (bool)Invoke(new Func<bool>(CapturePointerOnUi)); }
            catch (InvalidOperationException) { return false; }
        };
        mouse.ReleasePointer = ReleasePointer;
        HandleDestroyed += (_, _) =>
        {
            Interlocked.Increment(ref _pointerReleaseGeneration);
            ReleasePointerOnUi();
            UnregisterRawMouse();
        };
        Disposed += (_, _) =>
        {
            if (_rawBuffer != IntPtr.Zero) { Marshal.FreeHGlobal(_rawBuffer); _rawBuffer = IntPtr.Zero; }
        };
    }

    private void OnMouseMessage(ref Message m)
    {
        if (m.Msg != WM_INPUT || !_rawMouseRegistered || _rawBuffer == IntPtr.Zero) return;
        uint size = 128;
        uint got = GetRawInputData(m.LParam, RID_INPUT, _rawBuffer, ref size, (uint)RawInputHeaderSize);
        if (got == uint.MaxValue || size < (uint)(RawInputHeaderSize + 24)) return;
        // Only the mouse: RIM_TYPEMOUSE at the header's start.
        if (Marshal.ReadInt32(_rawBuffer, 0) != RIM_TYPEMOUSE) return;
        IntPtr mouse = IntPtr.Add(_rawBuffer, RawInputHeaderSize);
        // RAWMOUSE on Windows: usFlags at 0, the union's low word (usButtonFlags) at 4, lLastX at 12,
        // lLastY at 16; in x64 the 2-byte flags are followed by 2 bytes padding before the union.
        ushort flags = (ushort)Marshal.ReadInt16(mouse, 0);
        uint buttonFlags = (uint)Marshal.ReadInt16(mouse, 4);
        int dx = Marshal.ReadInt32(mouse, 12);
        int dy = Marshal.ReadInt32(mouse, 16);

        // Absolute pointing devices (tablets, remote desktops) do not give counts; ignore their motion.
        if ((flags & MOUSE_MOVE_ABSOLUTE) == 0) _mouse.AddMotion(dx, dy);
        if ((buttonFlags & RI_MOUSE_LEFT_BUTTON_DOWN) != 0)
        {
            // Only a click in the live game window may capture; a click on a dialog does nothing.
            if (_mouse.Captured || (_active && !_modalOpen)) _mouse.LeftDown();
        }
        if ((buttonFlags & RI_MOUSE_LEFT_BUTTON_UP) != 0) _mouse.LeftUp();
        if ((buttonFlags & RI_MOUSE_RIGHT_BUTTON_DOWN) != 0) _mouse.RightDown();
    }

    private bool CapturePointerOnUi()
    {
        if (!_rawMouseRegistered || IsDisposed || !IsHandleCreated || !Visible) return false;
        var bounds = RectangleToScreen(ClientRectangle);
        if (bounds.Width < 2 || bounds.Height < 2) return false;
        Interlocked.Increment(ref _pointerReleaseGeneration);
        Cursor.Clip = bounds;
        _pointerClipped = true;
        Cursor.Position = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        if (!_pointerHidden) { Cursor.Hide(); _pointerHidden = true; }
        return true;
    }

    private void ReleasePointer()
    {
        int generation = Interlocked.Increment(ref _pointerReleaseGeneration);
        if (IsDisposed || !IsHandleCreated) return;
        if (!InvokeRequired) { ReleasePointerOnUi(); return; }
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (generation == _pointerReleaseGeneration) ReleasePointerOnUi();
            }));
        }
        catch (InvalidOperationException) { /* the window closed */ }
    }

    private void ReleasePointerOnUi()
    {
        if (_pointerHidden) { Cursor.Show(); _pointerHidden = false; }
        if (_pointerClipped) { Cursor.Clip = Rectangle.Empty; _pointerClipped = false; }
    }

    /// <summary>Registers the mouse for raw input on this window; false if Windows refuses.</summary>
    private bool RegisterRawMouse()
    {
        if (_rawMouseRegistered || !IsHandleCreated) return _rawMouseRegistered;
        var devices = new[] { new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = 0, hwndTarget = Handle } };
        _rawMouseRegistered = RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        if (!_rawMouseRegistered)
            Serilog.Log.Warning("Mouse look: raw mouse input could not be registered; the mouse cannot capture.");
        return _rawMouseRegistered;
    }

    private void UnregisterRawMouse()
    {
        if (!_rawMouseRegistered) return;
        _rawMouseRegistered = false;
        var devices = new[] { new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_REMOVE, hwndTarget = IntPtr.Zero } };
        RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort usUsagePage, usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER
    {
        public uint dwType, dwSize;
        public IntPtr hDevice, wParam;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize,
                                               uint cbSizeHeader);
}
