// SPDX-License-Identifier: MIT
using System.Text.Json;
using Kiln;
using RefinedBodies.Figure;
using RefinedBodies.Net;
using Limits = RefinedBodies.Net.Limits;

namespace RefinedBodies.Editor;

/// <summary>Kiln's client and channel calls, separate from the rules so that tests can run a guest in memory.</summary>
internal interface IClientLink
{
    bool IsRemote { get; }
    bool IsHosting { get; }
    bool InGame { get; }
    uint World { get; }
    EntityId LocalPlayer { get; }
    bool ReachesServer { get; }
    long Now { get; }
    bool Send(Ask ask);
    bool Send(Wear wear);
    void Post(Action work);
    void Warn(string message);
    void Error(Exception error, string message);
    LookItemRef? WornPart(EntityId player, BodyPartSlot slot) => null;
}

/// <summary>The tabs on a real game client: Kiln's editor, this game's own world, and the network.</summary>
internal sealed class LiveEditorGame : IEditorGame, IDisposable
{
    private readonly FigureBook _book;
    private readonly ServerPart _server;
    private readonly IClientLink _client;
    private readonly string _chosenFile;
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Choice> _chosen;
    private EditorSession? _session;
    private TabState? _state;
    private (Where Where, BodyType Body)? _portraitsOf;
    private IReadOnlyList<EditorImage>? _portraits;
    private Task _reading = Task.CompletedTask;
    private Action<Known>? _answer;
    private bool _gone, _complained, _saving, _joined, _chosenUnread, _previewed, _serverKnowsBandages, _serverKnowsLower, _serverKnowsFace;
    private int[]? _savedValues;
    private int[]? _savedContours;
    private int[]? _savedFace;
    private string _refused = "";
    private CharacterEditorMode _mode;
    private Guid _creator, _character;
    private uint _world, _connection, _request = Limits.KnowsBandages | Limits.KnowsLower | Limits.KnowsFace;
    private long _due;
    private EntityId _player;

    public LiveEditorGame(FigureBook book, ModContext context, ServerPart server, NetChannel channel)
        : this(book, server, new KilnClient(context, channel), context.DataDirectory)
    {
        Client.Tick += Tick;
    }

    internal LiveEditorGame(FigureBook book, ServerPart server, IClientLink client, string dataDirectory)
    {
        _book = book;
        _server = server;
        _client = client;
        _chosenFile = Path.Combine(dataDirectory, "chosen-bodies.json");
        _chosen = ReadChosen();
    }

    private sealed class KilnClient(ModContext context, NetChannel channel) : IClientLink
    {
        public bool IsRemote => Client.IsRemote;
        public bool IsHosting => Client.IsHosting;
        public bool InGame => Client.InGame;
        public uint World => Client.ClientWorldSession;
        public EntityId LocalPlayer => Client.LocalPlayer;
        public bool ReachesServer => channel.ReachesServer;
        public long Now => Environment.TickCount64;
        public bool Send(Ask ask) => channel.SendToServer(ask);
        public bool Send(Wear wear) => channel.SendToServer(wear);
        public void Post(Action work) => context.Scheduler.Post(work);
        public void Warn(string message) => context.Log.Warn(message);
        public void Error(Exception error, string message) => context.Log.Error(error, message);

        public LookItemRef? WornPart(EntityId player, BodyPartSlot slot) =>
            VisualSlotOf(slot) is not { } vs || Visuals.Effective(player, vs) is not { } worn ? null
                : worn.Hidden ? LookItemRef.None : worn.Item is { } item ? UnderAddOn(slot, item) : null;

        // The nude add-on's part lies over ours and shows with it: to the switch and the light it is ours.
        private static LookItemRef UnderAddOn(BodyPartSlot slot, LookItemRef item) =>
            SkinLights.UnderAddOn(CharacterCatalog.Parts(slot).FirstOrDefault(p => p.Id == item)?.BlockKey) is { } block &&
            CharacterCatalog.Parts(slot).FirstOrDefault(p => p.BlockKey == block) is { } ours ? ours.Id : item;

