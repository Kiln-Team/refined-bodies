// SPDX-License-Identifier: MIT
using System.Text.Json;
using Kiln;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Editor;

/// <summary>The tab on a real game client: Kiln's editor, this game's own world, and the network.</summary>
internal sealed class LiveEditorGame : IEditorGame, IDisposable
{
    private const string PreloadId = "refined-bodies.preload";
    private const int UploadMs = 80;

    private readonly FigureBook _book;
    private readonly ModContext _context;
    private readonly ServerPart _server;
    private readonly NetChannel _channel;
    private readonly Easel _easel;
    private readonly string _chosenFile;
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Choice> _chosen;
    private EditorSession? _session;
    private TabState? _state;
    private TabPictures? _pictures;
    private Action<Known>? _answer;
    private bool _gone, _complained, _saving, _joined;
    private CharacterEditorMode _mode;
    private Guid _creator, _character;
    private uint _world, _connection, _request;
    private long _due;
    private EntityId _player;

    public LiveEditorGame(FigureBook book, ModContext context, ServerPart server, NetChannel channel)
    {
        _book = book;
        _context = context;
        _server = server;
        _channel = channel;
        _easel = new Easel(book, Drawn, e => Complain(e, "could not draw the figure"));
        _chosenFile = Path.Combine(context.DataDirectory, "chosen-bodies.json");
        _chosen = ReadChosen();
        Client.Tick += Tick;
    }

    public NewBody NewBody => NewBody.OfThisMod;
    public NewFace NewFace => NewFace.OfThisMod;

    public CharacterLook? Draft => CharacterEditor.CurrentLook;

    // The one place that says who keeps the shape. A joined server with a Kiln before 0.2.0-dev.33.42 drops it: there the mod's own
    // server part is asked.
    public bool KilnKeepsDraft(Where where) => where != Where.Closed && CharacterEditor.KeepsWholeDraft;

    public void Attach(EditorSession session)
    {
        _session = session;
        if (Ui.Screens.Available) Ui.Screens.UiTick += Frame;
    }

    public static Where Now(CharacterEditorMode mode) => mode switch
    {
        CharacterEditorMode.Creation => Where.Creator,
        CharacterEditorMode.Barber => Client.IsRemote ? Where.Server : Where.OwnWorld,
        _ => Where.Closed,
    };

    public void Begin(CharacterEditorMode mode, Guid creator)
    {
        lock (_gate)
        {
            _mode = mode;
            _creator = creator;
            _world = Client.ClientWorldSession;
            _player = Client.LocalPlayer;
            _pictures = null;
            _easel.Forget();
        }
    }

    public bool Matches(CharacterEditorMode mode, Guid creator) => _mode == mode && _creator == creator;

    public bool SameWorld => _mode == CharacterEditorMode.Creation ||
        (Client.InGame && _world == Client.ClientWorldSession && Client.LocalPlayer == _player);

    private void Frame(GameScreen _)
    {
        if (_mode == CharacterEditorMode.Barber && !SameWorld)
        {
            _session?.Close(false, Guid.Empty);
            Closed();
        }
        else if (_mode == CharacterEditorMode.Barber || (_mode == CharacterEditorMode.Creation && CharacterEditor.CurrentCharacter.Id == _creator))
            _session?.Follow();
    }

    public bool SetDraft(CharacterLook look)
    {
        try
        {
            CharacterEditor.SetDraft(look);
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or KilnUnavailableException)
        {
            // the screen closed in this moment, or this Kiln can't change a draft
            Complain(e, "could not put the figure into the character's draft");
            return false;
        }
    }

    public bool Ask(Where where, Action<Known> answer)
    {
        lock (_gate)
        {
            if (!SameWorld || (where == Where.Server && !_channel.ReachesServer)) return false;
            _saving = false;
            _answer = answer;
            Query(where);
            return true;
        }
    }

