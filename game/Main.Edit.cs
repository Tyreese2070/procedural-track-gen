using Godot;
using TrackGen.Core.Editing;
using TrackGen.Core.Storage;
using TrackGen.Core.Track;

namespace TrackGen.Game;

/// <summary>Switching to and from editing, and rebuilding the track after every edit.</summary>
public partial class Main
{
    private const string EditHelp =
        "Drag a circle: move a corner    Drag a diamond: move a straight    Drag the ground: pan    Wheel: zoom    Right mouse: look    WASD: fly\n" +
        "Tab: drive from here    Ctrl+Z / Ctrl+Y: undo / redo    Del: remove    L or Shift+click: lock    PgUp / PgDn: raise / lower    F: overview    Esc: done";

    private static readonly Lock LastEditLock = new();

    private bool _overviewNext;

    private static string LastEditFile => ProjectSettings.GlobalizePath(
        OS.GetCmdlineUserArgs().Contains("--editing") ? "user://last-edit-check.track" : "user://last-edit.track"); // checks never touch real edits

    private void BuildEditor()
    {
        _panel.HasLastEdit = File.Exists(LastEditFile);
        _panel.LastEditPressed += () => OpenTrack(LastEditFile);
        _editPanel.Position = new Vector2(16, 16);
        _editPanel.DonePressed += FinishEditing;
        _editPanel.DrivePressed += DriveHere;
        _editPanel.SavePressed += AskSave;
        _editPanel.RegeneratePressed += Regenerate;
        _editPanel.DrawPressed += _editor.StartDrawing;
        _editor.Edited += design => Show(_ => DesignBuilder.Build(design), spa: false, edited: true);
        _editor.Drawn += CleanDrawing;
    }

    private void StartEditing()
    {
        if (_view.Model is not { } model || _editor.Active || DesignBuilder.FromTrack(model.Track) is not { } design)
        {
            return;
        }

        StopDriving();
        GetViewport().GuiReleaseFocus();
        _editor.Begin(design, model);
        _camera.Editing = true;
        ShowMode(driving: false);
    }

    private void FinishEditing()
    {
        if (_editor.Active)
        {
            _editor.End();
            _camera.Editing = false;
            ShowMode(_drive.Active);
        }
    }

    /// <summary>From driving straight to editing, at the place where the car is.</summary>
    private void EditHere()
    {
        double at = _drive.Distance;
        StopDriving();
        StartEditing();
        _editor.SelectNear(at);
    }

    private void DriveHere()
    {
        if (_editor.Busy)
        {
            Say("Still building the last change. Try again in a moment.");
            return;
        }

        double from = _editor.DriveFrom();
        _editor.StopTool();
        StartDriving(from);
    }

    private bool OnEditKey(InputEventKey key)
    {
        switch (key.PhysicalKeycode)
        {
            case Key.Z when key.CtrlPressed && key.ShiftPressed:
            case Key.Y when key.CtrlPressed:
                _editor.Redo();
                break;
            case Key.Z when key.CtrlPressed:
                _editor.Undo();
                break;
            case Key.S when key.CtrlPressed:
                AskSave();
                break;
            case Key.Delete:
                _editor.RemoveSelected();
                break;
            case Key.L:
                _editor.ToggleLock();
                break;
            case Key.Pageup:
                _editor.Raise(1);
                break;
            case Key.Pagedown:
                _editor.Raise(-1);
                break;
            case Key.Tab:
            case Key.Enter:
                DriveHere();
                break;
            case Key.Escape:
                if (!_editor.StopTool())
                {
                    FinishEditing();
                }

                break;
            case Key.N:
                break; // would throw the edit away
            default:
                return false;
        }

        return true;
    }

    private async void Regenerate()
    {
        var design = _editor.Design;
        if (!SectionGenerator.CanRegenerate(design))
        {
            Say("Leave at least two corners in a row unlocked.");
            return;
        }

        Say("Looking for a new layout...");
        string seed = GD.Randi().ToString();
        var next = await Task.Run(() => SectionGenerator.Regenerate(design, seed));
        if (!_editor.Active || !ReferenceEquals(design, _editor.Design))
        {
            return; // something else changed meanwhile
        }

        Say(next is null ? "Nothing fits there. Unlock another corner, or try again." : "");
        if (next is not null)
        {
            _editor.Commit(next);
        }
    }

    private async void CleanDrawing(IReadOnlyList<MapPoint> line)
    {
        var weights = _panel.Weights;
        string seed = (GD.Randi() % 1_000_000).ToString();
        try
        {
            var design = await Task.Run(() => SketchCleaner.Clean(line, weights, seed));
            if (_editor.Drawing)
            {
                _editor.FinishDrawing(design);
                _overviewNext = true;
            }
        }
        catch (ArgumentException problem)
        {
            _editor.RejectDrawing(problem.Message);
        }
    }

    /// <summary>Every edit is kept, so nothing is lost if the program closes.</summary>
    private void KeepLastEdit(Circuit track)
    {
        if (_overviewNext)
        {
            _overviewNext = false;
            _camera.Overview();
        }

        Task.Run(() =>
        {
            try
            {
                lock (LastEditLock)
                {
                    TrackFile.Save(track, LastEditFile);
                }
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                GD.PushWarning(problem.Message);
            }
        });
        _panel.HasLastEdit = true;
    }

    private void Say(string text)
    {
        if (Testing)
        {
            _testPanel.Say(text);
        }
        else if (_editor.Active)
        {
            _editor.Say(text);
        }
        else
        {
            _panel.ShowNote(text);
        }
    }
}
