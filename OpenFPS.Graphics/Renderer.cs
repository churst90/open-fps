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

    /// <summary>The backend Filament chose, once started ("Vulkan", "OpenGL").</summary>
    public string Backend { get; private set; } = "";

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
    /// Starts drawing into a native window (an X11 Window id, or an HWND) of the given size in pixels. Returns
    /// once the renderer has started or failed.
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

    /// <summary>The window's new size in pixels.</summary>
    public void Resize(uint width, uint height) => Post(scene => scene.Viewport(width, height));

    private Scene? Open(ulong window, int backend, bool readable, out string error)
    {
        var scene = Scene.Create(backend, out error);
        if (scene == null) return null;
        if (scene.AttachWindow(window, _width, _height, readable, out error)) return scene;
        scene.Dispose();
        return null;
    }

    private void Run(ulong window, int backend, bool readable)
    {
        Scene? scene = null;
        try
        {
            scene = Open(window, backend, readable, out string error);
            // A machine with no Vulkan driver (a virtual machine, older integrated graphics) still has OpenGL.
            if (scene == null && backend == F.BackendVulkan) scene = Open(window, F.BackendOpenGL, readable, out _);
            if (scene == null) { Fail(error); return; }
            Backend = scene.Backend;
            Running = true;
            _started.Set();
            while (!_stop)
            {
                // Only what was waiting when the frame began: a command that posts itself again runs next frame.
                for (int n = _commands.Count; n > 0 && _commands.TryDequeue(out var command); n--) command(scene);
                if (_paused) { Thread.Sleep(20); continue; }
                EveryFrame?.Invoke(scene);
                // Filament paces to the display: a frame it skips is not drawn, and the thread waits a little.
                if (scene.Render()) Interlocked.Increment(ref Frames);
                else Thread.Sleep(2);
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
