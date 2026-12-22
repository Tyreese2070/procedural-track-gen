using Godot;

namespace TrackGen.Game;

/// <summary>The controller in use. Handles plugging in, unplugging and changing device numbers.</summary>
internal static class Pad
{
    private static int _device = -1;

    public static bool Connected => _device >= 0;

    /// <summary>Call once per frame.</summary>
    public static void Refresh()
    {
        var found = Input.GetConnectedJoypads();
        if (!found.Contains(_device))
        {
            _device = found.Count > 0 ? found[0] : -1;
        }
    }

    public static bool Pressed(JoyButton button) => Connected && Input.IsJoyButtonPressed(_device, button);

    /// <summary>Reads a stick or trigger. A higher curve gives finer control near the middle.</summary>
    public static float Axis(JoyAxis axis, float deadZone, float curve)
    {
        float v = Connected ? Input.GetJoyAxis(_device, axis) : 0, size = Math.Min(1, Math.Abs(v));
        return size < deadZone ? 0 : Math.Sign(v) * Mathf.Pow((size - deadZone) / (1 - deadZone), curve);
    }
}
