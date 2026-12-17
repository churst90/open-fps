using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;

namespace OpenFPS.Client.Core;

/// <summary>One graphics adapter as the platform reported it: vendor and PCI class (0 where the platform gives
/// neither), dedicated video memory in bytes, whether it is a software or remote adapter, and its name for the log.</summary>
public readonly record struct GraphicsCard(string Name, int Vendor, uint PciClass, ulong DedicatedBytes, bool Software = false);

/// <summary>
/// Finds whether the machine has a discrete graphics card (docs/GRAPHICS.md section 4): Linux reads the DRM devices
/// under /sys/class/drm/card*/device, Windows reads DXGI's adapter list, and the choice is a pure function of the
/// cards read. No graphics library is loaded and no renderer started.
/// </summary>
public static class GraphicsCards
{
    public const int NvidiaVendor = 0x10DE, AmdVendor = 0x1002, IntelVendor = 0x8086;

    /// <summary>The PCI class of a display controller other than VGA, XGA or 3D: an integrated APU (the Radeon 890M)
    /// enumerates so, and no discrete card does (PCI class codes: base 03, subclass 80).</summary>
    public const uint DisplayControllerOther = 0x038000;

    /// <summary>Dedicated memory at or above which an AMD or Intel card is discrete: the Radeon 890M's APU carve-out
    /// is 512 MiB and Intel integrated reports none, while discrete cards report their board memory.</summary>
    public const ulong DiscreteMemoryBytes = 1UL << 30;

    /// <summary>The PCI base class for display controllers (03xx and 0380xx both sit in it).</summary>
    public const uint DisplayBaseClass = 0x03;

    /// <summary>Tests give a made-up machine's cards here; null reads this machine.</summary>
    internal static Func<IReadOnlyList<GraphicsCard>>? ReadOverride;

    /// <summary>Whether the card's PCI class is a display controller: true when the platform gives no class.</summary>
    public static bool IsDisplayController(in GraphicsCard card)
        => card.PciClass == 0 || (card.PciClass >> 16) == DisplayBaseClass;

    /// <summary>
    /// Whether one card is a discrete graphics card. NVIDIA's PCI cards are discrete and expose no dedicated-memory
    /// file on Linux; AMD and Intel are discrete when their own memory reaches <see cref="DiscreteMemoryBytes"/>.
    /// Integrated APUs that enumerate as display controllers (0x0380xx) are never discrete.
    /// </summary>
    public static bool IsDiscrete(in GraphicsCard card)
    {
        if (card.Software || !IsDisplayController(card)) return false;
        if ((card.PciClass >> 8) == 0x0380) return false;
        if (card.Vendor == NvidiaVendor) return true;
        if (card.Vendor is AmdVendor or IntelVendor) return card.DedicatedBytes >= DiscreteMemoryBytes;
        return false;
    }

    private static List<GraphicsCard> Hardware(IReadOnlyList<GraphicsCard> cards)
    {
        var found = new List<GraphicsCard>(cards.Count);
        foreach (var card in cards)
            if (!card.Software && IsDisplayController(card)) found.Add(card);
        return found;
    }

    /// <summary>
    /// The backend Auto picks for a machine's cards: Vulkan on a discrete card, OpenGL on integrated graphics only,
    /// and Vulkan when no hardware card is found, which is the unknown case (today's default). Software adapters
    /// are left out, so a machine showing only the Basic Render Driver is that unknown case too.
    /// </summary>
    public static string Decide(IReadOnlyList<GraphicsCard> cards)
    {
        var hardware = Hardware(cards);
        if (hardware.Count == 0) return Pictures.Vulkan;
        foreach (var card in hardware)
            if (IsDiscrete(card)) return Pictures.Vulkan;
        return Pictures.OpenGL;
    }

    /// <summary>What Auto resolved to, in plain words for /graphics and the log.</summary>
    public static string Explain(IReadOnlyList<GraphicsCard> cards)
    {
        var hardware = Hardware(cards);
        if (hardware.Count == 0) return "Vulkan, the default when no graphics card is found";
        foreach (var card in hardware)
            if (IsDiscrete(card)) return "Vulkan on the discrete card";
        return "OpenGL on the integrated graphics";
    }

    /// <summary>The cards read, for the log's one line.</summary>
    public static string Summarize(IReadOnlyList<GraphicsCard> cards)
    {
        if (cards.Count == 0) return "none found";
        var parts = new List<string>(cards.Count);
        foreach (var card in cards)
        {
            string kind = card.Software ? "software"
                : !IsDisplayController(card) ? "not a display controller"
                : IsDiscrete(card) ? "discrete" : "integrated";
            string cls = card.PciClass != 0 ? $", class 0x{card.PciClass:X6}" : "";
            string mem = card.DedicatedBytes > 0 ? $", dedicated {card.DedicatedBytes / (1024UL * 1024UL)} MiB" : "";
            parts.Add($"{card.Name}: vendor 0x{card.Vendor:X4}{cls}{mem}, {kind}");
        }
        return string.Join("; ", parts);
    }

