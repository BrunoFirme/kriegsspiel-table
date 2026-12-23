using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Core;
using KTable.Core.Model;
using KTable.Server;
using Timer = Godot.Timer;

namespace KTable.App;

public partial class Main : Node
{
    Settings _cfg = null!;
    internal Settings Cfg => _cfg;
    Dictionary<string, string> _args = new();
    Net _net = null!;
    Session _session = null!;
    IPlatform _platform = null!;
    bool _started;
    static bool _recovered;
    readonly Library _lib = Library.Current;
    TitleScreen? _title;
    IDevAids? _dev;
    Hud? _hud;
    AgentEndpoint _agent = null!;

    internal TitleScreen Title => _title ??= new TitleScreen(this, _cfg, _lib, _platform);
    IDevAids Dev => _dev ??= DevAids.For(this, _args);
    internal Net Net => _net;
    internal Session Session => _session;
    internal IPlatform Platform => _platform;

    public override void _ExitTree()
    {
        FileThumbs.Uninstall();
    }

    public override async void _Ready()
    {
        try { await _ReadyAsync(); }
        catch (Exception e) { GD.PushError(e.ToString()); }
    }

    internal static void OneTextFormat()
    {
        var neutral = System.Globalization.CultureInfo.InvariantCulture;
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = neutral;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = neutral;
        System.Globalization.CultureInfo.CurrentCulture = neutral;
        System.Globalization.CultureInfo.CurrentUICulture = neutral;
    }

    async System.Threading.Tasks.Task _ReadyAsync()
    {
        OneTextFormat();
        Ui.SumsInEverySpinBox(GetTree());
        Diagnostics.Install();
        _cfg = Settings.Load();
        Ui.Tint(_cfg.Tint);
        Ui.InstallTheme();
        FileThumbs.Install();
        Ui.ApplyScale(GetTree().Root, _cfg);
        if (DataFolder.Missing(DataPaths.DefaultLocal) is { } gone)
        {
            DataFolderRow.AskWhereItIs(this, gone);
            return;
        }
        Ui.KeepFolderLists(_cfg);
        GuideLibrary.Keys = () => _cfg.Keys;
        GetTree().AutoAcceptQuit = false;
        static void UseAppIconForWindow()
        {
            var icon = Image.LoadFromFile(ProjectSettings.GlobalizePath("res://icon.png"));
            if (icon == null || icon.IsEmpty()) icon = ResourceLoader.Load<Texture2D>("res://icon.png")?.GetImage();
            if (icon != null && !icon.IsEmpty()) DisplayServer.SetIcon(icon);
        }
        BestEffort.Try(UseAppIconForWindow);
        var args = _args = ParseArgs(OS.GetCmdlineUserArgs());
        bool devRun = DisplayServer.GetName() == "headless" || args.Keys.Any(k => k is "shot" or "shot-loading" or "lock" || k.StartsWith("demo", StringComparison.Ordinal));
        if (args.ContainsKey("first-run-tour")) _cfg.Tour = 0;
        else if (devRun) _cfg.Tour = Settings.TourOver;
        Sfx.Install(this, _cfg, quiet: devRun);
        Pointer.Watch(GetTree().Root);
        if (!devRun)
        {
            Graphics.FitToCard(_cfg);
            Graphics.ApplyDisplay(_cfg);
            FramePace.Install(this, _cfg);
        }
        Lighting.CrowdsOffered = args.ContainsKey("crowds");
        if (args.TryGetValue("packages", out var pk)) System.Environment.SetEnvironmentVariable("KTABLE_PACKAGES", pk);
        _net = new Net { Name = "Net" };
        AddChild(_net);
        _agent = new AgentEndpoint(_cfg)
        {
            TableSession = () => AtTable() ? _session : null,
            TableHud = () => AtTable() ? _hud : null,
            AtTitle = AgentAtTitle,
            OpenStudio = id =>
            {
                if (!AgentAtTitle()) return "Close what is open first (close_studio or leave_game).";
                OpenEditor(id);
                return null;
            },
            Host = (dir, resume) =>
            {
                if (!AgentAtTitle()) return "Close what is open first (close_studio or leave_game).";
                DoHost(dir, resume);
                return null;
            },
            Join = (address, port, password) =>
            {
                if (!AgentAtTitle()) return "Close what is open first (close_studio or leave_game).";
                if (port is { } p && p != _cfg.Port)
                {
                    _cfg.Port = p;
                    _cfg.Save();
                }
                StartJoin(address, _cfg.Port, _cfg.LastName is { Length: > 0 } name ? name : JoinPage.Guest, password, null);
                return null;
            },
            EditHere = (pack, kind, layer, piece) =>
            {
                if (GetNodeOrNull<Table>("Table") == null || _hud == null) return "No game is open.";
                EditInPlace(pack, new[] { new LinePiece(layer, piece, kind, "") });
                return null;
            },
            CloseStudio = keep =>
            {
                if (_agent.Studio is not { } st || !IsInstanceValid(st) || st.Gone) return "The piece studio is not open.";
                if (st.InPlace == null) st.AskLeave();
                else if (keep == AgentEndpoint.Discard) st.AskDiscard();
                else if (keep == AgentEndpoint.Copy) st.AskConfirmAsCopy();
                else st.AskConfirm();
                return null;
            },
            LeaveGame = AgentLeavesGame,
            Refresh = () => { if (AgentAtTitle()) RebuildLobby(); },
        };
        AddChild(_agent);
        if ((_cfg.AgentOn && !devRun) || args.ContainsKey("agent")) _agent.TurnOn();
        _platform = IPlatform.ForThisBuild();
        _platform.Start(this);
        var loading = Loading(out var state);
        AddChild(loading);
        ScenarioCards.ReadSoon(new PackageStore(PackageStore.DefaultRoot));
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Dev.LoadingDrawn();
        if (!devRun) await GroundPrimer.AtLaunch(this, state);
        try { Start(args, pk); }
        finally { loading.QueueFree(); }
    }

