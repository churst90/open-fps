using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Session;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>Stage 1 of docs/GRAPHICS.md: the switches, the command, and the camera at the player's ears.</summary>
public class ClientGraphicsTests
{
    [Fact]
    public void The_camera_is_at_the_ears_and_faces_where_the_player_turns()
    {
        // A yaw of a quarter turn faces east (memory "player-coordinates": x east, y up, z north in the engine).
        var state = new LocalPlayerState { Position = new Vector3(10f, 2f, 20f) };
        state.Rotation = Quaternion.CreateFromYawPitchRoll(MathF.PI / 2, 0f, 0f);
        var pose = ClientGraphicsSystem.EyeOf(state);
        Assert.Equal(10f, pose.Eye.X, 3);
        Assert.Equal(2f + LocalPlayerState.StandingEyeHeight, pose.Eye.Y, 3);
        Assert.Equal(20f, pose.Eye.Z, 3);
        Assert.True(pose.Forward.X > 0.99f, $"a quarter turn faces east: {pose.Forward}");

        // Increasing pitch looks down (memory "increasing-pitch-looks-down"); the picture must agree with the ears.
        state.Rotation = Quaternion.CreateFromYawPitchRoll(0f, 0.5f, 0f);
        Assert.True(ClientGraphicsSystem.EyeOf(state).Forward.Y < -0.4f, "a positive pitch looks down");
    }

    [Fact]
    public void With_the_audio_camera_up_the_picture_is_where_the_ears_are()
    {
        var state = new LocalPlayerState { Position = new Vector3(1f, 0f, 2f) };
        var pictures = new ClientGraphicsSystem(state);
        using var renderer = new Renderer();   // never started: only its hook is set
        pictures.Attach(renderer);
        var camera = new ClientGraphicsSystem.Pose(new Vector3(30f, 5f, -4f), Vector3.UnitX);
        pictures.Update(camera);
        Assert.Equal(camera, pictures.Current);
        pictures.Update();
        Assert.Equal(ClientGraphicsSystem.EyeOf(state), pictures.Current);
        pictures.Detach();
        Assert.Null(renderer.EveryFrame);
    }

    [Fact]
    public void A_new_scene_is_sent_the_hidden_light_again()
    {
        // What was sent to the scene before is not in the new one, so the town's light on faces that see the sky would
        // be lost after /graphics off and on until the sky next changed.
        var pictures = new ClientGraphicsSystem(new LocalPlayerState());
        using var first = new Renderer();
        pictures.Attach(first);
        pictures.AppliedHidden = new Vector3(0.5f, 0.5f, 0.5f);
        using var second = new Renderer();
        pictures.Attach(second);
        Assert.True(float.IsNaN(pictures.AppliedHidden.X));
    }

    [Fact]
    public void A_scene_is_sent_the_hidden_light_on_its_first_frame_even_at_night()
    {
        // The night's hidden light is zero, and was never sent while the client took the scene's to be zero too: a join
        // at midnight drew every open face white (12-13). Unknown is unequal to any light, zero included.
        var pictures = new ClientGraphicsSystem(new LocalPlayerState());
        using var renderer = new Renderer();
        pictures.Attach(renderer);
        Assert.True(Vector3.Zero != pictures.AppliedHidden);
    }

    [Fact]
    public void The_command_switches_saves_and_tries_again_after_a_failure()
    {
        var (on, failed) = (Pictures.On, Pictures.Failed);
        try
        {
            int saved = 0;
            Pictures.On = false;
            Assert.Equal("Graphics on.", ClientGameSession.GraphicsCommand(new[] { "on" }, () => saved++));
            Assert.True(Pictures.Wanted);
            Assert.Equal(1, saved);

            Pictures.Failed = "Graphics could not start: no driver.";
            Assert.False(Pictures.Wanted);
            Assert.StartsWith("Graphics are on but not drawing: Graphics could not start", ClientGameSession.GraphicsCommand(Array.Empty<string>(), () => saved++));
            Assert.Equal(1, saved);

            Assert.Equal("Graphics on.", ClientGameSession.GraphicsCommand(new[] { "ON" }, () => saved++));
            Assert.Null(Pictures.Failed);

            Assert.Equal("Graphics off.", ClientGameSession.GraphicsCommand(new[] { "off" }, () => saved++));
            Assert.False(Pictures.On);
            Assert.Equal("Say /graphics on, off, opengl, vulkan, gpu fast or system, or scale and a percent.", ClientGameSession.GraphicsCommand(new[] { "maybe" }, () => saved++));
            Assert.Equal(3, saved);
        }
        finally { (Pictures.On, Pictures.Failed) = (on, failed); }
    }