    // Only send a choice for the character the server has actually identified. The first Ask learns its id.
    // Keep trying a lost read or a character that is not ready. Never automatically replay a write.
    private void Query(Where where)
    {
        var request = ++_request;
        _due = Environment.TickCount64 + 1000;
        if (where == Where.OwnWorld)
        {
            var player = _player;
            var world = _world;
            _context.Scheduler.Post(() =>
            {
                if (!StillHere(world, player) || _server.Read(player) is not { } now) return;
                Action<Known>? answer;
                lock (_gate)
                {
                    if (request != _request || _answer is null) return;
                    _character = CharacterData.KeyOf(player).Id;
                    answer = _answer;
                    _answer = null;
                }
                answer(new Known(now.Values, now.NewBody, now.NewFace, now.Shape));
            });
            return;
        }
        _channel.SendToServer(new Ask(request, _character == Guid.Empty || _joined
            ? [] : [(_character, _chosen.GetValueOrDefault(_character) ?? Choice.None)]));
    }

    private static bool StillHere(uint world, EntityId player) =>
        Client.IsHosting && Client.ClientWorldSession == world && !player.IsNone && Client.LocalPlayer == player;

    public bool Wear(Where where, int[]? values, Choice choice, Action<Known> answer)
    {
        lock (_gate)
        {
            if (!SameWorld || _character == Guid.Empty) return false;
            var character = _character;
            if (where == Where.OwnWorld)
            {
                var player = _player;
                var world = _world;
                _context.Scheduler.Post(() =>
                {
                    if (!StillHere(world, player) || CharacterData.KeyOf(player).Id != character) return;
                    var ok = _server.Put(player, values, choice);
                    if (!ok) _context.Log.Warn("The host refused the figure change.");
                    if (_server.Read(player) is { } now)
                        answer(new Known(now.Values, now.NewBody, now.NewFace, now.Shape, ok ? "" : "another mod refused the change"));
                });
                return true;
            }
            var request = ++_request;
            if (!_channel.ReachesServer || !_channel.SendToServer(new Wear(request, character, choice, values is null ? null :
                    [.. _book.Parts.Select((p, i) => (p.Id, (long)values[i]))]))) return false;
            _saving = true;
            _answer = answer;
            _due = Environment.TickCount64 + 5000;
            return true;
        }
    }

    private void Tick(in TickInfo _)
    {
        Action<Known>? timeout = null;
        lock (_gate)
        {
            if (_gone) return;
            if (_connection != Client.ClientWorldSession)
            {
                _connection = Client.ClientWorldSession;
                _character = Guid.Empty;
                _joined = false;
                _due = 0;
                if (_world != _connection) _answer = null;
            }
            if (Environment.TickCount64 < _due) return;
            if (_answer is not null && _saving)
            {
                timeout = _answer;
                _answer = null;
            }
            else if (Client.IsRemote && _channel.ReachesServer && (!_joined || _answer is not null)) Query(Where.Server);
            else if (Client.IsHosting && _answer is not null && SameWorld) Query(Where.OwnWorld);
        }
        timeout?.Invoke(new Known([], false, false, null, "No reply. Reopen Figure to check."));
    }

    public void OnHas(Has has)
    {
        Action<Known>? answer;
        int[] values;
        lock (_gate)
        {
            if (_gone || has.Request != _request || !Client.IsRemote || Client.ClientWorldSession != _connection) return;
            if (has.Character == Guid.Empty || ServerPart.Check(_book, has.Values, out values) is not null) return;
            if (_character != Guid.Empty && has.Character != _character) return;
            if (_character == Guid.Empty)
            {
                _character = has.Character;
                Query(Where.Server);
                return;
            }
            if (has.Taken && !_joined)
            {
                _joined = true;
                if (_chosen.Remove(has.Character)) SaveChosen();
            }
            if (!_joined) return;
            if (has.Refused.Length > 0) _context.Log.Warn($"The server refused the change: {has.Refused}");
            answer = _answer;
            _answer = null;
            ++_request;
        }
        answer?.Invoke(new Known(values, has.NewBody, has.NewFace, null, has.Refused));
    }

    public void Remember(Guid character, Choice choice)
    {
        lock (_gate)
        {
            _chosen[character] = choice;
            SaveChosen();
        }
    }

    public bool TransferLocal(EntityId player, Guid id)
    {
        Choice? choice;
        lock (_gate) choice = _chosen.GetValueOrDefault(id);
        if (choice is null || !_server.Answer(new Ask(0, [(id, choice)]), player).Taken) return false;
        lock (_gate)
            if (_chosen.Remove(id)) SaveChosen();
        return true;
    }

