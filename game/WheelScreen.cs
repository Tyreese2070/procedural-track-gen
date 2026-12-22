using System.Globalization;
using Godot;
using TrackGen.Core.Vehicle;

namespace TrackGen.Game;

/// <summary>What the little screen on the steering wheel shows: shift lights, gear, speed, lap time and charge of the pedals.</summary>
public partial class WheelScreen : Control
{
    public static readonly Vector2I Pixels = new(320, 184);

    private CarState _state;
    private LapTimer? _timer;

    public void Set(in CarState state, LapTimer? timer)
    {
        (_state, _timer) = (state, timer);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Pixels), new Color("050709"));
        double revs = _state.Revs / Car.MaxRevs;
        for (int i = 0; i < 12; i++)
        {
            bool on = revs > 0.62 + (i * 0.03);
            var colour = i < 5 ? new Color("35d06a") : i < 9 ? new Color("ff3b3b") : new Color("5b8cff");
            DrawRect(new Rect2(8 + (i * 25.6f), 8, 21, 15), on ? colour : colour.Darkened(0.82f));
        }

        Write(_state.Gear < 0 ? "R" : _state.Gear == 0 ? "N" : $"{_state.Gear}", new Vector2(160, 124), 100, Colors.White);
        Write($"{_state.Speed * 3.6:F0}", new Vector2(58, 80), 40, Colors.White);
        Write("KM/H", new Vector2(58, 102), 15, new Color("8b95a1"));
        Write(_timer?.Best is { } best ? Time(best.Time) : "-:--.-", new Vector2(262, 80), 26, new Color("b58cff"));
        Write("BEST", new Vector2(262, 102), 15, new Color("8b95a1"));
        Write(_timer is { Running: true } t ? Time(t.Current) : "OUT LAP", new Vector2(160, 170), 34, _timer is { Running: true, Valid: false } ? new Color("ff5a5a") : new Color("ffd23f"));
        DrawRect(new Rect2(8, 176 - (60 * (float)_state.Brake), 10, 60 * (float)_state.Brake), new Color("ff3b3b"));
        DrawRect(new Rect2(302, 176 - (60 * (float)_state.Throttle), 10, 60 * (float)_state.Throttle), new Color("35d06a"));
    }

    private static string Time(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"m\:ss\.f", CultureInfo.InvariantCulture);

    private void Write(string text, Vector2 at, int size, Color colour)
    {
        var font = ThemeDB.FallbackFont;
        float wide = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        DrawString(font, at - new Vector2(wide / 2, 0), text, HorizontalAlignment.Left, -1, size, colour);
    }
}
