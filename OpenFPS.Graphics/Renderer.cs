using System.Collections.Concurrent;
using F = OpenFPS.Native.Filament.Filament;

namespace OpenFPS.Graphics;

/// <summary>
/// Filament on a thread of its own (docs/GRAPHICS.md section 4). Filament takes every call from the thread that
/// made it, so other threads post commands and the render thread runs them before each frame. It runs below normal
/// priority: a dropped frame is allowed, a stalled mixer is not. A failure stops the thread and is reported once
/// through <see cref="Failed"/>, in a sentence fit to be spoken; it never throws into the caller.
/// </summary>
public sealed class Renderer : IDisposable
{
    private readonly ConcurrentQueue<Action<Scene>> _commands = new();
    private readonly ManualResetEventSlim _started = new();
    private Thread? _thread;
    private volatile bool _stop, _paused;
    private uint _width, _height;

    /// <summary>Said once if the renderer cannot start or stops on a fault: why, in words.</summary>
    public event Action<string>? Failed;

    /// <summary>Why it could not start or stopped, once it has, or null.</summary>
    public string? Failure { get; private set; }

    /// <summary>The backends <see cref="Start"/> can be asked for; either falls back to the other if it cannot start.</summary>
    public const int Vulkan = F.BackendVulkan, OpenGL = F.BackendOpenGL;

    /// <summary>The backend Filament chose, once started ("Vulkan", "OpenGL").</summary>
    public string Backend { get; private set; } = "";

    /// <summary>When the backend asked for could not start and the other one did, a sentence fit to be spoken that
    /// says so; otherwise null. <see cref="FellBackBecause"/> says why, for the log.</summary>
    public string? FellBack { get; private set; }

    /// <summary>The asked-for backend's own failure, when <see cref="FellBack"/> is set.</summary>
    public string? FellBackBecause { get; private set; }

    /// <summary>Whether the render thread is drawing.</summary>
    public bool Running { get; private set; }

    /// <summary>
    /// Whether drawing waits: while the window is hidden, minimised or has no size. Filament drawing into a window
    /// that is not shown rebuilds its swap chain every frame until the graphics memory runs out. Commands still run.
    /// </summary>
    public bool Paused { get => _paused; set => _paused = value; }

    /// <summary>
    /// Run on the render thread before every frame, after the commands: what changes every frame (the camera)
    /// is read here from what the game last published, instead of queued once a tick and piled up while paused.
    /// </summary>
    public Action<Scene>? EveryFrame { get; set; }

    /// <summary>Frames drawn since it started. Diagnostic.</summary>
    public long Frames;

    /// <summary>
    /// Where the render thread's time went since the last call, for the log's ten-second line, then starts counting again:
    /// one line, no per-frame logging. Sums are milliseconds over <see cref="FrameStats.Frames"/>; the maxima are the worst
    /// single frame. Called from another thread than the render thread's; what it reads is taken under a lock the render
    /// thread holds for a few additions a frame.
    /// </summary>
    public FrameStats TakeStats()
    {
        lock (_statsLock) { var s = _stats; _stats = default; return s; }
    }

    /// <summary>Where the lab collects every interval between frames, ms, to find their median and tail. Null in the game.</summary>
    public List<float>? Intervals { get; set; }

    private readonly double[] _timing = new double[6];
    private readonly object _statsLock = new();
    private FrameStats _stats;

    private void Count(double commands, double every, double pump, double begin, double render, double end, double sleep, double wall, double gpu)
    {
        lock (_statsLock)
        {
            _stats.Frames++;
            _stats.Commands += commands; _stats.Every += every; _stats.Pump += pump; _stats.Begin += begin;
            _stats.Render += render; _stats.End += end; _stats.Sleep += sleep;
            Intervals?.Add((float)wall);
            if (wall > _stats.MaxWall) _stats.MaxWall = wall;
            if (wall > 50) _stats.Slow++;
            if (end > _stats.MaxEnd) _stats.MaxEnd = end;
            if (render > _stats.MaxRender) _stats.MaxRender = render;
            if (gpu > 0) { _stats.Gpu += gpu; _stats.GpuFrames++; }
            if (begin > _stats.MaxBegin) _stats.MaxBegin = begin;
            if (commands + every > _stats.MaxWork) _stats.MaxWork = commands + every;
        }
    }

