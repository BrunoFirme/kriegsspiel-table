using System;
using System.IO;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Core;

namespace KTable.App;

sealed class ItemMenu
{
    readonly TitleScreen _t;
    readonly Main _main;
    readonly IPlatform _platform;

    public ItemMenu(TitleScreen t, Main main, IPlatform platform)
    {
        _t = t;
        _main = main;
        _platform = platform;
    }

    Library Lib => _t.Shelf.Lib;

    const int NewFolderRow = 1999, RenameRow = 6, PictureRow = 7, MapPictureRow = 8, DuplicateRow = 9;
    const string CopySuffix = " copy";

    void Duplicate(string folder, string name, string typed)
    {
        if (InUse.BeingReplaced(folder) is { } what) { _t.Status.Fail($"{name} {what}: try again once that has finished."); return; }
        var shelf = _t.Shelf;
        var filedIn = Lib.FolderOf(false, Path.GetFileName(folder));
        _t.Status.Text = $"Duplicating {name}…";
        System.Threading.Tasks.Task.Run(() => ScenarioFolder.Duplicate(folder, typed)).ContinueWith(t => Callable.From(() =>
        {
            if (Assets.Quitting || !GodotObject.IsInstanceValid(_main)) return;
            if (t.IsCompletedSuccessfully && filedIn.Length > 0) Lib.MoveInto(false, filedIn, shelf.Present(false).Append(t.Result).Distinct().ToList(), new[] { t.Result });
            if (_t.Root == null) return;
            if (t.IsCompletedSuccessfully)
            {
                _main.RebuildLobby();
                _t.Status.Text = $"{name} is duplicated as {typed.Trim()}.";
            }
            else _t.Status.Fail($"Could not duplicate {name}: {t.Exception?.InnerException?.Message ?? "it failed"}");
        }).CallDeferred());
    }

