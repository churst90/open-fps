namespace OpenFPS.Audio.Core;

/// <summary>
/// The engines' detail levers that live outside MixSettings: that file names the engine tables' folder
/// (OpenFPS.Sound.csproj, EngineModelSource), and a lever that only chooses when a table is read must not record
/// every table again.
/// </summary>
public sealed class EngineDetailLevers
{
    /// <summary>Whether an engine whose treble reaches the ear under the threshold of hearing runs at reduced detail
    /// however quiet everything else is (FmodAudioProvider.TrebleUnheard): reduced detail takes away the top above
    /// about 10 kHz, and there it is not heard. OPENFPS_ENGINE_QUIET=0 and `/enginedetail quiet off` leave only the
    /// rank against the loudest, for an A/B. Off unless asked for, as the game's levers are (FromEnvironment). Read by
    /// the game thread each update.</summary>
    public bool QuietReduced
    {
        get => Volatile.Read(ref _quiet) != 0;
        set => Volatile.Write(ref _quiet, value ? 1 : 0);
    }
    private int _quiet;

    /// <summary>The shipped levers, unless the run's environment chose otherwise (OPENFPS_ENGINE_QUIET=0).</summary>
    public static EngineDetailLevers FromEnvironment()
        => new() { QuietReduced = System.Environment.GetEnvironmentVariable("OPENFPS_ENGINE_QUIET") != "0" };
}