    /// <summary>Reads this machine's graphics cards. Any failure is logged and reads as no cards, which Auto
    /// resolves to Vulkan.</summary>
    public static IReadOnlyList<GraphicsCard> Read()
    {
        if (ReadOverride is { } read) return read();
        try
        {
            if (OperatingSystem.IsLinux()) return ReadLinux();
            if (OperatingSystem.IsWindows()) return ReadWindows();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or DllNotFoundException)
        {
            Serilog.Log.Warning("Graphics cards could not be read ({Error}); Auto uses Vulkan.", ex.Message);
        }
        return Array.Empty<GraphicsCard>();
    }

    private static IReadOnlyList<GraphicsCard> ReadLinux()
    {
        var cards = new List<GraphicsCard>();
        const string drm = "/sys/class/drm";
        if (!Directory.Exists(drm)) return cards;
        foreach (var dir in Directory.EnumerateDirectories(drm).OrderBy(d => d, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(dir);
            if (name.Length <= 4 || !name.StartsWith("card", StringComparison.Ordinal)) continue;
            bool digits = true;
            for (int i = 4; i < name.Length; i++) if (name[i] < '0' || name[i] > '9') { digits = false; break; }
            if (!digits) continue;
            string device = Path.Combine(dir, "device");
            if (!Directory.Exists(device)) continue;
            // Virtual DRM devices (vkms, simpledrm) have no PCI vendor or class; they are not a graphics card to choose.
            if (ReadHex(Path.Combine(device, "vendor")) is not { } vendor) continue;
            if (ReadHexU(Path.Combine(device, "class")) is not { } pciClass) continue;
            // amdgpu reports its VRAM in mem_info_vram_total (the APU's carve-out is small, a discrete card's is its
            // board memory); Intel's discrete driver reports local memory in lmem_total_bytes.
            ulong dedicated = ReadUlong(Path.Combine(device, "mem_info_vram_total"))
                              ?? ReadUlong(Path.Combine(device, "lmem_total_bytes")) ?? 0;
            cards.Add(new GraphicsCard(name, vendor, pciClass, dedicated));
        }
        return cards;
    }

    private static int? ReadHex(string path)
    {
        if (ReadText(path) is not { } text) return null;
        return int.TryParse(StripHex(text), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value) ? value : null;
    }

    private static uint? ReadHexU(string path)
    {
        if (ReadText(path) is not { } text) return null;
        return uint.TryParse(StripHex(text), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value) ? value : null;
    }

    private static ulong? ReadUlong(string path)
    {
        if (ReadText(path) is not { } text) return null;
        return ulong.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong value) ? value : null;
    }

    private static string StripHex(string text)
    {
        text = text.Trim();
        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
    }

    private static string? ReadText(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { return null; }
    }

    // DXGI_ADAPTER_DESC1: the description is 128 UTF-16 characters, then the IDs, the three memory sizes (SIZE_T)
    // and the flags; DXGI_ADAPTER_FLAG_SOFTWARE (2) and _REMOTE (1) mark adapters that are not local hardware.
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct DxgiAdapterDesc1
    {
        public fixed char Description[128];
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    private static readonly Guid IIdDxgiFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

    private static unsafe IReadOnlyList<GraphicsCard> ReadWindows()
    {
        var cards = new List<GraphicsCard>();
        Guid iid = IIdDxgiFactory1;
        if (CreateDXGIFactory1(ref iid, out IntPtr factory) != 0 || factory == IntPtr.Zero) return cards;
        try
        {
            // IDXGIFactory1::EnumAdapters1 is vtable slot 12 (IUnknown 3, IDXGIObject 4, IDXGIFactory 5).
            IntPtr* vtbl = *(IntPtr**)factory;
            var enumAdapters1 = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)vtbl[12];
            for (uint index = 0; ; index++)
            {
                IntPtr adapter = IntPtr.Zero;
                if (enumAdapters1(factory, index, &adapter) != 0 || adapter == IntPtr.Zero) break;
                try
                {
                    // IDXGIAdapter1::GetDesc1 is vtable slot 10 (IUnknown 3, IDXGIObject 4, IDXGIAdapter 3).
                    IntPtr* avtbl = *(IntPtr**)adapter;
                    var getDesc1 = (delegate* unmanaged[Stdcall]<IntPtr, DxgiAdapterDesc1*, int>)avtbl[10];
                    DxgiAdapterDesc1 desc = default;
                    if (getDesc1(adapter, &desc) != 0) continue;
                    string name = Marshal.PtrToStringUni((IntPtr)desc.Description) ?? "";
                    bool software = (desc.Flags & 3u) != 0;
                    cards.Add(new GraphicsCard(name, (int)desc.VendorId, 0, (ulong)desc.DedicatedVideoMemory, software));
                }
                finally
                {
                    IntPtr* avtbl = *(IntPtr**)adapter;
                    ((delegate* unmanaged[Stdcall]<IntPtr, uint>)avtbl[2])(adapter);
                }
            }
        }
        finally
        {
            IntPtr* vtbl = *(IntPtr**)factory;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[2])(factory);
        }
        return cards;
    }
}
