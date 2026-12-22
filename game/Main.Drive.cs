using Godot;
using TrackGen.Core.Sound;
using TrackGen.Core.Storage;

namespace TrackGen.Game;

/// <summary>Switching between the free camera and driving, and saving and opening tracks.</summary>
public partial class Main
{
    private const string DriveHelp =
        "R2 or W: throttle    L2 or S: brake, then reverse\nLeft stick or A/D: steer    Square or C: camera\n" +
        "Triangle or Backspace: back onto the track\nCreate or R: restart    Options or Esc: stop driving\nD-pad down or Tab: edit here    M: sound on or off    V: engine sound\n";

    private const double HelpTime = 12;

    private double _driveTime;

    private static string TrackFolder =>
        Path.Combine(OS.GetSystemDir(OS.SystemDir.Documents), "Track Generator");

    private void StartDriving() => StartDriving(null);

    private void StartDriving(double? at)
    {
        if (_view.Model is null || _drive.Active)
        {
            return;
        }

        GetViewport().GuiReleaseFocus();
        _drive.Begin(_view.Model, at);
        _driveTime = 0;
        ShowMode(driving: true);
    }

    private void StopDriving()
    {
        if (_drive.Active)
        {
            _drive.End();
            _camera.MakeCurrent();
            _camera.MoveOver(_drive.State.X, _drive.State.Y);
            ShowMode(driving: false);
        }
    }

    private void ShowMode(bool driving)
    {
        _panel.Visible = !driving && !_editor.Active && !Testing;
        _testPanel.Visible = !driving && Testing;
        _editor.Visible = _editPanel.Visible = !driving && _editor.Active;
        _camera.ProcessMode = driving || Testing ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        _map.Visible = driving || !_editor.Active; // it would cover corners you want to drag
        _map.Camera = driving ? _drive.Camera : _camera;
        _map.MouseFilter = driving ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
    }

    private void OnDriveKey(Key key)
    {
        switch (key)
        {
            case Key.C:
                _drive.NextView();
                break;
            case Key.M:
                _drive.Audio.Muted = !_drive.Audio.Muted;
                break;
            case Key.V:
                NextVoice();
                break;
            case Key.Backspace:
                _drive.ResetToTrack();
                break;
            case Key.R:
                _drive.Restart();
                break;
            case Key.Escape:
                LeaveCar();
                break;
            case Key.Tab when !Testing:
                EditHere();
                break;
            case Key.G:
                MarkCorner(liked: true);
                break;
            case Key.B:
                MarkCorner(liked: false);
                break;
        }
    }

    private void OnDriveButton(JoyButton button)
    {
        switch (button)
        {
            case JoyButton.X:
                _drive.NextView();
                break;
            case JoyButton.Y:
                _drive.ResetToTrack();
                break;
            case JoyButton.Back:
                _drive.Restart();
                break;
            case JoyButton.Start:
                LeaveCar();
                break;
            case JoyButton.DpadDown when !Testing:
                EditHere();
                break;
            case JoyButton.DpadRight:
                MarkCorner(liked: true);
                break;
            case JoyButton.DpadLeft:
                MarkCorner(liked: false);
                break;
        }
    }

    /// <summary>Tries another engine sound without leaving the car.</summary>
    private void NextVoice()
    {
        var voice = (EngineVoice)(((int)_drive.Audio.Voice + 1) % Enum.GetValues<EngineVoice>().Length);
        _drive.Audio.Voice = _panel.Voice = voice;
        Remember("sound", "voice", (int)voice);
        _hud.Announce($"Engine sound: {voice}");
    }

    private void AskSave()
    {
        if (_view.Model is { } model && TrackFile.CanSave(model.Track))
        {
            string name = string.Concat(model.Track.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            AskFile(FileDialog.FileModeEnum.SaveFile, name + TrackFile.Extension, SaveTrack);
        }
    }

    private void AskOpen() => AskFile(FileDialog.FileModeEnum.OpenFile, "", OpenTrack);

    private void AskFile(FileDialog.FileModeEnum mode, string name, Action<string> chosen)
    {
        try
        {
            Directory.CreateDirectory(TrackFolder);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning(problem.Message); // the dialog then opens wherever Windows likes
        }

        var dialog = new FileDialog
        {
            UseNativeDialog = true,
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = mode,
            Filters = [$"*{TrackFile.Extension};Tracks"],
            CurrentDir = TrackFolder,
            CurrentFile = name,
        };
        dialog.FileSelected += path =>
        {
            chosen(path);
            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree;
        AddChild(dialog);
        dialog.PopupCentered(new Vector2I(900, 600));
    }

    private void SaveTrack(string path)
    {
        if (_view.Model is not { } model)
        {
            return;
        }

        if (!path.EndsWith(TrackFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            path += TrackFile.Extension;
        }

        try
        {
            TrackFile.Save(model.Track, path);
            Say($"Saved as {Path.GetFileName(path)}.");
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            Say($"Could not save: {problem.Message}");
        }
    }

    private void OpenTrack(string path) => Show(_ => TrackFile.Load(path), spa: false, opened: true);
}
