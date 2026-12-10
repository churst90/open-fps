namespace OpenFPS.Sound;

/// <summary>
/// A vehicle's horn, siren and lamps as one number on the wire (EntityState.Signals). Bit 0 the horn is held, bit 1 the siren is switched on, bits 2-4 its tone (a <see cref="SirenMode"/>),
/// bit 5 the brakes are on (the stop lamps), bit 6 it is in reverse (the reversing lamps), bit 7 the switches are a driver's, bits 8 and 9 the
/// left and right direction indicators are switched on. A vehicle somebody can drive always carries bit 7, so its siren
/// follows its switch whether or not anybody is in it now; traffic never does, and its siren is read
/// off what it is doing (<see cref="SirenController"/>).
/// </summary>
public static class VehicleSignalBits
{
    public const byte Horn = 1, SirenOn = 2, Brake = 32, Reverse = 64, Manual = 128;
    public const ushort IndicateLeft = 256, IndicateRight = 512;
    private const int ModeShift = 2;
    private const byte ModeMask = 7 << ModeShift;

    public static byte Encode(bool manual, bool horn, bool sirenOn, SirenMode tone)
    {
        int b = (manual ? Manual : 0) | (horn ? Horn : 0) | (sirenOn ? SirenOn : 0);
        b |= ((int)tone << ModeShift) & ModeMask;
        return (byte)b;
    }

    public static bool IsManual(ushort b) => (b & Manual) != 0;
    public static bool HornHeld(ushort b) => (b & Horn) != 0;
    public static bool Braking(ushort b) => (b & Brake) != 0;
    public static bool Reversing(ushort b) => (b & Reverse) != 0;

    /// <summary>The lamp bits alone, to be added to whatever the horn and siren say.</summary>
    public static byte Lamps(bool braking, bool reversing) => (byte)((braking ? Brake : 0) | (reversing ? Reverse : 0));

    /// <summary>The indicator bits for a switch at <paramref name="side"/>: -1 left, +1 right, 0 neither.</summary>
    public static ushort Indicator(int side) => side < 0 ? IndicateLeft : side > 0 ? IndicateRight : (ushort)0;

    /// <summary>Which indicator is switched on: -1 left, +1 right, 0 neither.</summary>
    public static int Indicating(ushort b) => (b & IndicateLeft) != 0 ? -1 : (b & IndicateRight) != 0 ? 1 : 0;

    /// <summary>What the siren is playing: its tone while it is switched on, else Off.</summary>
    public static SirenMode Siren(ushort b)
        => (b & SirenOn) == 0 ? SirenMode.Off : (SirenMode)((b & ModeMask) >> ModeShift);
}
