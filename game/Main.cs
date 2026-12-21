using Godot;
using TrackGen.Core.Generation;

namespace TrackGen.Game;

/// <summary>Stage 1 placeholder: an empty 3D scene that proves the game can use the core library.</summary>
public partial class Main : Node3D
{
    public override void _Ready()
    {
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            },
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 35, 0), ShadowEnabled = true });
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(400, 400) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("6d8c4c"), Roughness = 1 },
        });

        var camera = new Camera3D { Position = new Vector3(0, 12, 40) };
        AddChild(camera);
        camera.LookAt(new Vector3(0, 2, 0));

        var random = new SeededRandom("stage 1");
        var label = new Label { Text = $"Track Generator: core library connected ({random.Next():F4})", Position = new Vector2(24, 20) };
        label.AddThemeFontSizeOverride("font_size", 22);
        AddChild(label);
        GD.Print(label.Text);

        // Used by automated checks: Main.tscn -- --screenshot=C:/path/image.png
        string? shot = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--screenshot=", StringComparison.Ordinal));
        if (shot is not null)
        {
            SaveScreenshot(shot["--screenshot=".Length..]);
        }
    }

    private async void SaveScreenshot(string path)
    {
        for (int i = 0; i < 10; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }

        Error result = GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"Screenshot: {result}");
        GetTree().Quit(result == Error.Ok ? 0 : 1);
    }
}