    [Fact]
    public void The_render_scale_is_three_quarters_by_default_and_the_command_changes_and_saves_it()
    {
        int was = Pictures.ScalePercent;
        string dir = Path.Combine(Path.GetTempPath(), "openfps-scale-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            // A file from before the setting draws at the default.
            Assert.Equal(75, new ClientSettings().GraphicsScale);
            Assert.Equal(75, System.Text.Json.JsonSerializer.Deserialize<ClientSettings>("{}")!.GraphicsScale);

            int saved = 0;
            Assert.Equal("Graphics draw 50 percent of the pixels each way.", ClientGameSession.GraphicsCommand(new[] { "scale", "50%" }, () => saved++));
            Assert.Equal(0.5f, Pictures.Scale);
            Assert.Equal("Graphics draw 50 percent of the pixels each way.", ClientGameSession.GraphicsCommand(new[] { "Scale" }, () => saved++));
            Assert.StartsWith("Say /graphics scale and a percent from 25 to 100", ClientGameSession.GraphicsCommand(new[] { "scale", "10" }, () => saved++));
            Assert.StartsWith("Say /graphics scale", ClientGameSession.GraphicsCommand(new[] { "scale", "half" }, () => saved++));
            Assert.Equal(50, Pictures.ScalePercent);
            Assert.Equal(1, saved);

            new ClientSettings().Save(path);
            Assert.Equal(50, ClientSettings.Load(path).GraphicsScale);
            // A hand-edited file's number is kept within the range.
            Pictures.ScalePercent = 400;
            Assert.Equal(100, Pictures.ScalePercent);
        }
        finally
        {
            Pictures.ScalePercent = was;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void OpenGL_draws_by_default_and_the_choice_is_saved_for_the_next_start()
    {
        var (on, backend, fromEnvironment) = (Pictures.On, Pictures.Backend, Pictures.BackendFromEnvironment);
        string dir = Path.Combine(Path.GetTempPath(), "openfps-backend-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            // Vulkan flashed where OpenGL did not (Cody, 2026-12-10); a file from before the setting has none.
            Assert.Equal(Pictures.OpenGL, new ClientSettings().GraphicsBackend);
            Assert.Equal(Pictures.OpenGL, System.Text.Json.JsonSerializer.Deserialize<ClientSettings>("{}")!.GraphicsBackend);
            Assert.Equal(Pictures.Vulkan, Pictures.ParseBackend(" VULKAN "));
            Assert.Equal(Pictures.OpenGL, Pictures.ParseBackend("opengl"));
            Assert.Null(Pictures.ParseBackend("directx"));

            int saved = 0;
            Pictures.On = true;
            Pictures.Backend = Pictures.OpenGL;
            Assert.StartsWith("Graphics will draw with Vulkan from the next time they start",
                              ClientGameSession.GraphicsCommand(new[] { "Vulkan" }, () => saved++));
            Assert.Equal(1, saved);
            Assert.Equal(Pictures.Vulkan, Pictures.Backend);
            Assert.Equal(Renderer.Vulkan, Pictures.RendererBackend);
            Assert.Equal("Graphics on, with Vulkan.", ClientGameSession.GraphicsCommand(Array.Empty<string>(), () => saved++));

            new ClientSettings().Save(path);
            var loaded = ClientSettings.Load(path);
            Assert.Equal(Pictures.Vulkan, loaded.GraphicsBackend);
            Pictures.Backend = Pictures.OpenGL;
            loaded.ApplyNavigationAids();
            if (!Pictures.BackendFromEnvironment) Assert.Equal(Pictures.Vulkan, Pictures.Backend);

            // A word the game does not know falls back to the default rather than failing to start.
            loaded.GraphicsBackend = "directx";
            loaded.ApplyNavigationAids();
            if (!Pictures.BackendFromEnvironment) Assert.Equal(Pictures.OpenGL, Pictures.Backend);
        }
        finally
        {
            (Pictures.On, Pictures.Backend, Pictures.BackendFromEnvironment) = (on, backend, fromEnvironment);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Exposure_is_gentle_by_default_and_the_choice_is_saved()
    {
        var was = Pictures.Exposure;
        string dir = Path.Combine(Path.GetTempPath(), "openfps-exposure-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            // Cody, 2026-12-10: the eye's own pace brightened and darkened the picture with every turn. A file from
            // before the setting has none.
            Assert.Equal("Gentle", new ClientSettings().Exposure);
            Assert.Equal("Gentle", System.Text.Json.JsonSerializer.Deserialize<ClientSettings>("{}")!.Exposure);
            Assert.Equal(ExposureMode.Steady, Pictures.ParseExposure(" STEADY "));
            Assert.Null(Pictures.ParseExposure("1"));
            Assert.Equal(Pictures.Exposures.Length, Enum.GetValues<ExposureMode>().Length);

            int saved = 0;
            Assert.Equal($"Exposure {Pictures.Describe(ExposureMode.Eye)}.", ClientGameSession.ExposureCommand(new[] { "eye" }, () => saved++));
            Assert.Equal(1, saved);
            Assert.Equal(ExposureMode.Eye, Pictures.Exposure);
            Assert.Equal($"Exposure {Pictures.Describe(ExposureMode.Eye)}.", ClientGameSession.ExposureCommand(Array.Empty<string>(), () => saved++));
            Assert.Equal("Say /exposure gentle, steady, or eye.", ClientGameSession.ExposureCommand(new[] { "auto" }, () => saved++));
            Assert.Equal(1, saved);

            new ClientSettings().Save(path);
            var loaded = ClientSettings.Load(path);
            Assert.Equal("Eye", loaded.Exposure);
            Pictures.Exposure = ExposureMode.Gentle;
            loaded.ApplyNavigationAids();
            Assert.Equal(ExposureMode.Eye, Pictures.Exposure);

            // A word the game does not know falls back to the default.
            loaded.Exposure = "auto";
            loaded.ApplyNavigationAids();
            Assert.Equal(ExposureMode.Gentle, Pictures.Exposure);
        }
        finally
        {
            Pictures.Exposure = was;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Lights_take_terms_out_and_put_them_back_and_refuse_what_is_not_a_term()
    {
        var was = Pictures.Without;
        try
        {
            Pictures.Without = LightParts.None;
            Assert.Equal("Every light is drawn.", ClientGameSession.LightsCommand(Array.Empty<string>()));
            Assert.Equal("Drawn without: adapt, cover.", ClientGameSession.LightsCommand(new[] { "off", "Adapt", "cover" }));
            Assert.Equal(LightParts.Adapt | LightParts.Cover, Pictures.Without);
            Assert.Equal("Drawn without: cover.", ClientGameSession.LightsCommand(new[] { "on", "adapt" }));
            Assert.Equal("Drawn without: cover, fires, cars.", ClientGameSession.LightsCommand(new[] { "off", "fires", "cars" }));
            Assert.Equal("Drawn without: cover.", ClientGameSession.LightsCommand(new[] { "on", "fires", "cars" }));
            Assert.Equal("Drawn without: all.", ClientGameSession.LightsCommand(new[] { "off", "all" }));
            Assert.Equal("Every light is drawn.", ClientGameSession.LightsCommand(new[] { "on", "all" }));
            string usage = "Say /lights off or on, then adapt, sky, cover, lamps, moon, fires, cars or all.";
            Assert.Equal(usage, ClientGameSession.LightsCommand(new[] { "off" }));
            Assert.Equal(usage, ClientGameSession.LightsCommand(new[] { "off", "fog" }));
            Assert.Equal(usage, ClientGameSession.LightsCommand(new[] { "off", "4" }));
            Assert.Equal(usage, ClientGameSession.LightsCommand(new[] { "dim", "sky" }));
            Assert.Equal(LightParts.None, Pictures.Without);
        }
        finally { Pictures.Without = was; }
    }

    [Fact]
    public void Glare_is_on_by_default_and_the_switch_is_saved()
    {
        var was = Pictures.Glare;
        string dir = Path.Combine(Path.GetTempPath(), "openfps-glare-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            Assert.True(new ClientSettings().Glare);
            Assert.True(System.Text.Json.JsonSerializer.Deserialize<ClientSettings>("{}")!.Glare);

            int saved = 0;
            Pictures.Glare = true;
            Assert.Equal("Glare off.", ClientGameSession.GlareCommand(new[] { "OFF" }, () => saved++));
            Assert.False(Pictures.Glare);
            Assert.Equal("Glare off.", ClientGameSession.GlareCommand(Array.Empty<string>(), () => saved++));
            Assert.Equal("Say /glare on or off.", ClientGameSession.GlareCommand(new[] { "dim" }, () => saved++));
            Assert.Equal(1, saved);

            new ClientSettings().Save(path);
            var loaded = ClientSettings.Load(path);
            Assert.False(loaded.Glare);
            Pictures.Glare = true;
            loaded.ApplyNavigationAids();
            Assert.False(Pictures.Glare);
            Assert.Equal("Glare on: bright lights wear a soft halo.", ClientGameSession.GlareCommand(new[] { "on" }, () => saved++));
        }
        finally
        {
            Pictures.Glare = was;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void The_fast_graphics_card_is_asked_for_by_default_and_the_choice_is_saved()
    {
        var was = Pictures.FastGpu;
        string dir = Path.Combine(Path.GetTempPath(), "openfps-gpu-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            Assert.True(new ClientSettings().GraphicsFastGpu);
            Assert.True(System.Text.Json.JsonSerializer.Deserialize<ClientSettings>("{}")!.GraphicsFastGpu);

            int saved = 0;
            Pictures.FastGpu = true;
            Assert.StartsWith("OpenGL draws on the graphics card the system picks", ClientGameSession.GraphicsCommand(new[] { "gpu", "SYSTEM" }, () => saved++));
            Assert.False(Pictures.FastGpu);
            Assert.Equal("Say /graphics gpu fast or system.", ClientGameSession.GraphicsCommand(new[] { "gpu", "both" }, () => saved++));
            Assert.Equal("OpenGL draws on the graphics card the system picks.", ClientGameSession.GraphicsCommand(new[] { "gpu" }, () => saved++));
            Assert.Equal(1, saved);

            new ClientSettings().Save(path);
            var loaded = ClientSettings.Load(path);
            Assert.False(loaded.GraphicsFastGpu);
            Pictures.FastGpu = true;
            loaded.ApplyNavigationAids();
            Assert.False(Pictures.FastGpu);
            Assert.StartsWith("OpenGL draws on the fast graphics card", ClientGameSession.GraphicsCommand(new[] { "gpu", "fast" }, () => saved++));
            Assert.True(Pictures.FastGpu);
        }
        finally
        {
            Pictures.FastGpu = was;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void The_switches_are_off_by_default_and_saved()
    {
        var (on, full) = (Pictures.On, Pictures.FullScreen);
        string dir = Path.Combine(Path.GetTempPath(), "openfps-graphics-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            var fresh = new ClientSettings();
            Assert.False(fresh.Graphics);
            Assert.False(fresh.FullScreen);

            Pictures.On = true;
            Pictures.FullScreen = true;
            new ClientSettings().Save(path);
            var loaded = ClientSettings.Load(path);
            Assert.True(loaded.Graphics);
            Assert.True(loaded.FullScreen);

            Pictures.On = Pictures.FullScreen = false;
            loaded.ApplyNavigationAids();
            Assert.True(Pictures.On);
            Assert.True(Pictures.FullScreen);
        }
        finally
        {
            (Pictures.On, Pictures.FullScreen) = (on, full);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [GraphicsFact]
    public void The_first_scene_is_the_sky_whichever_way_the_player_looks()
    {
        const int W = 160, H = 120;
        var state = new LocalPlayerState { Position = new Vector3(0f, 0f, 0f) };
        state.Rotation = Quaternion.CreateFromYawPitchRoll(1f, -0.3f, 0f);
        var pose = ClientGraphicsSystem.EyeOf(state);
        byte[]? rgba = Renderer.Picture(W, H, scene => { ClientGraphicsSystem.Build(scene); ClientGraphicsSystem.Look(scene, pose); },
                                        out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep("stage1-sky", rgba!, W, H);
        int centre = (H / 2 * W + W / 2) * 4;
        Assert.True(rgba![centre + 2] > rgba[centre] + 20, $"blue sky: {rgba[centre]}, {rgba[centre + 1]}, {rgba[centre + 2]}");
    }
}