    bool AgentAtTitle() => _title?.Root is { } r && IsInstanceValid(r) && r.IsInsideTree() && _openingNow == null;

    bool AtTable() => _hud != null && IsInstanceValid(_hud) && _hud.IsInsideTree();

    string? AgentLeavesGame()
    {
        if (!AtTable()) return "No game is open.";
        _net.SaveNow(closing: true);
        if (_net.LastSaveProblem is { } problem) return "The game could not be saved, so it was not left: " + problem;
        GetTree().CreateTimer(0.5).Timeout += () =>
        {
            _cfg.Save();
            _net.Shutdown();
            GetTree().ReloadCurrentScene();
        };
        return null;
    }

    const int StateBelow = 30, StateHigh = 24;

    static Control Loading(out Label state)
    {
        var c = new ColorRect { Color = Ui.Bar, MouseFilter = Control.MouseFilterEnum.Stop };
        c.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        state = new Label { HorizontalAlignment = HorizontalAlignment.Center, AnchorRight = 1, AnchorTop = 0.5f, AnchorBottom = 0.5f };
        (state.OffsetTop, state.OffsetBottom) = (Ui.Px(StateBelow), Ui.Px(StateBelow + StateHigh));
        state.AddThemeColorOverride("font_color", Ui.Muted);
        c.AddChild(state);
        var title = new Label { Text = "Kriegsspiel Table", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        title.AddThemeColorOverride("font_color", Ui.Muted);
        title.AddThemeFontOverride("font", Ui.Serif());
        title.AddThemeFontSizeOverride("font_size", Ui.Px(34));
        title.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        c.AddChild(title);
        return c;
    }

    void Start(Dictionary<string, string> args, string? pk)
    {
        FileDrops.Install(GetWindow());
        FileDrops.Listen(this, files => Title.Root != null && ImportDoor.Dropped(this, files));

        Dev.Starting();
        if (args.TryGetValue("port", out var port)) _cfg.Port = int.Parse(port);
        Dev.WatchForShot();
        if (!_recovered) { _recovered = true; RecoverCutOffInstalls(); }
        try
        {
            var saves = SaveStore.Default;
            if (pk == null) foreach (var line in saves.Migrate(Path.Combine(DataPaths.LegacyDocuments, "saves"), saves.HistoryDir)) GD.Print("[saves] moved " + line);
            foreach (var line in saves.ConvertToSaves(DateTime.UtcNow)) GD.Print("[saves] " + line);
            if (pk == null) foreach (var line in SaveStore.MoveOutOfDocuments()) GD.Print("[data] " + line);
            var gone = saves.EmptyTrash(DateTime.UtcNow);
            if (gone > 0) GD.Print($"[saves] emptied {gone} trash entr{(gone == 1 ? "y" : "ies")} older than {SaveStore.TrashDays} days");
            StaleFiles.Sweep();
        }
        catch (Exception e) { GD.PushError("save folders: " + e.Message); }
        StandardPacks.Ensure(new PackageStore(PackageStore.DefaultRoot));
        if (Dev.TakesOver()) return;
        if (args.TryGetValue("host", out var what)) { StartHost(what, args.GetValueOrDefault("name", "Umpire"), resume: args.ContainsKey("resume"), password: args.GetValueOrDefault("password")); return; }
        if (args.TryGetValue("join", out var addr)) { StartJoin(addr, _cfg.Port, args.GetValueOrDefault("name", "Guest"), args.GetValueOrDefault("password", ""), args.GetValueOrDefault("packages")); return; }
        BuildLobby();
    }

    void RecoverCutOffInstalls()
    {
        try
        {
            var root = PackageStore.DefaultRoot;
            var recovered = InstallJournal.RecoverAll(root, SaveStore.ForRoot(root), Repeatable.UtcNow);
            foreach (var u in recovered.Where(u => u.Any || u.Notes.Count > 0)) GD.Print("[install] undone: " + u.Details());
            var undone = recovered.Where(u => u.Any).ToList();
            var said = undone.Select(u => u.Describe()).ToList();
            if (said.Count > 0) _pendingNotice = said.Count == 1 ? said[0] : $"{said.Count} conversions or installs were cut off half way when the app last closed and have been undone: {string.Join(" ", said)}";
        }
        catch (Exception e) { GD.PushError("undoing a cut-off install: " + e.Message); }
    }

    internal void RestartApp()
    {
        OS.SetRestartOnExit(true, OS.GetCmdlineArgs());
        QuitApp();
    }

    internal void QuitApp()
    {
        if (_openingNow is { } op) StoppedByThePerson(op);
        _cfg.Save();
        Assets.Quiesce();
        Diagnostics.Closing();
        GetTree().Quit();
    }

    static Dictionary<string, string> ParseArgs(string[] a)
    {
        var d = new Dictionary<string, string>();
        for (int i = 0; i < a.Length; i++)
            if (a[i].StartsWith("--")) d[a[i][2..]] = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[++i] : "true";
        return d;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k || !_cfg.Keys.Is(k, "fullscreen")) return;
        Graphics.ToggleFullScreen(_cfg);
        GetViewport().SetInputAsHandled();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest) return;
        if (GetNodeOrNull<PieceStudio>("Studio") is { } studio && IsInstanceValid(studio))
        {
            if (studio.InPlace != null) _ = studio.LeaveForQuit(SaveAndQuit);
            else _ = CloseFromStudio(studio);
            return;
        }
        SaveAndQuit();
    }

    void SaveAndQuit()
    {
        _net.SaveNow(closing: true);
        if (_net.LastSaveProblem is { } problem && !_quitAnyway) { AskBeforeQuitting(problem); return; }
        QuitApp();
    }

    bool _quitAnyway, _studioClosing;

    async System.Threading.Tasks.Task CloseFromStudio(PieceStudio studio)
    {
        if (_studioClosing) return;
        _studioClosing = true;
        string? problem;
        try { problem = await studio.FlushAllAsync(); }
        finally { _studioClosing = false; }
        if (problem != null && !_quitAnyway) { AskBeforeQuitting(problem, "Your work in the piece studio"); return; }
        QuitApp();
    }

    void AskBeforeQuitting(string problem, string what = "The game")
    {
        var layer = new CanvasLayer { Layer = 128 };
        var root = new Control { Theme = Ui.Theme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(root);
        AddChild(layer);
        var dlg = Ui.Confirm(root, "Not saved", "Quit anyway", () => { _quitAnyway = true; QuitApp(); },
            $"{what} could not be saved: {problem}\n\nIf you quit now, what changed since the last save is lost. Stay, and closing the window again tries the save again.", 420);
        dlg.CancelButtonText = "Stay";
        dlg.Canceled += () => layer.QueueFree();
    }

    bool _netWired;

    Session NewSession(string packagesRoot)
    {
        var assets = new Assets(new PackageStore(packagesRoot));
        _session = new Session(assets);
        Diagnostics.Watch(_session);
        _net.Init(_session);
        Dev.SessionMade(_session);
        if (_netWired) return _session;
        _netWired = true;
        _net.Joined += EnterTable;
        _net.AtTheDoor += () => { if (_door is { } op) op.Stage = "At the door"; };
        _net.TurnedAway += why =>
        {
            if (_door is not { } op) return;
            _door = null;
            EndOpening(op);
            _net.Shutdown();
            Fail(why);
        };
        _net.Dropped += why =>
        {
            _pendingNotice = "You left the table: " + why;
            _net.SaveNow(closing: true);
            _net.Shutdown();
            GetTree().ReloadCurrentScene();
        };
        return _session;
    }

    string? _recoveryReport;

    Opening? _door;

    internal void StartJoin(string address, int port, string name, string password, string? packages)
    {
        if (AtTable()) return;
        var op = BeginOpening($"{address}:{port}");
        op.Stage = "Connecting";
        _door = op;
        op.Token.Register(() => Callable.From(() => LeaveTheDoor(op)).CallDeferred());
        if (Title.Root != null) Title.Status.Text = "";
        var root = packages ?? Caches.FromHosts;
        NewSession(root);
        _cfg.LastName = name;
        _cfg.LastAddress = address;
        if (_net.Join(address, port, name, password) == Error.Ok) return;
        _door = null;
        EndOpening(op);
        Fail(_net.Status);
    }

    void LeaveTheDoor(Opening op)
    {
        if (_door != op) return;
        _door = null;
        if (_net.Server != null) return;
        _net.Shutdown();
        if (_started) GetTree().ReloadCurrentScene();
    }

    static string? _pendingNotice;

    internal static string? TakePendingNotice()
    {
        var notice = _pendingNotice;
        _pendingNotice = null;
        return notice;
    }

    void EnterTable()
    {
        if (_started) { return; }
        _started = true;
        Title.Close();
        if (!_session.IsHost)
            foreach (var p in _session.View.Packs)
            {
                if (PackagePaths.Inside(_session.Store.Root, p, "pack.json") is { } pj) BestEffort.DeleteFile(pj);
                _session.Store.Forget(p);
            }
        var pending = _session.View.Packs.Where(p => !File.Exists(Path.Combine(_session.Store.Root, p, "pack.json"))).ToList();
        if (_session.IsHost && pending.Count > 0)
        {
            GD.Print("[packs] not installed here, their pieces will not be drawn: " + string.Join(", ", pending));
            pending.Clear();
        }
        var door = _door;
        if (pending.Count == 0)
        {
            InFromTheDoor(door);
            BuildTable();
            return;
        }
        int left = pending.Count;
        bool built = false;
        void Ready()
        {
            if (built || _door != door) return;
            built = true;
            InFromTheDoor(door);
            _session.SetView(_session.View);
            BuildTable();
        }
        void Arrived()
        {
            left--;
            if (door != null) door.Done = door.Total - left;
            if (left == 0) Ready();
        }
        if (door != null)
        {
            door.Title = _session.View.Name is { Length: > 0 } scenario ? scenario : door.Title;
            door.Stage = "Piece lists";
            door.Total = pending.Count;
            ShowCard(door);
        }
        foreach (var p in pending) _session.Assets.EnsureFile(p, "pack.json", Arrived, Arrived);
        GetTree().CreateTimer(20).Timeout += () =>
        {
            if (built) return;
            GD.Print($"[packs] gave up waiting for {left} manifest(s); those pieces will not be drawn");
            Ready();
        };
    }

    void InFromTheDoor(Opening? door)
    {
        if (door == null || _door != door) return;
        _door = null;
        EndOpening(door);
    }

    void BuildTable()
    {
        var table = NewTable();
        FollowPackUpdates(table);
        if (PieceNode.DebugDice) _session.Error += e => GD.Print("[session] error: " + e);
        var hud = NewHud(table);
        SayWhereTheGameIsKept(hud);
        Dev.TableBuilt(table, hud);
        if (_openSavesOnArrival)
        {
            _openSavesOnArrival = false;
            Callable.From(() => { if (IsInstanceValid(hud)) SavesWindow.Open(hud.Ctx); }).CallDeferred();
        }
    }

    Table NewTable()
    {
        var table = new Table { Name = "Table" };
        AddChild(table);
        table.Bind(_session, _cfg);
        table.Clip.BringPack = _net.SharePack;
        table.PointerMoved += p => _net.SendPointer(p);
        table.CarryLayoutShared += _net.ShareCarryLayout;
        table.CarryPlaceShared += _net.ShareCarryPlace;
        table.FlightShared += _net.ShareFlight;
        _net.CarryLayoutReceived += (carrier, pieces, at, t) => { if (IsInstanceValid(table)) table.CarryLayoutArrived(carrier, pieces, at, t); };
        _net.CarryPlaceReceived += (carrier, at, t) => { if (IsInstanceValid(table)) table.CarryPlaceArrived(carrier, at, t); };
        _net.FlightReceived += (carrier, t, samples) => { if (IsInstanceValid(table)) table.FlightArrived(carrier, t, samples); };
        _net.PointerReceived += (id, name, p) => table.ShowRemoteCursor(id, name, p);
        table.AvatarMoved += _net.ShareAvatar;
        _net.AvatarReceived += (id, name, pose, slot) => { if (IsInstanceValid(table)) table.ShowAvatar(id, name, pose, slot); };
        _net.BodiesReceived += bodies => { if (IsInstanceValid(table)) table.BodiesArrived(bodies); };
        table.Walk.BodyWanted += (spec, feet, yaw) => _net.AskBody(spec, feet, yaw, BodyFiles.Shape(spec, _session.Store.Root));
        table.Walk.BodyLeft += _net.LeaveBody;
        _net.OwnColour += slot => { if (IsInstanceValid(table)) table.Walk.Colour = slot; };
        void Placed() { if (IsInstanceValid(table) && _session.IsPlayer && _net.TakePlacement() is { } p) table.Walk.PlacedAt(p.Feet, p.Yaw, p.Piece); }
        _net.Placed += Placed;
        _session.RoleChanged += Placed;
        Placed();
        _net.Fence = (peer, name, pose) => IsInstanceValid(table) ? table.Fence(peer, name, pose) : null;
        _net.PlayerPlaced += (peer, name, feet, yaw) => { if (IsInstanceValid(table)) table.PlayerPlaced(peer, name, feet, yaw); };
        table.BoundsChanged += () =>
        {
            if (_net.Server == null) return;
            foreach (var (peer, spot, yaw) in table.Strays()) _net.SendBack(peer, spot, yaw);
        };
        table.Walk.Pinged += _net.Ping;
        _net.PingReceived += (peer, name, at, slot) => { if (IsInstanceValid(table)) table.PingArrived(peer, name, at, slot); };
        Placed();
        _session.PeersChanged += () =>
        {
            foreach (var id in table.CursorPeers().Where(id => _session.Peers.All(p => p.PeerId != id)).ToList()) table.ForgetCursor(id);
        };
        return table;
    }

    void FollowPackUpdates(Table table)
    {
        _session.PackAdded += (id, hash) =>
        {
            var store = _session.Store;
            if (PackagePaths.Inside(store.Root, id, "pack.json") is not { } pj) return;
            if (!_session.IsHost && UserPacks.Hash(store, id) != hash) BestEffort.DeleteFile(pj);
            var was = store.Pack(id) is { } known ? KTable.Core.Json.Clone(known) : null;
            store.Forget(id);
            _session.Assets.EnsureFile(id, "pack.json", () =>
            {
                store.Forget(id);
                StudioInPlace.RedrawChanged(table, _session, was, store.Pack(id));
                _hud?.RefreshPacks();
            });
        };
    }

    bool _openSavesOnArrival;
    internal void HostAndOpenSaves(string scenarioDir)
    {
        _openSavesOnArrival = true;
        DoHost(scenarioDir, resume: true);
    }

    Hud NewHud(Table table)
    {
        var hud = new Hud { Name = "Hud" };
        _hud = hud;
        AddChild(hud);
        hud.Bind(_session, table, _net, _cfg);
        if (Tour.Pending(_cfg)) Callable.From(() => { if (IsInstanceValid(hud) && hud.IsInsideTree()) Tour.AtTable(hud, _cfg); }).CallDeferred();
        _session.RoleChanged += () =>
        {
            _hud?.QueueFree();
            var h2 = new Hud { Name = "Hud" };
            _hud = h2;
            AddChild(h2);
            h2.Bind(_session, table, _net, _cfg);
            h2.Log($"You are now {Fmt.Role(_session.Me.Role)}.");
            ShowWindowTitle();
        };
        ShowWindowTitle();
        return hud;
    }

    void ShowWindowTitle() => GetWindow().Title = $"Kriegsspiel Table — {_session.View.Name} — {Fmt.RoleCaps(_session.Me.Role)}";

    void SayWhereTheGameIsKept(Hud hud)
    {
        if (_session.IsHost)
        {
            var save = _session.SavePath;
            hud.Log(save != null && SaveStore.Default.ScenarioOf(save) != null
                ? $"Saved as you play, every ended turn kept, in {LogPanel.FolderLink(System.IO.Path.GetDirectoryName(save) ?? "", System.IO.Path.GetFileNameWithoutExtension(save))} · Saves… {_cfg.Keys.Label("saves")}"
                : $"Saved as you play ({LogPanel.FolderLink(System.IO.Path.GetDirectoryName(save) ?? "", "open the folder")})");
            if (_recoveryReport != null) hud.Log($"[color=#ffd75e]{Fmt.Bb(_recoveryReport)}[/color]");
            if (_net.Server is { Scripts.Off: true }) hud.Say(ScriptsOff.Said);
        }
        else if (_net.MirrorPath != null)
            hud.Log($"This PC keeps its own copy of the game as you play ({LogPanel.FolderLink(System.IO.Path.GetDirectoryName(_net.MirrorPath) ?? "", "open the folder")}). If the host's PC fails, Scenarios → Mirrored games continues it from here.");
    }

    internal void NewPieceAtTable(string packId)
    {
        if (GetNodeOrNull<Table>("Table") is not { } live || _hud is not { } hud || GetNodeOrNull<PieceStudio>("Studio") != null) return;
        AfterDraft(hud, packId, draft => _ = OpenNewAtTable(hud, live, packId, draft));
    }

    async System.Threading.Tasks.Task OpenNewAtTable(Hud hud, Table live, string packId, StudioDraft? draft)
    {
        await hud.Captures.StopRecordings();
        if (!IsInstanceValid(hud) || !IsInstanceValid(live) || GetNodeOrNull<PieceStudio>("Studio") != null) return;
        HideHud(hud, true);
        live.Rest(true, pause: true);
        OpenStudio(packId, null, () =>
        {
            live.Rest(false, pause: true);
            HideHud(hud, false);
            ShowWindowTitle();
            _net.SharePack(packId);
        }, null, draft);
        GetNodeOrNull<PieceStudio>("Studio")?.NewPieces.Show();
    }

    internal void EditInPlace(string packId, IReadOnlyList<LinePiece> pieces)
    {
        if (pieces.Count == 0 || GetNodeOrNull<Table>("Table") is not { } live || _hud is not { } hud || GetNodeOrNull<PieceStudio>("Studio") != null) return;
        AfterDraft(hud, packId, draft => _ = OpenInPlace(hud, live, packId, pieces, draft));
    }

    async System.Threading.Tasks.Task OpenInPlace(Hud hud, Table live, string packId, IReadOnlyList<LinePiece> pieces, StudioDraft? draft)
    {
        await hud.Captures.StopRecordings();
        if (!IsInstanceValid(hud) || !IsInstanceValid(live) || GetNodeOrNull<PieceStudio>("Studio") != null) return;
        HideHud(hud, true);
        live.Rest(true, pause: true);
        OpenStudio(packId, pieces[0].Kind, () =>
        {
            live.Rest(false, pause: true);
            HideHud(hud, false);
            ShowWindowTitle();
        }, new StudioInPlace(_session, live, _net, pieces, draft), draft);
    }

    internal void OpenEditor(string packId, string? kind = null) => AfterDraft(Title.Root ?? (Node)this, packId, draft =>
    {
        if (draft != null && LandDraft(packId, draft) is { } why)
        {
            Fail($"The unconfirmed changes to {draft.Pack.Name} could not be kept: {why}");
            return;
        }
        OpenStudio(packId, kind);
    });

    static void AfterDraft(Node parent, string packId, Action<StudioDraft?> go)
    {
        if (StudioDraft.Find(packId) is not { } draft)
        {
            go(null);
            return;
        }
        var when = StudioDraft.WrittenAt(packId);
        var q = Ui.Confirm(parent, "Unconfirmed changes", "Restore", () => go(draft),
            $"The piece studio closed at {when:HH:mm} on {when:d MMM} before the changes to {draft.Pack.Name} were confirmed.", 420);
        q.Also("Discard", () =>
        {
            var store = new PackageStore(PackageStore.DefaultRoot);
            if (store.Pack(packId) is { } real) StudioDraft.DropFiles(store, real, draft.Pack, draft.Since);
            StudioDraft.Drop(packId);
            go(null);
        });
        q.CancelButtonText = "Not now";
    }

    static string? LandDraft(string packId, StudioDraft draft)
    {
        try { KTable.Core.Json.SaveBig(PackEdit.ManifestPath(new PackageStore(PackageStore.DefaultRoot), packId), draft.Pack); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
        StudioDraft.Drop(packId);
        return null;
    }

    static void HideHud(Hud hud, bool hidden)
    {
        if (!IsInstanceValid(hud)) return;
        hud.Visible = !hidden;
        hud.ProcessMode = hidden ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
    }

    void OpenStudio(string packId, string? kind = null, Action? back = null, StudioInPlace? place = null, StudioDraft? restored = null)
    {
        CancelOpening();
        var store = new PackageStore(PackageStore.DefaultRoot);
        if (restored != null) store.Adopt(packId, restored.Pack);
        var held = InUse.Pack(store.Root, packId);
        if (InUse.TryOpen(held, "is open in the piece studio: press Done there first, then try again") is { } busy)
        {
            Refuse($"The pack {packId} is {busy} right now: open it in the piece studio once that has finished.");
            return;
        }
        var pack = store.Pack(packId);
        if (pack == null)
        {
            InUse.Close(held);
            Refuse($"No pack '{packId}'");
            return;
        }
        _lib.NoteOpened(pack: true, packId);
        Title.Close();
        var s = new Session(new Assets(store));
        var g = new GameState { Name = pack.Name, Packs = store.ListPackIds().ToList() };
        g.Layers[KTable.Core.Model.Layers.Umpire] = new();
        var server = new GameServer(g, store) { KeepsLog = DevAids.ReadTheServerLog };
        void Deliver(List<Outgoing> outs)
        {
            foreach (var o in outs)
                switch (o.Message)
                {
                    case KTable.Core.Protocol.CommandMessage cm:
                        s.OnCommand(cm.Command);
                        break;
                    case KTable.Core.Protocol.JoinResult jr:
                        s.OnJoined(jr);
                        break;
                    case KTable.Core.Protocol.ErrorMessage em:
                        s.Answered();
                        GD.PushWarning("editor: " + em.Text);
                        break;
                    case KTable.Core.Protocol.ScriptConsole or KTable.Core.Protocol.ScriptList:
                        s.OnScriptMessage(o.Message);
                        break;
                }
            if (server.ConsoleOut() is { Count: > 0 } said) Deliver(said);
        }
        s.Send = c => Deliver(server.Handle(1, c));
        s.Request = m => Deliver(server.Request(1, m));
        s.SetName("Editor");
        Deliver(server.Join(1, new KTable.Core.Protocol.JoinRequest { Name = "Editor" }));
        var table = new Table { Name = place == null ? "Table" : "StudioTable" };
        AddChild(table);
        table.Bind(s, _cfg);
        var tick = new Timer { WaitTime = 0.05, Autostart = true };
        tick.Timeout += () =>
        {
            try { Deliver(server.Scripts.Tick(Time.GetTicksMsec() / 1000.0)); }
            catch (Exception e) { GD.PushError("[scripts] tick failed: " + e); }
        };
        table.AddChild(tick);
        var ed = new PieceStudio { Name = "Studio", ScriptsChanged = () => Deliver(server.Scripts.Load()), InPlace = place };
        AddChild(ed);
        _agent.Studio = ed;
        ed.Bind(s, table, store, packId, _cfg, () =>
        {
            if (_agent.Studio == ed) _agent.Studio = null;
            InUse.Close(held);
            table.QueueFree();
            ed.QueueFree();
            GetWindow().Title = "Kriegsspiel Table";
            if (back != null) { back(); return; }
            BuildLobby();
            Title.Select(2);
            Title.Packs.Show();
        }, kind);
        GetWindow().Title = $"Kriegsspiel Table — piece studio — {pack.Name}";
        Dev.StudioOpened(ed);

        void Refuse(string why)
        {
            if (back != null)
            {
                Problems.Tell(why);
                back();
                return;
            }
            if (Title.Root == null) BuildLobby();
            Title.Status.Fail(why);
        }
    }

    void Fail(string msg)
    {
        GD.PushError(msg);
        if (AtTable())
        {
            Problems.Tell(msg);
            return;
        }
        if (Title.Root == null) BuildLobby();
        Title.Status.Fail(msg);
    }
}