    void Change(string folder, string name, Func<string> change)
    {
        _main.CancelOpening();
        string told;
        if (InUse.BeingReplaced(folder) is { } what) told = $"{name} {what}: try again once that has finished.";
        else
        {
            try { told = change(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
            {
                told = $"Could not change {name}: {e.Message}";
            }
        }
        _main.RebuildLobby();
        _t.Status.Text = told;
    }

    void ChoosePicture(string folder, string name)
    {
        var fd = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, Title = $"Picture for {name}",
            Filters = new[] { "*.png, *.jpg, *.jpeg, *.webp, *.bmp ; Pictures" }, Size = Ui.PxI(820, 520),
        };
        FileBrowser.Fit(fd);
        _main.AddChild(fd);
        fd.FileSelected += f => Change(folder, name, () =>
        {
            if (ScenarioCards.Fitted(f, ScenarioFolder.PictureWidth) is not { } img) return $"{Path.GetFileName(f)} cannot be read as a picture.";
            ScenarioFolder.SetPicture(folder, img.SavePngToBuffer());
            return $"{name} shows {Path.GetFileName(f)}.";
        });
        fd.PopupCentered();
        Ui.FreeOnClose(fd);
    }

    public void Open(Vector2 at, PackageStore store, bool pack, string id, string name, Action refresh, bool readable = true)
    {
        var pm = new PopupMenu();
        var present = _t.Shelf.Present(pack);
        var here = _t.Shelf.At(pack);
        var move = _t.Shelf.MoveMenu(pack, folder =>
        {
            Lib.MoveInto(pack, folder, present, new[] { id });
            refresh();
        }, leaveOut: Lib.FolderOf(pack, id));
        move.Name = "move";
        move.AddSeparator();
        move.AddItem("New folder…", NewFolderRow);
        move.IdPressed += mid =>
        {
            if (mid != NewFolderRow) return;
            TextPrompt.Open(_main, "New folder", "Name", "", n =>
            {
                if (Lib.AddFolder(pack, here, n) is not { } made) { _t.Status.Fail($"There is already a folder called {Library.CleanName(n)} here"); return; }
                Lib.MoveInto(pack, made, present, new[] { id });
                refresh();
            });
        };
        var folder = ScenarioFolder.Dir(store.Root, id);
        if (readable && !pack)
        {
            pm.AddItem("Rename…", RenameRow);
            pm.AddItem("Duplicate…", DuplicateRow);
            pm.AddItem("Change picture…", PictureRow);
            if (ScenarioFolder.Picture(folder) != null) pm.AddItem("Picture from the map", MapPictureRow);
        }
        pm.AddChild(move);
        pm.AddSubmenuNodeItem("Move to", move);
        if (!pack && Main.Saves.HasGame(id)) pm.AddItem("Saves…", 5);
        if (readable) pm.AddItem("Export…", 1);
        bool scripted = readable && (pack ? store.Pack(id)?.Pieces.Any(d => d.Script != null) == true : File.Exists(Path.Combine(store.Root, "scenarios", id, "scenario.json")));
        if (scripted)
        {
            pm.AddItem("Check its scripts…", 4);
            pm.SetItemTooltip(pm.GetItemIndex(4), pack ? PackCheckCovers : ScenarioCheckCovers);
        }
        if (readable && pack && _platform.Available) pm.AddItem("Publish to the Steam Workshop…", 2);
        pm.AddSeparator();
        pm.AddItem(pack ? "Remove from this PC…" : "Delete…", 3);
        pm.IdPressed += mid =>
        {
            switch (mid)
            {
                case 1:
                {
                    var dlg = new ExportDialog(store, pack ? "pack" : "scenario", id);
                    dlg.Done += m => _t.Status.Text = m;
                    Ui.Open(_main, dlg);
                    break;
                }
                case 2:
                {
                    var dlg = new PublishDialog(_platform, store, "pack", id);
                    dlg.Finished += m => _t.Status.Text = m;
                    Ui.Open(_main, dlg);
                    break;
                }
                case 3:
                    AskDelete(store, pack, id, name);
                    break;
                case 4:
                    CheckScripts(store, pack, id, name);
                    break;
                case 5:
                    _main.HostAndOpenSaves(id);
                    break;
                case RenameRow:
                    TextPrompt.Open(_main, "Rename scenario", "Name", name, n => Change(folder, name, () => $"Renamed to {ScenarioFolder.Rename(folder, n)}."));
                    break;
                case DuplicateRow:
                    TextPrompt.Open(_main, "Duplicate scenario", "Name", name + CopySuffix, n => Duplicate(folder, name, n));
                    break;
                case PictureRow:
                    ChoosePicture(folder, name);
                    break;
                case MapPictureRow:
                    Change(folder, name, () => { ScenarioFolder.DropPicture(folder); return $"{name} shows its map again."; });
                    break;
            }
        };
        pm.PopupHide += () => pm.QueueFree();
        _main.AddChild(pm);
        pm.Popup(new Rect2I((Vector2I)at.Round(), Vector2I.Zero));
    }

    public void Mirror(Vector2 at, string path, string name, Action refresh)
    {
        var pm = new PopupMenu();
        pm.AddItem("Delete this copy…", 1);
        pm.IdPressed += _ => Ui.Confirm(_main, $"Delete the copy of \"{name}\"", "Delete", () =>
        {
            _main.CancelOpening();
            try { _t.Status.Text = $"Deleted the copy of {name}. It is in the trash for {SaveStore.TrashDays} days: {Main.Saves.TrashMirror(path, Repeatable.UtcNow)}"; }
            catch (Exception e) { _t.Status.Fail("Could not delete: " + e.Message); }
            refresh();
        });
        pm.PopupHide += () => pm.QueueFree();
        _main.AddChild(pm);
        pm.Popup(new Rect2I((Vector2I)at.Round(), Vector2I.Zero));
    }

    public void AskDelete(PackageStore store, bool pack, string id, string name)
    {
        var body = pack ? null : Main.Saves.HasGame(id)
            ? $"Its saves go to the trash with it. After {SaveStore.TrashDays} days they are gone for good."
            : $"It goes to the trash. After {SaveStore.TrashDays} days it is gone for good.";
        Ui.Confirm(_main, pack ? $"Remove pack \"{name}\"" : $"Delete scenario \"{name}\"", pack ? "Remove" : "Delete", () =>
        {
            _main.CancelOpening();
            try
            {
                var entry = pack ? Main.Saves.TrashPack(store.Root, id, Repeatable.UtcNow) : Main.Saves.TrashScenario(store.Root, id, Repeatable.UtcNow);
                Lib.Forget(pack, id);
                _t.Status.Text = $"{(pack ? "Removed" : "Deleted")} {name}. It is in the trash for {SaveStore.TrashDays} days: {entry}";
            }
            catch (Exception e) { _t.Status.Fail("Could not delete: " + e.Message); }
            _main.RebuildLobby();
            if (pack) { _t.Select(2); _t.Packs.Show(); }
        }, body);
    }

    void CheckScripts(PackageStore store, bool pack, string id, string name)
    {
        var args = pack ? new[] { "check-scripts", store.Root, id } : new[] { "check-scripts", store.Root, Path.Combine(store.Root, "scenarios", id, "scenario.json") };
        ScriptCheckWindow.Run(_main, $"Scripts of {name}", args);
    }

    const string PackCheckCovers = "Every scripted piece of the pack, each on a table of its own away from any game: on_load, every button, three seconds of timers, on_save";
    const string ScenarioCheckCovers = "The scenario as hosted, away from any game: its global script, every piece's, every panel button, every hotkey and table menu row";
}