    public void Show(TabState state)
    {
        lock (_gate)
        {
            if (_gone) return;
            if (state.Where == Where.Closed) return;
            if (_state?.Page != state.Page || _state.Body != state.Body || _state.Skin != state.Skin) _pictures = null;
            _state = state;
            // where the draft can't carry the shape, the figure still shows it
            if (state.Unsaved && !KilnKeepsDraft(state.Where) && CharacterEditor.PreviewShapeAvailable) CharacterEditor.SetPreviewShape(state.Shape);
            _easel.Draw(state);
            Publish();
        }
    }

    public void Closed()
    {
        lock (_gate)
        {
            _mode = CharacterEditorMode.None;
            _answer = null;
            _state = null;
            _pictures = null;
            _easel.Forget();
            CharacterEditor.RemoveTab(PreloadId);
            Announce();
        }
    }

    /// <summary>The empty tab, between two visits: it is in the tab bar from the first frame, and holds no pictures.</summary>
    public void Announce()
    {
        if (CharacterEditor.NativeTabsAvailable)
            CharacterEditor.SetTab(new EditorTab(FigureTab.Id, FigureTab.Title, [], Order: 20, Camera: CharacterEditorCamera.FullBody));
    }

    public void Dispose()
    {
        lock (_gate) _gone = true;
        _easel.Stop();
        Client.Tick -= Tick;
        if (_session is null) return;
        Ui.Screens.UiTick -= Frame;
        CharacterEditor.RemoveTab(PreloadId);
        CharacterEditor.RemoveTab(FigureTab.Id);
    }

    // On the easel's worker. A tile shows its plain colour until its picture is on the graphics card, so a new picture goes
    // up in a tab of the other screen first, which nobody sees; then it takes the old one's place without a flicker.
    // Kiln frees what no tab shows any more.
    private void Drawn(Easel.Job job, TabPictures pictures)
    {
        lock (_gate)
        {
            if (_gone || !_easel.Current(job) || !CharacterEditor.NativeTabsAvailable) return;
            var elsewhere = job.Where == Where.Creator ? CharacterEditorShow.Barber : CharacterEditorShow.Creation;
            var all = pictures.Views.Concat(pictures.Picks).Select(i => new EditorTile("", null, i));
            CharacterEditor.SetTab(new EditorTab(PreloadId, "Figure", [new EditorTilesRow("all", "", [.. all])], elsewhere));
        }
        _easel.Current(job, UploadMs);
        lock (_gate)
        {
            if (_gone) return;
            if (_easel.Current(job))
            {
                _pictures = pictures;
                Publish();
            }
            CharacterEditor.RemoveTab(PreloadId);
        }
    }

    // under _gate, so that an older state never replaces a newer one
    private void Publish()
    {
        if (_state is not { } state || _session is not { } session) return;
        try
        {
            CharacterEditor.SetTab(FigureTab.Build(_book, state, _pictures, session));
        }
        catch (Exception e) when (e is InvalidOperationException or KilnUnavailableException)
        {
            Complain(e, "could not show the tab");
        }
    }

    private Dictionary<Guid, Choice> ReadChosen()
    {
        try
        {
            if (!File.Exists(_chosenFile)) return [];
            var saved = JsonSerializer.Deserialize<Dictionary<Guid, JsonElement>>(File.ReadAllText(_chosenFile));
            // 0.1.0 saved just the model switch.
            return saved?.ToDictionary(p => p.Key, p => p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? new Choice(false, p.Value.GetBoolean(), null) : p.Value.Deserialize<Choice>() ?? throw new JsonException()) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Complain(e, $"could not read {_chosenFile}");
            return [];
        }
    }

    private void SaveChosen()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_chosenFile)!);
            File.WriteAllText(_chosenFile + ".tmp", JsonSerializer.Serialize(_chosen));
            File.Move(_chosenFile + ".tmp", _chosenFile, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Complain(e, $"could not write {_chosenFile}");
        }
    }

    private void Complain(Exception e, string what)
    {
        if (_complained) return;
        _complained = true;
        _context.Log.Error(e, what);
    }
}