        private static VisualSlot? VisualSlotOf(BodyPartSlot slot) => slot switch
        {
            BodyPartSlot.Head => VisualSlot.BodyHead,
            BodyPartSlot.EyeBrow => VisualSlot.BodyEyeBrow,
            BodyPartSlot.Neck => VisualSlot.BodyNeck,
            BodyPartSlot.Collar => VisualSlot.BodyCollar,
            BodyPartSlot.Chest => VisualSlot.BodyChest,
            BodyPartSlot.Waist => VisualSlot.BodyWaist,
            BodyPartSlot.Crotch => VisualSlot.BodyCrotch,
            BodyPartSlot.UpperArms => VisualSlot.BodyUpperArms,
            BodyPartSlot.LowerArms => VisualSlot.BodyLowerArms,
            BodyPartSlot.Hands => VisualSlot.BodyHands,
            BodyPartSlot.UpperLegs => VisualSlot.BodyUpperLegs,
            BodyPartSlot.LowerLegs => VisualSlot.BodyLowerLegs,
            BodyPartSlot.Feet => VisualSlot.BodyFeet,
            _ => null,
        };
    }

    /// <summary>This PC's own setting. Null only in tests.</summary>
    public BounceSetting? Springs { get; init; }

    public int Bounce => Springs?.Percent ?? BounceSetting.Usual;
    public void SetBounce(int percent) => Springs?.Choose(percent);

    public NewBody NewBody => _server.NewBody;
    public NewFace NewFace => _server.NewFace;

    public CharacterLook? Draft => CharacterEditor.CurrentLook;

    // The one place that says who keeps the shape. A joined server with a Kiln before 0.2.0-dev.33.42 drops it: there the mod's own
    // server part is asked.
    public bool KilnKeepsDraft(Where where) => where != Where.Closed && CharacterEditor.KeepsWholeDraft;

    // the draft's shape and the parts it wears; false when Kiln doesn't know this game well enough
    public bool FigureShows => CharacterEditor.PreviewShapeAvailable;

    public LookItemRef? Worn(BodyPartSlot slot) => _player.IsNone ? null : _client.WornPart(_player, slot);

    public LookItemRef? GamePart(CharacterLook look, BodyPartSlot slot) =>
        NewFace.GamePart(look, slot) is { } name ? CharacterCatalog.FindPart(slot, name)?.Id : null;

