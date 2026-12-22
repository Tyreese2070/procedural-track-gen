using Godot;

namespace TrackGen.Game;

/// <summary>Shared look of the panels. Controls never take keyboard focus, so the flying keys always work.</summary>
internal static class Ui
{
    private const int FontSize = 14;

    public static StyleBoxFlat PanelStyle()
    {
        var style = new StyleBoxFlat { BgColor = new Color(0.07f, 0.08f, 0.1f, 0.86f) };
        style.SetContentMarginAll(15);
        style.SetCornerRadiusAll(8);
        return style;
    }

    public static StyleBoxFlat ButtonStyle(string colour)
    {
        var style = new StyleBoxFlat { BgColor = new Color(colour) };
        style.SetContentMarginAll(7);
        style.SetCornerRadiusAll(5);
        return style;
    }

    public static Label Text(string text, int size = FontSize, string colour = "e8eaed")
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color(colour));
        return label;
    }

    public static Button Button(string text, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", FontSize);
        button.Pressed += pressed;
        return button;
    }

    public static CheckBox Check(string text, bool on, Action<bool> changed)
    {
        var box = new CheckBox { Text = text, ButtonPressed = on, FocusMode = Control.FocusModeEnum.None };
        box.AddThemeFontSizeOverride("font_size", FontSize);
        box.Toggled += now => changed(now);
        return box;
    }

    /// <summary>Two controls side by side, each taking half the width.</summary>
    public static HBoxContainer Pair(Control left, Control right)
    {
        var row = new HBoxContainer();
        left.SizeFlagsHorizontal = right.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(left);
        row.AddChild(right);
        return row;
    }

    /// <summary>A label and a slider on one row.</summary>
    public static HBoxContainer Slider(string text, double value, double min, double max, double step, Action<double> changed)
    {
        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = value,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(130, 0),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        slider.ValueChanged += v => changed(v);
        var label = Text(text);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var row = new HBoxContainer();
        row.AddChild(label);
        row.AddChild(slider);
        return row;
    }

    /// <summary>A labelled drop-down with one entry per enum value.</summary>
    public static HBoxContainer Choice<T>(string text, T selected, Action<T> changed, Func<T, string>? name = null)
        where T : struct, Enum
    {
        T[] values = Enum.GetValues<T>();
        var list = new OptionButton { FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(130, 0) };
        list.AddThemeFontSizeOverride("font_size", FontSize);
        foreach (T value in values)
        {
            list.AddItem(name?.Invoke(value) ?? value.ToString());
        }

        list.Selected = Array.IndexOf(values, selected);
        list.ItemSelected += i => changed(values[i]);

        var label = Text(text);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var row = new HBoxContainer();
        row.AddChild(label);
        row.AddChild(list);
        return row;
    }
}
