using Godot;
using TrackGen.Core.Sound;
using TrackGen.Core.Vehicle;

namespace TrackGen.Game;

/// <summary>Plays the car's sound through the normal speakers.</summary>
public partial class CarAudio : AudioStreamPlayer
{
    // Seconds of sound that wait to be played. Less follows the car faster, but gaps appear on a slow frame.
    private const float Queue = 0.06f;
    private const double FadeTime = 0.3;

    private readonly CarSound _sound = new();
    private float[] _left = [];
    private float[] _right = [];
    private Vector2[] _pairs = [];
    private double _fading;

    public CarAudio() => Stream = new AudioStreamGenerator { MixRate = CarSound.Rate, BufferLength = Queue };

    /// <summary>Loudness from 0 to 1.</summary>
    public double Loudness { get; set; } = 0.7;

    public EngineVoice Voice
    {
        get => _sound.Voice;
        set => _sound.Voice = value;
    }

    public bool Muted { get; set; }

    /// <summary>How often the speakers ran out of sound, for checks.</summary>
    public int Gaps => Playing && GetStreamPlayback() is AudioStreamGeneratorPlayback p ? p.GetSkips() : 0;

    /// <summary>Call every frame while driving.</summary>
    public void Follow(Car car, double exhaust, double whine)
    {
        _sound.Set(SoundInput.From(car, exhaust, whine), Muted ? 0 : Loudness * Loudness);
        _fading = FadeTime;
        if (!Playing)
        {
            Play();
            Fill();
        }
    }

    public override void _Process(double delta)
    {
        if (!Playing)
        {
            return;
        }

        _fading -= delta;
        if (_fading < FadeTime / 2)
        {
            _sound.Set(default, 0); // nobody is driving any more
        }

        if (_fading <= 0)
        {
            Stop();
            return;
        }

        Fill();
    }

    private void Fill()
    {
        var output = (AudioStreamGeneratorPlayback)GetStreamPlayback();
        int free = output.GetFramesAvailable();
        if (free == 0)
        {
            return;
        }

        if (_left.Length != free)
        {
            Array.Resize(ref _left, free);
            Array.Resize(ref _right, free);
            Array.Resize(ref _pairs, free);
        }

        _sound.Render(_left, _right);
        for (int i = 0; i < free; i++)
        {
            _pairs[i] = new Vector2(_left[i], _right[i]);
        }

        output.PushBuffer(_pairs);
    }
}