    public void Preview(CharacterLook? look)
    {
        if (!CharacterEditor.PreviewAvailable || !CharacterEditor.PreviewPartsAvailable) return;
        try
        {
            CharacterEditor.SetPreview(look);
        }
        catch (Exception e) when (e is InvalidOperationException or KilnUnavailableException)
        {
            Complain(e, "could not show the parts on the large figure");
        }
    }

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
            _world = _client.World;
            _player = _client.LocalPlayer;
            _previewed = false;
            _savedValues = null;
            _savedContours = _savedFace = null;
        }
    }

    // A creator can open before the character has an id and receive it at finish.
    public bool Matches(CharacterEditorMode mode, Guid creator)
    {
        lock (_gate)
            return mode != CharacterEditorMode.None && _mode == mode &&
                (_creator == creator || (_mode == CharacterEditorMode.Creation && _creator == Guid.Empty));
    }

    public bool SameWorld => _mode == CharacterEditorMode.Creation ||
        (_client.InGame && _world == _client.World && _client.LocalPlayer == _player);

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
            SyncConnection();
            if (!SameWorld || (where == Where.Server && !_client.ReachesServer)) return false;
            _saving = false;
            _answer = answer;
            Query(where, fresh: true);
            return true;
        }
    }

    // Only send a choice for the character the server has actually identified. The first Ask learns its id.
    // Retries keep the request number so a slow reply still finishes the read. Never automatically replay a write.
    private void Query(Where where, bool fresh)
    {
        var request = fresh ? ++_request : _request;
        _due = _client.Now + 1000;
        if (where == Where.OwnWorld)
        {
            var player = _player;
            var world = _world;
            _client.Post(() =>
            {
                if (!StillHere(world, player) || _server.Read(player) is not { } now) return;
                var character = _server.Character(player);
                if (character == Guid.Empty) return;
                Action<Known>? answer;
                lock (_gate)
                {
                    if (_gone || request != _request || _answer is null) return;
                    _character = character;
                    _savedValues = now.Values;
                    _savedContours = now.Contours;
                    _savedFace = now.Face;
                    answer = _answer;
                    _answer = null;
                    ++_request;
                }
                answer(new Known(now.Values, now.NewBody, now.NewFace, now.Shape, Light: now.Light, Contours: now.Contours, Bandages: now.Bandages, Face: now.Face));
            });
            return;
        }
        _client.Send(new Ask(request, _character == Guid.Empty || _joined
            ? [] : [(_character, Readable(_chosen.GetValueOrDefault(_character) ?? Choice.None))]));
    }

    // A server with 1.1.0 or older can't read a choice that names the bandages, and would drop all of it.
    private Choice Readable(Choice choice) => _serverKnowsBandages ? choice : choice with { Bandages = null };

    private bool StillHere(uint world, EntityId player) =>
        _client.IsHosting && _client.World == world && !player.IsNone && _client.LocalPlayer == player;

    public bool Wear(Where where, int[]? values, int[]? contours, int[]? face, Choice choice, Action<Known> answer)
    {
        lock (_gate)
        {
            if (!SameWorld || _character == Guid.Empty) return false;
            var character = _character;
            var request = ++_request;
            if (where == Where.OwnWorld)
            {
                var player = _player;
                var world = _world;
                _saving = true;
                _answer = answer;
                _due = _client.Now + 5000;
                _client.Post(() =>
                {
                    if (!StillHere(world, player)) return;
                    var same = _server.Character(player) == character;
                    var ok = same && _server.Put(player, values, choice, contours, face);
                    var now = same ? _server.Read(player) : null;
                    if (!ok) _client.Warn(now is null
                        ? "The host character could not be read for the figure change."
                        : "The host refused the figure change.");
                    else if (now is null) _client.Warn("The host character could not be read after the figure change.");
                    Action<Known>? reply;
                    lock (_gate)
                    {
                        if (_gone || request != _request || _answer is null) return;
                        reply = SameWorld ? _answer : null;
                        if (reply is not null && now is not null)
                        {
                            _savedValues = now.Values;
                            _savedContours = now.Contours;
                            _savedFace = now.Face;
                        }
                        _answer = null;
                        _saving = false;
                        ++_request;
                    }
                    reply?.Invoke(now is not null
                        ? new Known(now.Values, now.NewBody, now.NewFace, now.Shape, ok ? "" : Words.English("note.otherMod"), now.Light, now.Contours, now.Bandages, Face: now.Face)
                        : new Known([], false, false, null, Words.English("note.noReply")));
                });
                return true;
            }
            if (!_client.ReachesServer || !_client.Send(new Wear(request, character, Readable(choice), values is null ? null :
                    ServerPart.PackValues(_book, values, contours, _serverKnowsLower, _serverKnowsFace ? face : null)))) return false;
            _saving = true;
            _answer = answer;
            _due = _client.Now + 5000;
            return true;
        }
    }

    private void SyncConnection()
    {
        var connection = _client.World;
        if (_connection == connection) return;
        _connection = connection;
        _character = Guid.Empty;
        _joined = false;
        _serverKnowsBandages = _serverKnowsLower = _serverKnowsFace = false;
        _saving = false;
        _refused = "";
        _due = 0;
        ++_request;
        if (_world != _connection) _answer = null;
    }

    private void Tick(in TickInfo _) => Step();

    internal void Step()
    {
        Action<Known>? timeout = null;
        lock (_gate)
        {
            if (_gone) return;
            SyncConnection();
            if (_client.Now < _due) return;
            if (_saving)
            {
                timeout = SameWorld ? _answer : null;
                _answer = null;
                _saving = false;
                ++_request;
            }
            else if (_client.IsRemote && _client.ReachesServer && (!_joined || (_answer is not null && SameWorld))) Query(Where.Server, fresh: false);
            else if (_client.IsHosting && _answer is not null && SameWorld) Query(Where.OwnWorld, fresh: false);
        }
        timeout?.Invoke(new Known([], false, false, null, Words.English("note.noReply")));
    }

    public void OnHas(Has has)
    {
        Action<Known>? answer;
        int[] values;
        int[]? contours, face;
        bool lower;
        string refused;
        EntityId player;
        lock (_gate)
        {
            if (_gone || has.Request != _request || !_client.IsRemote || _client.World != _connection) return;
            if (has.Character == Guid.Empty || ServerPart.CheckAll(_book, has.Values, out values, out contours, out lower, out face) is not null) return;
            if (_character != Guid.Empty && has.Character != _character) return;
            _serverKnowsBandages = has.Bandages is not null;
            _serverKnowsLower = lower;
            _serverKnowsFace = face is not null;
            if (_character == Guid.Empty)
            {
                _character = has.Character;
                Query(Where.Server, fresh: true);
                return;
            }
            var joining = !_joined;
            if (joining && (has.Taken || has.Refused.Length > 0))
            {
                _joined = true;
                if (has.Taken && _chosen.Remove(has.Character, out var taken))
                {
                    // what this server couldn't be told waits for one that knows it
                    if (!_serverKnowsBandages && taken.Bandages is not null) _chosen[has.Character] = Choice.None with { Bandages = taken.Bandages };
                    SaveChosen();
                }
            }
            if (!_joined) return;
            refused = has.Refused;
            if (refused.Length > 0) _client.Warn($"The server refused the change: {refused}");
            answer = SameWorld ? _answer : null;
            player = _player;
            if (answer is not null)
            {
                _savedValues = values;
                _savedContours = contours;
                _savedFace = face;
            }
            _answer = null;
            if (joining && refused.Length > 0 && answer is null) _refused = refused;
            else if (!_saving && refused.Length == 0 && answer is not null && _refused.Length > 0)
            {
                refused = _refused;
                _refused = "";
            }
            _saving = false;
            ++_request;
        }
        if (answer is not null) answer(new Known(values, has.NewBody, has.NewFace, null, refused, WornLight(player), contours, has.Bandages, lower, face));
    }

    private SkinLight? WornLight(EntityId player) => player.IsNone ? null
        : NewBody.LightOf(slot => _client.WornPart(player, slot)) ?? NewFace.LightOf(_client.WornPart(player, BodyPartSlot.Head));

    public void Remember(Guid character, Choice choice)
    {
        lock (_gate)
        {
            _chosen[character] = choice;
            SaveChosen();
        }
    }

    /// <summary>What was chosen in the creator for a character that wasn't in a world since, or null.</summary>
    public Choice? Pending(Guid character)
    {
        lock (_gate) return _chosen.GetValueOrDefault(character);
    }

    // True when a pending creator choice was handled (taken or refused), so the default does not replace it.
    public bool TransferLocal(EntityId player, Guid id)
    {
        Choice? choice;
        lock (_gate) choice = _chosen.GetValueOrDefault(id);
        if (choice is null) return false;
        var has = _server.Answer(new Ask(0, [(id, choice)]), player);
        if (has.Taken)
        {
            lock (_gate)
                if (_chosen.Remove(id)) SaveChosen();
            return true;
        }
        if (has.Refused.Length == 0) return false;
        _client.Warn($"Could not apply the creator choice: {has.Refused}");
        return true;
    }

    public void Show(TabState state)
    {
        lock (_gate)
        {
            if (_gone) return;
            if (state.Where == Where.Closed) return;
            _state = state;
            // where the draft can't carry the shape, the figure still shows it
            if (ShouldPreviewShape(state, _previewed, _savedValues, _savedContours, _savedFace) && !KilnKeepsDraft(state.Where) && CharacterEditor.PreviewShapeAvailable)
            {
                CharacterEditor.SetPreviewShape(state.Shape);
                _previewed = true;
            }
            ReadPortraits(state);
            Publish();
        }
    }

    internal static bool ShouldPreviewShape(TabState state, bool previewed, int[]? savedValues, int[]? savedContours = null, int[]? savedFace = null) =>
        state.Unsaved || (state.Ready && (previewed ||
            (savedValues is not null && !state.Values.AsSpan().SequenceEqual(savedValues)) ||
            (savedContours is not null && !state.Contours.AsSpan().SequenceEqual(savedContours)) ||
            (savedFace is not null && !state.Face.AsSpan().SequenceEqual(savedFace))));

    public void Closed()
    {
        lock (_gate)
        {
            _mode = CharacterEditorMode.None;
            _creator = Guid.Empty;
            _answer = null;
            _saving = false;
            _state = null;
            _portraitsOf = null;
            _portraits = null;
            _previewed = false;
            _savedValues = null;
            _savedContours = _savedFace = null;
            Announce();
        }
    }

    /// <summary>The empty tabs, between two visits: they are in the tab bar from the first frame, and hold no portraits.</summary>
    public void Announce()
    {
        if (!CharacterEditor.NativeTabsAvailable) return;
        foreach (var tab in Tabs.Empty()) CharacterEditor.SetTab(tab);
    }

    public void Dispose()
    {
        Task reading;
        lock (_gate)
        {
            _gone = true;
            reading = _reading;
        }
        reading.GetAwaiter().GetResult();       // nothing of this mod may still run when it is unloaded
        Client.Tick -= Tick;
        if (_session is null) return;
        Ui.Screens.UiTick -= Frame;
        foreach (var id in Tabs.Ids) CharacterEditor.RemoveTab(id);
    }

    // Under _gate. The pictures of one sex and one screen, read beside the game when the screen opens or the sex changes. Kiln frees what
    // no tab shows any more.
    private void ReadPortraits(TabState state)
    {
        var want = (state.Where, state.Body);
        if (_portraitsOf == want) return;
        _portraitsOf = want;
        _portraits = null;
        var tile = FigureTab.Portrait(_book, state);
        _reading = Task.WhenAll(_reading, Task.Run(() =>
        {
            try
            {
                var portraits = Portraits.Of(_book, state.Body, tile);
                lock (_gate)
                {
                    if (_gone || _portraitsOf != want) return;
                    _portraits = portraits;
                    Publish();
                }
            }
            catch (Exception e)
            {
                Complain(e, "could not read the pictures of the figures");      // the names are there without them
            }
        }));
    }

    // under _gate, so that an older state never replaces a newer one
    private void Publish()
    {
        if (_state is not { } state || _session is not { } session) return;
        try
        {
            foreach (var tab in Tabs.All(_book, state, _portraits, session)) CharacterEditor.SetTab(tab);
        }
        catch (Exception e) when (e is InvalidOperationException or KilnUnavailableException)
        {
            Complain(e, "could not show the tabs");
        }
    }

    // A damaged entry is left out, the others stay. A file that can't be read is not written over: the choices of this session then live
    // in memory only.
    private Dictionary<Guid, Choice> ReadChosen()
    {
        Dictionary<Guid, Choice> chosen = [];
        try
        {
            if (!File.Exists(_chosenFile)) return chosen;
            using var saved = JsonDocument.Parse(File.ReadAllText(_chosenFile));
            if (saved.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("expected a JSON object");
            var damaged = 0;
            foreach (var entry in saved.RootElement.EnumerateObject())
                if (Guid.TryParse(entry.Name, out var id) && id != Guid.Empty && TryReadChoice(entry.Value, out var choice)) chosen[id] = choice;
                else damaged++;
            if (damaged > 0) _client.Warn($"Left out {damaged} damaged {(damaged == 1 ? "entry" : "entries")} of {_chosenFile}.");
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _chosenUnread = true;
            _client.Warn($"Could not read {_chosenFile} ({e.Message}); leaving it untouched.");
        }
        return chosen;
    }

    private static bool TryReadChoice(JsonElement value, out Choice choice)
    {
        // 0.1.0 saved just the model switch.
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            choice = new Choice(false, value.GetBoolean(), null);
            return true;
        }
        if (value.ValueKind == JsonValueKind.Object)
        {
            try
            {
                if (value.Deserialize<Choice>() is { } parsed && (parsed.Light is not { } light || Enum.IsDefined(light)))
                {
                    choice = parsed;
                    return true;
                }
            }
            catch (JsonException) { }
        }
        choice = Choice.None;
        return false;
    }

    private void SaveChosen()
    {
        if (_chosenUnread) return;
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
        _client.Error(e, what);
    }
}
