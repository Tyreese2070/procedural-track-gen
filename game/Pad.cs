using Godot;

namespace TrackGen.Game;

/// <summary>The controller in use. Handles plugging in, unplugging and changing device numbers.</summary>
internal static class Pad
{
    // Rumble is sent in short overlapping bursts, so it always stops by itself if the program does.
    private const float Burst = 0.25f;
    private const ulong Gap = 40;

    private static int _device = -1;
    private static ulong _lastRumble;
    private static bool _rumbling;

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

    /// <param name="fine">Light, fast buzz from 0 to 1.</param>
    /// <param name="deep">Heavy, slow rumble from 0 to 1.</param>
    public static void Vibrate(float fine, float deep)
    {
        if (!Connected)
        {
            return;
        }

        ulong now = Time.GetTicksMsec();
        if (fine < 0.02f && deep < 0.02f)
        {
            if (_rumbling)
            {
                Input.StopJoyVibration(_device);
                _rumbling = false;
            }
        }
        else if (now - _lastRumble >= Gap)
        {
            Input.StartJoyVibration(_device, Math.Min(fine, 1), Math.Min(deep, 1), Burst);
            (_lastRumble, _rumbling) = (now, true);
        }
    }

    /// <summary>Reads a stick or trigger. A higher curve gives finer control near the middle.</summary>
    public static float Axis(JoyAxis axis, float deadZone, float curve)
    {
        float v = Connected ? Input.GetJoyAxis(_device, axis) : 0, size = Math.Min(1, Math.Abs(v));
        return size < deadZone ? 0 : Math.Sign(v) * Mathf.Pow((size - deadZone) / (1 - deadZone), curve);
    }
}
