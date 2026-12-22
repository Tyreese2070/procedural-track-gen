using System.Globalization;
using Godot;
using TrackGen.Core.Vehicle;

namespace TrackGen.Game;

/// <summary>Speed, gear, revs, pedals and lap times while driving.</summary>
public partial class DriveHud : Control
{
    private static readonly Color Grey = new("8b929c");
    private static readonly Color Green = new("3ecf6b");
    private static readonly Color Red = new("e5484d");
    private static readonly Color Amber = new("ffb04a");

    private const double AnnounceTime = 5;

    private readonly DriveMode _drive;
    private string _announcement = "";
    private double _announceLeft;

    public DriveHud(DriveMode drive)
    {
        _drive = drive;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>One line that stays at the top of the screen.</summary>
    public string Headline { get; set; } = "";

    /// <summary>Shows a message for a few seconds.</summary>
    public void Announce(string text) => (_announcement, _announceLeft) = (text, AnnounceTime);

    public override void _Process(double delta)
    {
        _announceLeft -= delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_drive.Active && _drive.Timer is { } timer)
        {
            DrawCar(_drive.State);
            if (_drive.Limiter)
            {
                Write("PIT LIMITER", new Vector2(Size.X / 2, Size.Y - 150), 18, Amber);
            }

            DrawTimes(timer);
            if (_drive.Recorder is not null)
            {
                DrawMessages();
            }

            if (_drive.Paused)
            {
                Write("Controller disconnected. Reconnect it, or use the keyboard, to carry on.", new Vector2(Size.X / 2, Size.Y * 0.4f), 22, Amber);
            }
        }
    }

    private void DrawMessages()
    {
        var font = ThemeDB.FallbackFont;
        float y = 16;
        foreach (var (text, size) in new[] { (Headline, 15), (_announceLeft > 0 ? _announcement : "", 20) })
        {
            if (text.Length > 0)
            {
                float wide = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X + 28, high = size + 16;
                DrawStyleBox(Ui.PanelStyle(), new Rect2((Size.X - wide) / 2, y, wide, high));
                Write(text, new Vector2(Size.X / 2, y + (high / 2) + (size * 0.36f)), size, Colors.White);
                y += high + 6;
            }
        }
    }

    private static string Time(double seconds) =>
        TimeSpan.FromSeconds(seconds).ToString(@"m\:ss\.fff", CultureInfo.InvariantCulture);

    private void DrawCar(CarState s)
    {
        var corner = new Vector2((Size.X / 2) - 150, Size.Y - 136);
        DrawStyleBox(Ui.PanelStyle(), new Rect2(corner, new Vector2(300, 116)));

        float revs = (float)(s.Revs / Car.MaxRevs);
        DrawRect(new Rect2(corner + new Vector2(16, 14), new Vector2(268, 8)), new Color("2a2f36"));
        DrawRect(new Rect2(corner + new Vector2(16, 14), new Vector2(268 * revs, 8)), revs > 0.95f ? Red : revs > 0.85f ? Amber : Green);

        Write(s.Gear < 0 ? "R" : s.Gear.ToString(), corner + new Vector2(150, 78), 48, Colors.White);
        Write($"{s.Speed * 3.6:F0}", corner + new Vector2(72, 70), 34, Colors.White);
        Write("km/h", corner + new Vector2(72, 92), 13, Grey);
        Pedal(corner + new Vector2(220, 34), s.Brake, Red);
        Pedal(corner + new Vector2(246, 34), s.Throttle, Green);
    }

    private void Pedal(Vector2 at, double amount, Color colour)
    {
        DrawRect(new Rect2(at, new Vector2(14, 66)), new Color("2a2f36"));
        float high = 66 * (float)amount;
        DrawRect(new Rect2(at + new Vector2(0, 66 - high), new Vector2(14, high)), colour);
    }

    private void DrawTimes(LapTimer t)
    {
        var corner = new Vector2(16, 16);
        DrawStyleBox(Ui.PanelStyle(), new Rect2(corner, new Vector2(270, 172)));
        Line(corner, 0, "Lap", t.Running ? Time(t.Current) : "starts at the line", t.Running && !t.Valid ? Red : Colors.White);

        // In the first sector, keep showing how the last lap went.
        var sectors = t.Running && t.Sector > 0 ? t.Splits : t.Last?.Sectors ?? [];
        for (int i = 0; i < LapTimer.Sectors; i++)
        {
            bool done = i < sectors.Count && sectors[i] > 0;
            var colour = !done ? Grey : t.Best is null || sectors[i] <= t.Best.Sectors[i] ? Green : Amber;
            Write(done ? sectors[i].ToString("F3", CultureInfo.InvariantCulture) : $"S{i + 1}", corner + new Vector2(54 + (i * 81), 66), 15, colour);
        }

        Line(corner, 2, "Last", t.Last is null ? "-" : Time(t.Last.Time), t.Last is { Valid: false } ? Red : Colors.White);
        Line(corner, 3, "Best", t.Best is null ? "-" : Time(t.Best.Time), Colors.White);
        if (_drive.OffTrack)
        {
            Write("Off track", corner + new Vector2(135, 156), 15, Red);
        }
        else if (t.Running && !t.Valid)
        {
            Write("Lap does not count", corner + new Vector2(135, 156), 15, Red);
        }
    }

    private void Line(Vector2 corner, int row, string name, string value, Color colour)
    {
        var font = ThemeDB.FallbackFont;
        float y = corner.Y + 34 + (row * 31);
        DrawString(font, new Vector2(corner.X + 16, y), name, HorizontalAlignment.Left, -1, 15, Grey);
        DrawString(font, new Vector2(corner.X + 16, y), value, HorizontalAlignment.Right, 238, 19, colour);
    }

    /// <summary>Writes text centred on a point.</summary>
    private void Write(string text, Vector2 at, int size, Color colour)
    {
        var font = ThemeDB.FallbackFont;
        float wide = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        DrawString(font, at - new Vector2(wide / 2, 0), text, HorizontalAlignment.Left, -1, size, colour);
    }
}
