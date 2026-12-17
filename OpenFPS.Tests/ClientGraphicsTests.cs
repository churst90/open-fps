using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Session;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>Stage 1 of docs/GRAPHICS.md: the switches, the command, and the camera at the player's ears.</summary>
[Collection(nameof(PicturesSwitch))]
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
            Assert.Equal("Say /graphics on, off, auto, opengl, vulkan, gpu fast or system, scale and a percent, fps and a rate, or quality low, medium or high.", ClientGameSession.GraphicsCommand(new[] { "maybe" }, () => saved++));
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
    public void Auto_draws_by_default_and_the_choice_is_saved_for_the_next_start()
    {
        var (on, backend, fromEnvironment) = (Pictures.On, Pictures.Backend, Pictures.BackendFromEnvironment);
        string? wasVariable = System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_BACKEND");
        string dir = Path.Combine(Path.GetTempPath(), "openfps-backend-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            System.Environment.SetEnvironmentVariable("OPENFPS_GRAPHICS_BACKEND", null);
            // Auto by default since 2026-12-16 (Cody); a file from before the setting has none.
            Assert.Equal(Pictures.Auto, new ClientSettings().GraphicsBackend);
            Assert.Equal(Pictures.Auto, System.Text.Json.JsonSerializer.Deserialize<ClientSettings>("{}")!.GraphicsBackend);
            Assert.Equal(Pictures.Auto, Pictures.ParseBackend(" AUTO "));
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

            // A player who chose OpenGL keeps it over the default.
            Assert.StartsWith("Graphics will draw with OpenGL from the next time they start",
                              ClientGameSession.GraphicsCommand(new[] { "opengl" }, () => saved++));
            new ClientSettings().Save(path);
            var loaded = ClientSettings.Load(path);
            Assert.Equal(Pictures.OpenGL, loaded.GraphicsBackend);
            Pictures.Backend = Pictures.Vulkan;
            loaded.ApplyNavigationAids();
            if (!Pictures.BackendFromEnvironment) Assert.Equal(Pictures.OpenGL, Pictures.Backend);

            // An old file that says OpenGL or Vulkan keeps it; a new one says Auto.
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, "{\"GraphicsBackend\":\"OpenGL\"}");
            var oldOpenGl = ClientSettings.Load(path);
            Assert.Equal(Pictures.OpenGL, oldOpenGl.GraphicsBackend);
            oldOpenGl.ApplyNavigationAids();
            Assert.Equal(Pictures.OpenGL, Pictures.Backend);
            File.WriteAllText(path, "{\"GraphicsBackend\":\"Vulkan\"}");
            var oldVulkan = ClientSettings.Load(path);
            Assert.Equal(Pictures.Vulkan, oldVulkan.GraphicsBackend);
            oldVulkan.ApplyNavigationAids();
            Assert.Equal(Pictures.Vulkan, Pictures.Backend);
            Pictures.Backend = Pictures.Auto;
            new ClientSettings().Save(path);
            Assert.Equal(Pictures.Auto, ClientSettings.Load(path).GraphicsBackend);

            // A word the game does not know falls back to the default rather than failing to start.
            loaded.GraphicsBackend = "directx";
            loaded.ApplyNavigationAids();
            Assert.Equal(Pictures.Auto, Pictures.Backend);

            // OPENFPS_GRAPHICS_BACKEND=auto chooses Auto for this run without touching the saved setting.
            System.Environment.SetEnvironmentVariable("OPENFPS_GRAPHICS_BACKEND", "auto");
            loaded.GraphicsBackend = "OpenGL";
            loaded.ApplyNavigationAids();
            Assert.Equal(Pictures.Auto, Pictures.Backend);
            Assert.True(Pictures.BackendFromEnvironment);
            loaded.Save(path);
            Assert.Equal(Pictures.OpenGL, ClientSettings.Load(path).GraphicsBackend);
        }
        finally
        {
            System.Environment.SetEnvironmentVariable("OPENFPS_GRAPHICS_BACKEND", wasVariable);
            (Pictures.On, Pictures.Backend, Pictures.BackendFromEnvironment) = (on, backend, fromEnvironment);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Auto_chooses_Vulkan_on_a_discrete_card_and_OpenGL_on_integrated_only()
    {
        // Cody's laptop (2026-12-16): the integrated Radeon 890M enumerates as display controller 0x038000 with a
        // 512 MiB carve-out; the discrete RTX 5070 reports vendor 0x10de and exposes no amdgpu VRAM file.
        var amd890m = new GraphicsCard("card1", GraphicsCards.AmdVendor, 0x038000, 512UL << 20);
        var rtx5070 = new GraphicsCard("card2", GraphicsCards.NvidiaVendor, 0x030000, 0);
        Assert.Equal(Pictures.Vulkan, GraphicsCards.Decide(new[] { amd890m, rtx5070 }));
        Assert.Equal("Vulkan on the discrete card", GraphicsCards.Explain(new[] { amd890m, rtx5070 }));

        // Integrated Intel alone is OpenGL.
        var intelIntegrated = new GraphicsCard("card0", GraphicsCards.IntelVendor, 0x030000, 0);
        Assert.Equal(Pictures.OpenGL, GraphicsCards.Decide(new[] { intelIntegrated }));
        Assert.Equal("OpenGL on the integrated graphics", GraphicsCards.Explain(new[] { intelIntegrated }));

        // A desktop with one AMD discrete card is Vulkan.
        var amdDiscrete = new GraphicsCard("card0", GraphicsCards.AmdVendor, 0x030000, 8UL << 30);
        Assert.Equal(Pictures.Vulkan, GraphicsCards.Decide(new[] { amdDiscrete }));

        // Nothing found is the unknown case: today's default, Vulkan.
        Assert.Equal(Pictures.Vulkan, GraphicsCards.Decide(Array.Empty<GraphicsCard>()));

        // A software adapter is left out, so alone it is the same unknown case as nothing found.
        var software = new GraphicsCard("Microsoft Basic Render Driver", 0x1414, 0, 0, Software: true);
        Assert.Equal(Pictures.Vulkan, GraphicsCards.Decide(new[] { software }));

        // An AMD APU that reports VGA class with only a carve-out is integrated; so is Intel integrated beside AMD discrete.
        var apuVga = new GraphicsCard("card0", GraphicsCards.AmdVendor, 0x030000, 512UL << 20);
        Assert.Equal(Pictures.OpenGL, GraphicsCards.Decide(new[] { apuVga }));
        Assert.Equal(Pictures.Vulkan, GraphicsCards.Decide(new[] { intelIntegrated, amdDiscrete }));

        // An Intel discrete card with its own local memory is discrete.
        var intelDiscrete = new GraphicsCard("card0", GraphicsCards.IntelVendor, 0x030000, 8UL << 30);
        Assert.Equal(Pictures.Vulkan, GraphicsCards.Decide(new[] { intelDiscrete }));
    }

    [Fact]
    public void Auto_resolves_from_the_cards_once_and_says_what_it_chose()
    {
        var (on, failed, backend, fromEnvironment) = (Pictures.On, Pictures.Failed, Pictures.Backend, Pictures.BackendFromEnvironment);
        var wasRead = GraphicsCards.ReadOverride;
        string? wasVariable = System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_BACKEND");
        try
        {
            System.Environment.SetEnvironmentVariable("OPENFPS_GRAPHICS_BACKEND", null);
            int reads = 0;
            GraphicsCards.ReadOverride = () =>
            {
                reads++;
                return new[]
                {
                    new GraphicsCard("card1", GraphicsCards.AmdVendor, 0x038000, 512UL << 20),
                    new GraphicsCard("card2", GraphicsCards.NvidiaVendor, 0x030000, 0),
                };
            };
            Pictures.ForgetAutoForTest();
            Pictures.Backend = Pictures.Auto;
            Assert.Equal(Pictures.Vulkan, Pictures.ResolvedBackend);
            Assert.Equal(Renderer.Vulkan, Pictures.RendererBackend);
            Assert.Equal("Auto, Vulkan on the discrete card", Pictures.BackendText);
            Assert.Equal(Pictures.Auto, Pictures.Backend);
            Assert.Equal(1, reads);

            Pictures.On = true;
            Pictures.Failed = null;
            int saved = 0;
            Assert.Equal("Graphics on, with Auto, Vulkan on the discrete card.",
                         ClientGameSession.GraphicsCommand(Array.Empty<string>(), () => saved++));
            Assert.Equal("Graphics will draw with Auto, Vulkan on the discrete card from the next time they start: turn them off and on, or restart.",
                         ClientGameSession.GraphicsCommand(new[] { "AUTO" }, () => saved++));
            Assert.Equal(1, saved);
            Assert.Equal(1, reads);

            // Integrated Intel alone resolves to OpenGL.
            GraphicsCards.ReadOverride = () =>
            {
                reads++;
                return new[] { new GraphicsCard("card0", GraphicsCards.IntelVendor, 0x030000, 0) };
            };
            Pictures.ForgetAutoForTest();
            Assert.Equal(Pictures.OpenGL, Pictures.ResolvedBackend);
            Assert.Equal(Renderer.OpenGL, Pictures.RendererBackend);
            Assert.Equal("Auto, OpenGL on the integrated graphics", Pictures.BackendText);
            Assert.Equal(2, reads);

            // Nothing found is the unknown case, Vulkan.
            GraphicsCards.ReadOverride = () => Array.Empty<GraphicsCard>();
            Pictures.ForgetAutoForTest();
            Assert.Equal(Renderer.Vulkan, Pictures.RendererBackend);
            Assert.Equal("Auto, Vulkan, the default when no graphics card is found", Pictures.BackendText);

            // An explicit choice never asks the cards.
            GraphicsCards.ReadOverride = () => throw new Exception("the cards should not be read for an explicit choice");
            Pictures.ForgetAutoForTest();
            Pictures.Backend = Pictures.OpenGL;
            Assert.Equal(Renderer.OpenGL, Pictures.RendererBackend);
            Assert.Equal("OpenGL", Pictures.BackendText);
        }
        finally
        {
            System.Environment.SetEnvironmentVariable("OPENFPS_GRAPHICS_BACKEND", wasVariable);
            GraphicsCards.ReadOverride = wasRead;
            Pictures.ForgetAutoForTest();
            (Pictures.On, Pictures.Failed, Pictures.Backend, Pictures.BackendFromEnvironment) = (on, failed, backend, fromEnvironment);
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
    public void The_frame_rate_setting_is_saved_and_the_environment_wins()
    {
        var (wasFps, wasFromEnvironment) = (Pictures.Fps, Pictures.FpsFromEnvironment);
        string? wasVariable = System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_FPS");
        string dir = Path.Combine(Path.GetTempPath(), "openfps-fps-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            System.Environment.SetEnvironmentVariable("OPENFPS_GRAPHICS_FPS", null);
            // A file from before the setting is capped at 60, as the game was.
            Assert.Equal(60, new ClientSettings().GraphicsFps);
            Assert.Equal(60, System.Text.Json.JsonSerializer.Deserialize<ClientSettings>("{}")!.GraphicsFps);
            Assert.True(Pictures.IsFrameRate(30) && Pictures.IsFrameRate(144) && Pictures.IsFrameRate(165) && Pictures.IsFrameRate(0));
            Assert.False(Pictures.IsFrameRate(45));

            int saved = 0;
            Pictures.FpsFromEnvironment = false;
            Pictures.Fps = 60;
            Assert.Equal("Graphics draw at most 120 frames a second.",
                         ClientGameSession.GraphicsCommand(new[] { "fps", "120" }, () => saved++));
            Assert.Equal(120, Pictures.Fps);
            Assert.Equal("Graphics draw at most 120 frames a second.", ClientGameSession.GraphicsCommand(new[] { "FPS" }, () => saved++));
            Assert.Equal("Graphics have no frame cap.", ClientGameSession.GraphicsCommand(new[] { "fps", "off" }, () => saved++));
            Assert.Equal(0, Pictures.Fps);
            Assert.Equal("Say /graphics fps and 30, 60, 120, 144, 165, or off.",
                         ClientGameSession.GraphicsCommand(new[] { "fps", "45" }, () => saved++));
            Assert.Equal(2, saved);

            new ClientSettings().Save(path);
            Assert.Equal(0, ClientSettings.Load(path).GraphicsFps);
            var loaded = ClientSettings.Load(path);
            loaded.GraphicsFps = 45;   // a hand-edited number the setting does not take
            loaded.ApplyNavigationAids();
            Assert.Equal(60, Pictures.Fps);

            // OPENFPS_GRAPHICS_FPS still wins for the run, and the setting says so.
            System.Environment.SetEnvironmentVariable("OPENFPS_GRAPHICS_FPS", "144");
            loaded.GraphicsFps = 30;
            loaded.ApplyNavigationAids();
            Assert.Equal(144, Pictures.Fps);
            Assert.True(Pictures.FpsFromEnvironment);
            Assert.Equal(144, new Renderer().FrameCap);
            Assert.Equal("Graphics draw at most 144 frames a second: OPENFPS_GRAPHICS_FPS sets it for this run.",
                         ClientGameSession.GraphicsCommand(new[] { "fps" }, () => saved++));
            Assert.Equal("OPENFPS_GRAPHICS_FPS sets the frame cap for this run, so it cannot be changed now.",
                         ClientGameSession.GraphicsCommand(new[] { "fps", "60" }, () => saved++));
            Assert.Equal(144, Pictures.Fps);
            Assert.Equal(2, saved);
            // The environment's figure is not written over the player's choice.
            loaded.Save(path);
            Assert.Equal(30, ClientSettings.Load(path).GraphicsFps);
        }
        finally
        {
            System.Environment.SetEnvironmentVariable("OPENFPS_GRAPHICS_FPS", wasVariable);
            (Pictures.Fps, Pictures.FpsFromEnvironment) = (wasFps, wasFromEnvironment);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Picture_quality_is_high_by_default_and_the_command_says_what_it_changes()
    {
        var was = Pictures.Quality;
        string dir = Path.Combine(Path.GetTempPath(), "openfps-quality-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            // A file from before the setting draws today's picture.
            Assert.Equal("High", new ClientSettings().GraphicsQuality);
            Assert.Equal("High", System.Text.Json.JsonSerializer.Deserialize<ClientSettings>("{}")!.GraphicsQuality);
            Assert.Equal(PictureQuality.Medium, Pictures.ParseQuality(" MEDIUM "));
            Assert.Null(Pictures.ParseQuality("ultra"));

            int saved = 0;
            Pictures.Quality = PictureQuality.High;
            Assert.Equal($"Graphics quality {Pictures.Describe(PictureQuality.Low)}.",
                         ClientGameSession.GraphicsCommand(new[] { "quality", "LOW" }, () => saved++));
            Assert.Equal(PictureQuality.Low, Pictures.Quality);
            Assert.Equal($"Graphics quality {Pictures.Describe(PictureQuality.Low)}.",
                         ClientGameSession.GraphicsCommand(new[] { "quality" }, () => saved++));
            Assert.Equal("Say /graphics quality low, medium or high.",
                         ClientGameSession.GraphicsCommand(new[] { "quality", "ultra" }, () => saved++));
            Assert.Equal(1, saved);

            new ClientSettings().Save(path);
            Assert.Equal("Low", ClientSettings.Load(path).GraphicsQuality);
            var loaded = ClientSettings.Load(path);
            loaded.GraphicsQuality = "ultra";   // an unknown word falls back to High
            loaded.ApplyNavigationAids();
            Assert.Equal(PictureQuality.High, Pictures.Quality);
        }
        finally
        {
            Pictures.Quality = was;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void High_quality_is_todays_picture_knob_for_knob()
    {
        var high = Pictures.Knobs(PictureQuality.High);
        Assert.Equal(LampField.Drawn, high.ShadowedLamps);
        Assert.Equal(2048u, high.SunShadowMap);
        Assert.Equal(4u, high.SunCascades);
        Assert.Equal(80f, high.SunFarMetres);
        Assert.True(high.AmbientOcclusion);
        Assert.True(high.CarBeamShadows);

        var medium = Pictures.Knobs(PictureQuality.Medium);
        Assert.Equal(6, medium.ShadowedLamps);
        Assert.Equal(2048u, medium.SunShadowMap);
        Assert.Equal(2u, medium.SunCascades);
        Assert.Equal(60f, medium.SunFarMetres);
        Assert.True(medium.AmbientOcclusion);
        Assert.False(medium.CarBeamShadows);

        var low = Pictures.Knobs(PictureQuality.Low);
        Assert.Equal(0, low.ShadowedLamps);
        Assert.Equal(1024u, low.SunShadowMap);
        Assert.Equal(1u, low.SunCascades);
        Assert.Equal(40f, low.SunFarMetres);
        Assert.False(low.AmbientOcclusion);
        Assert.False(low.CarBeamShadows);
    }

    [Fact]
    public void Shadows_keep_the_lamps_that_light_the_eye_most()
    {
        // LampField.Choose draws the lamp whose pool sends the eye most light first, so the first few are the ones
        // that light the eye's surroundings most.
        var near = new LampField.Fixture(1, "lights_corridor", new Vector3(1f, 1.5f, 0f), Quaternion.Identity, new Vector3(2f, 3f, 2f));
        var far = new LampField.Fixture(2, "lights_corridor", new Vector3(8f, 1.5f, 0f), Quaternion.Identity, new Vector3(2f, 3f, 2f));
        var field = LampField.From(new[] { near, far });
        var lit = field.Choose(new Vector3(0.5f, 1.6f, 0f), 20, false, null);
        Assert.Equal(new[] { 1, 2 }, lit.Lamps.Select(l => l.Id));
        Assert.Equal(new[] { 1 }, ClientGraphicsSystem.ShadowedLamps(lit.Lamps, lit.Faint, 1));
        Assert.True(ClientGraphicsSystem.ShadowedLamps(lit.Lamps, lit.Faint, 6).SetEquals(new[] { 1, 2 }));
        Assert.Empty(ClientGraphicsSystem.ShadowedLamps(lit.Lamps, lit.Faint, 0));
        // A faint lamp keeps no map and does not take a place from the next one.
        Assert.Equal(new[] { 2 }, ClientGraphicsSystem.ShadowedLamps(lit.Lamps, new HashSet<int> { 1 }, 1));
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

/// <summary>The classes that set the process-wide <see cref="Pictures.On"/> switch run one at a time.</summary>
[CollectionDefinition(nameof(PicturesSwitch), DisableParallelization = true)]
public sealed class PicturesSwitch
{
}