    private volatile int _frameCap =
        int.TryParse(System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_FPS"), out int fps) && fps >= 0 ? fps : 60;

    /// <summary>
    /// The most frames a second it draws, or 0 for as many as the display takes (docs/RESOURCES.md, item 10): 60
    /// unless OPENFPS_GRAPHICS_FPS says otherwise. Uncapped it drew 150 to 165 a second, nearly three times the GPU and
    /// render thread's work for nothing a watcher sees. A game command or Settings dialog sets it on another thread and
    /// the render thread reads it whole at its next frame.
    /// </summary>
    public int FrameCap { get => _frameCap; set => _frameCap = value; }

    /// <summary>
    /// Where <see cref="FrameCap"/> comes from instead when set: the client's live setting, read on the render thread
    /// at each frame so a change from a command or a dialog is taken without the head doing anything. Null keeps
    /// <see cref="FrameCap"/>, as the lab's own runs do.
    /// </summary>
    public Func<int>? FrameCapOf { get; set; }

    /// <summary>
    /// Starts drawing into a native window (an X11 Window id, or an HWND) of the given size in pixels, or off screen
    /// for window 0 (the lab, to measure what the pictures cost). Returns once the renderer has started or failed.
    /// </summary>
    public bool Start(ulong window, uint width, uint height, int backend = F.BackendVulkan, bool readable = false)
    {
        _width = width; _height = height;
        _thread = new Thread(() => Run(window, backend, readable)) { IsBackground = true, Name = "Render", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
        _started.Wait();
        return Running;
    }

    /// <summary>Runs a command on the render thread before the next frame.</summary>
    public void Post(Action<Scene> command) => _commands.Enqueue(command);

    /// <summary>
    /// Saves the next <paramref name="frames"/> frames drawn, every one in a row as the screen shows them, as PNG
    /// files in <paramref name="folder"/>, with frames.txt saying when each was drawn: what changes from one frame to
    /// the next can be measured afterwards. The frames are read back as the GPU finishes them, without waiting, so
    /// the drawing keeps the pace and overlap it has on screen. <paramref name="done"/> is told what was saved, or
    /// why not, in a sentence fit to be spoken, on another thread. <paramref name="note"/>, asked on the render thread as
    /// each frame is drawn, says what that frame was drawn with, beside its time in frames.txt.
    /// </summary>
    public void Capture(int frames, string folder, Action<string> done, Func<string>? note = null)
        => Post(scene =>
        {
            if (_burst != null) { done("Frames are already being saved."); return; }
            _burst = new Burst(frames, folder, done, _nextSlot, note);
            _nextSlot += frames;
        });

    // A burst being captured, on the render thread; null when none is.
    private Burst? _burst;
    // Slots are never used twice, so a frame never read back cannot collide with a later burst's.
    private int _nextSlot = 1;

    // The frames of one capture: drawn into slots on the render thread, taken as they are read back, and written to
    // disk by a niced thread of their own, one at a time, so at most a few frames' bytes are held at once.
    private sealed class Burst
    {
        // A frame not read back this long after the last was drawn is given up.
        private const double GiveUpSeconds = 5.0;
        private readonly int _count, _firstSlot;
        private readonly string _folder;
        private readonly Action<string> _done;
        private readonly List<(int Slot, int Index)> _waiting = new();
        private readonly double[] _drawnAt;
        private readonly string[] _notes;
        private readonly Func<string>? _note;
        private readonly System.Collections.Concurrent.BlockingCollection<(int Index, byte[] Rgba, uint W, uint H)> _toSave = new();
        private readonly long _start = System.Diagnostics.Stopwatch.GetTimestamp();
        private readonly Thread _saver;
        private int _drawn, _saved;
        private volatile string? _failure;
        private long _lastDrawn;

        public Burst(int count, string folder, Action<string> done, int firstSlot, Func<string>? note)
        {
            _count = count; _folder = folder; _done = done; _firstSlot = firstSlot; _note = note;
            _drawnAt = new double[count];
            _notes = new string[count];
            _saver = OpenFPS.Native.Platform.BackgroundPriority.RunLowered("Frame capture", Save);
        }

        // Draws the next frame into its slot; true if drawn. With a library too old to capture, it draws as usual.
        public bool Draw(Scene scene)
        {
            if (_drawn >= _count || _failure != null) return scene.Render();
            int slot = _firstSlot + _drawn;
            bool drawn;
            try { drawn = scene.RenderCapture(slot); }
            catch (EntryPointNotFoundException) { _failure = "This graphics library cannot save frames."; return scene.Render(); }
            if (!drawn) return false;
            _drawnAt[_drawn] = System.Diagnostics.Stopwatch.GetElapsedTime(_start).TotalMilliseconds;
            _notes[_drawn] = _note?.Invoke() ?? "";
            _waiting.Add((slot, _drawn++));
            _lastDrawn = System.Diagnostics.Stopwatch.GetTimestamp();
            return true;
        }

        // Takes the frames read back since; true once every frame is drawn and taken or given up.
        public bool Collect(Scene scene)
        {
            for (int i = _waiting.Count - 1; i >= 0; i--)
            {
                var (slot, index) = _waiting[i];
                if (scene.TakeCapture(slot, out uint w, out uint h) is not { } rgba) continue;
                _toSave.Add((index, rgba, w, h));
                _waiting.RemoveAt(i);
            }
            bool finished = _failure != null
                || (_drawn >= _count && (_waiting.Count == 0
                    || System.Diagnostics.Stopwatch.GetElapsedTime(_lastDrawn).TotalSeconds > GiveUpSeconds));
            if (finished) _toSave.CompleteAdding();
            return finished;
        }

        private void Save()
        {
            try
            {
                Directory.CreateDirectory(_folder);
                foreach (var (index, rgba, w, h) in _toSave.GetConsumingEnumerable())
                {
                    Png.Save(Path.Combine(_folder, $"f{index:D3}.png"), rgba, (int)w, (int)h);
                    _saved++;
                }
                var times = new System.Text.StringBuilder("frame\tms since the first was drawn\tdrawn with\n");
                for (int i = 0; i < _drawn; i++)
                    times.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i}\t{_drawnAt[i] - _drawnAt[0]:F1}\t{_notes[i]}\n");
                File.WriteAllText(Path.Combine(_folder, "frames.txt"), times.ToString());
                _done(_failure ?? (_saved == _count ? $"Saved {_saved} frames to {_folder}."
                                                    : $"Saved {_saved} of {_count} frames to {_folder}; the rest never came back."));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Collect stops at the failure; the frames still waiting are let go of with the collection.
                _failure = $"The frames could not be saved: {e.Message}";
                _done(_failure);
            }
        }
    }

    /// <summary>The window's new size in pixels.</summary>
    public void Resize(uint width, uint height) => Post(scene => scene.Viewport(width, height));

    private Scene? Open(ulong window, int backend, bool readable, out string error)
    {
        var scene = Scene.Create(backend, out error);
        if (scene == null) return null;
        if (window == 0 ? scene.AttachHeadless(_width, _height, out error) : scene.AttachWindow(window, _width, _height, readable, out error))
            return scene;
        scene.Dispose();
        return null;
    }

    private void Run(ulong window, int backend, bool readable)
    {
        Scene? scene = null;
        try
        {
            scene = Open(window, backend, readable, out string error);
            // A machine with no Vulkan driver (a virtual machine, older integrated graphics) still has OpenGL, and
            // one whose OpenGL is too old for Filament's 4.1 may have Vulkan.
            int other = backend == F.BackendVulkan ? F.BackendOpenGL : F.BackendVulkan;
            if (scene == null && backend is F.BackendVulkan or F.BackendOpenGL)
            {
                scene = Open(window, other, readable, out _);
                if (scene != null)
                {
                    FellBack = $"{Name(backend)} could not start, so the pictures are drawn with {Name(other)}.";
                    FellBackBecause = error;
                }
            }
            if (scene == null) { Fail(error); return; }
            Backend = scene.Backend;
            OpenFPS.Native.Platform.GraphicsThreads.Claim();
            Running = true;
            _started.Set();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double due = 0, lastDrawn = 0;
            while (!_stop)
            {
                double started = clock.Elapsed.TotalMilliseconds;
                // Only what was waiting when the frame began: a command that posts itself again runs next frame.
                for (int n = _commands.Count; n > 0 && _commands.TryDequeue(out var command); n--) command(scene);
                if (_paused) { Thread.Sleep(20); continue; }
                double commandsDone = clock.Elapsed.TotalMilliseconds;
                EveryFrame?.Invoke(scene);
                double everyDone = clock.Elapsed.TotalMilliseconds;
                // Filament paces to the display: a frame it skips is not drawn, and the thread waits a little.
                if (_burst?.Draw(scene) ?? scene.Render())
                {
                    Interlocked.Increment(ref Frames);
                    var split = scene.FrameTiming(_timing);
                    double drawn = clock.Elapsed.TotalMilliseconds, slept = 0;
                    // The next frame is due a period after this one was due, or now if it has fallen behind.
                    int cap = FrameCapOf?.Invoke() ?? FrameCap;
                    if (cap > 0)
                    {
                        due = Math.Max(due + 1000.0 / cap, drawn);
                        if (due - drawn >= 1) { Thread.Sleep((int)(due - drawn)); slept = clock.Elapsed.TotalMilliseconds - drawn; }
                    }
                    Count(commandsDone - started, everyDone - commandsDone, split ? _timing[0] : 0, split ? _timing[1] : 0,
                          split ? _timing[2] : 0, split ? _timing[3] : 0, slept, drawn - lastDrawn, split ? _timing[4] : 0);
                    lastDrawn = drawn;
                }
                else { lock (_statsLock) _stats.Refused++; Thread.Sleep(2); }
                if (_burst != null && _burst.Collect(scene)) _burst = null;
            }
        }
        catch (DllNotFoundException)
        {
            Fail($"Graphics could not start: the graphics library {F.FileName} is missing.");
        }
        catch (EntryPointNotFoundException e)
        {
            // The library loaded but was built before the client last grew a call (tools/check-filament.sh).
            Fail($"Graphics could not start: the graphics library {F.FileName} is older than the game. {e.Message}");
        }
        catch (Exception e)
        {
            Fail($"Graphics stopped: {e.Message}");
        }
        finally
        {
            Running = false;
            scene?.Dispose();
            _started.Set();
        }
    }

    private static string Name(int backend) => backend == F.BackendVulkan ? "Vulkan" : "OpenGL";

    private void Fail(string why)
    {
        Failure = why;
        Running = false;
        _started.Set();
        Failed?.Invoke(why);
    }

    /// <summary>Stops the render thread and frees everything it made, on that thread.</summary>
    public void Dispose()
    {
        _stop = true;
        _thread?.Join();
        _thread = null;
    }

    /// <summary>
    /// Draws one picture off screen, on the calling thread, and returns it as RGBA bytes, the top row first:
    /// the camera instrument and the tests (docs/GRAPHICS.md section 6). Null on failure, with the reason.
    /// </summary>
    public static byte[]? Picture(uint width, uint height, Action<Scene> build, out string error, int backend = F.BackendVulkan)
    {
        using var scene = Scene.Create(backend, out error);
        if (scene == null) return null;
        if (!scene.AttachHeadless(width, height, out error)) return null;
        build(scene);
        return scene.Read(width, height, out error);
    }
}

/// <summary>The render thread's time over some frames (<see cref="Renderer.TakeStats"/>), milliseconds.</summary>
public struct FrameStats
{
    /// <summary>Frames drawn, and how many of them came more than 50 ms after the one before.</summary>
    public long Frames, Slow;
    /// <summary>Summed: the posted commands, the per-frame hook, textures pumped, beginFrame, render, endFrame, and the pacing sleep.</summary>
    public double Commands, Every, Pump, Begin, Render, End, Sleep;
    /// <summary>The longest gap between two frames, the longest beginFrame and endFrame, and the longest commands plus hook.</summary>
    public double MaxWall, MaxBegin, MaxEnd, MaxWork, MaxRender;
    /// <summary>Times Filament refused a frame to keep pace with the display, and the GPU's own time for the frames timed, summed.</summary>
    public long Refused;
    public double Gpu;
    public long GpuFrames;
}
