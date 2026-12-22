using Godot;

namespace TrackGen.Game;

public enum TimeOfDay
{
    Midday,
    Evening,
    Overcast,
}

/// <summary>
/// Sky, sun and haze. The skies are photos with the sun dimmed, and the sun's direction, colour and strength here were
/// measured from those photos by tools/blender/prepare_skies.py, so shadows always match the sky.
/// </summary>
public partial class Daylight : Node3D
{
    private readonly DirectionalLight3D _sun = new() { DirectionalShadowBlendSplits = true, ShadowBias = 0.03f, ShadowNormalBias = 1.2f };
    private readonly PanoramaSkyMaterial _panorama = new();
    private readonly Godot.Environment _environment;

    public Daylight()
    {
        _environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _panorama, RadianceSize = Sky.RadianceSizeEnum.Size256 },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            AdjustmentEnabled = true,
            AdjustmentContrast = 1.14f,
            AdjustmentSaturation = 1.1f,
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Exponential,
            FogSkyAffect = 0,
            FogAerialPerspective = 0.6f,
            SsaoRadius = 1.2f,
            SsaoIntensity = 1.6f,
        };
        AddChild(new WorldEnvironment { Environment = _environment });
        AddChild(_sun);
    }

    /// <summary>The same light without the finishing touches, for pictures inside the picture.</summary>
    public Godot.Environment Plain { get; } = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Sky,
        AmbientLightSource = Godot.Environment.AmbientSource.Sky,
        TonemapMode = Godot.Environment.ToneMapper.Linear,
        FogEnabled = true,
        FogMode = Godot.Environment.FogModeEnum.Exponential,
        FogSkyAffect = 0,
        FogAerialPerspective = 0.6f,
    };

    public void Show(TimeOfDay time)
    {
        var look = time switch
        {
            TimeOfDay.Evening => new Look("evening", 0.6001f, 11, new Color(1, 0.8f, 0.52f), 3.0f, new Color(0.95f, 0.86f, 0.72f), 0.8f, 0.00007f, 0.6f),
            TimeOfDay.Overcast => new Look("overcast", 0.6612f, 50, new Color(0.93f, 0.96f, 1), 0.35f, new Color(0.68f, 0.72f, 0.8f), 0.72f, 0.00016f, 8),
            _ => new Look("midday", 0.5952f, 47.9f, new Color(1, 0.98f, 0.91f), 1.75f, new Color(0.46f, 0.52f, 0.62f), 0.92f, 0.00007f, 0.5f),
        };
        _panorama.Panorama = GD.Load<Texture2D>($"res://Assets/skies/{look.Sky}.hdr");
        float around = look.Across * Mathf.Tau, up = Mathf.DegToRad(look.Height);
        var towards = new Vector3(Mathf.Sin(around) * Mathf.Cos(up), Mathf.Sin(up), -Mathf.Cos(around) * Mathf.Cos(up));
        _sun.Basis = Basis.LookingAt(-towards);
        PlantView.SetSun(towards);
        _sun.LightColor = look.Colour;
        _sun.LightEnergy = look.Strength;
        _sun.LightAngularDistance = look.Softness;
        _environment.FogLightColor = look.Haze;
        _environment.FogDensity = look.Thickness;
        (Plain.Sky, Plain.FogLightColor, Plain.FogDensity) = (_environment.Sky, look.Haze, look.Thickness);
        _environment.TonemapExposure = look.Exposure;
    }

    public void SetQuality(Quality quality)
    {
        _sun.ShadowEnabled = quality != Quality.Low;
        _sun.DirectionalShadowMode = quality == Quality.High
            ? DirectionalLight3D.ShadowMode.Parallel4Splits
            : DirectionalLight3D.ShadowMode.Parallel2Splits;
        _sun.DirectionalShadowMaxDistance = quality == Quality.High ? 420 : 220;
        _environment.SsaoEnabled = quality != Quality.Low;
        _environment.GlowEnabled = quality != Quality.Low;
        _environment.GlowIntensity = 0.35f;
        _environment.GlowBloom = 0.02f;
        RenderingServer.DirectionalShadowAtlasSetSize(quality == Quality.High ? 4096 : 3072, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(
            quality == Quality.High ? RenderingServer.ShadowQuality.SoftMedium : RenderingServer.ShadowQuality.SoftLow);
        RenderingServer.EnvironmentSetSsaoQuality(
            quality == Quality.High ? RenderingServer.EnvironmentSsaoQuality.High : RenderingServer.EnvironmentSsaoQuality.Low, true, 0.5f, 2, 50, 300);
    }

    /// <param name="Sky">The photo's file name.</param>
    /// <param name="Across">Where the sun is across the photo, from 0 to 1.</param>
    /// <param name="Height">Degrees above the horizon.</param>
    /// <param name="Colour">Sunlight.</param>
    /// <param name="Strength">Sunlight.</param>
    /// <param name="Haze">The colour far things fade to.</param>
    /// <param name="Exposure">Like a camera's.</param>
    /// <param name="Thickness">Of the haze.</param>
    /// <param name="Softness">Of shadow edges: the sun's size in degrees.</param>
    private sealed record Look(
        string Sky, float Across, float Height, Color Colour, float Strength, Color Haze, float Exposure, float Thickness, float Softness);
}
