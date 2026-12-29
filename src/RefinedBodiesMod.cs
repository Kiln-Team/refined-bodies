// SPDX-License-Identifier: MIT
// Refined Bodies: a tab "Figure" in the barber and in the character creator, with figures to pick and sliders.
// Figure/ is the mathematics (plain classes), Editor/ the tab, ServerPart what changes a character. A figure
// is nothing but bone sizes in the character's saved look (CharacterBody), so Kiln saves, sends and draws it.
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies;

public sealed class RefinedBodiesMod : Mod
{
    private readonly FigureBook _book = FigureBook.Embedded;
    private ModConfig<ServerSettings>? _settings;
    private NetChannel? _channel;
    private ServerPart? _server;
    private LiveEditorGame? _editor;
    private EditorSession? _session;
    private bool _saidMissing;

    public override void OnLoad()
    {
        _settings = Config.Register<ServerSettings>(ConfigKind.Server);
        _server = new ServerPart(_book, NewBody.OfThisMod, NewFace.OfThisMod, () => _settings.Value, new FigureWorld(_joining.ContainsKey, Log));
        _channel = Network.Channel(Limits.Channel, Limits.Version, required: false, maxMessageBytes: Limits.MessageBytes)
            .Register<Ask>(_server.Receive, NetDirection.ToServer)
            .Register<Wear>(_server.Receive, NetDirection.ToServer)
            .Register<Has>((m, _) => _editor?.OnHas(m), NetDirection.ToClient);

        MovingHair.Define(Context.Files, Client.IsClient, Log);
        Context.Tick.Pre += OnTick;
        Words.Player = key => Context.Locale.TryGet(key, out var text) ? text : null;
        if (Client.IsClient) OpenTab();
        else SayMissing();
        Log.Info($"Refined Bodies {Context.Info.Version} loaded: {(_session is not null ? "tab in the barber and the character creator" : "server part")}, texts in {string.Join(", ", Context.Locale.Languages)}: {FigureTab.Title}");
    }

    public override void OnUnload()
    {
        _editor?.Dispose();
        _editor = null;
        _session = null;
        Words.Player = null;
        _channel?.Dispose();
        _channel = null;
    }

    private void OpenTab()
    {
        // Transfer creator choices even when this build has no native tab.
        _editor = new LiveEditorGame(_book, Context, _server!, _channel!);
        if (!CharacterEditor.NativeTabsAvailable)
        {
            Log.Warn($"The tab in the barber and the character creator doesn't work here ({Capabilities.Why(CharacterEditor.NativeTabsCapability)}) " +
                     "The chat command /figure still does.");
            SayMissing();
            return;
        }
        _session = new EditorSession(_book, _editor);
        _editor.Attach(_session);
        _editor.Announce();
        SayMissing();
    }

    // Once: without this one, Kiln keeps the figure and nobody sees it.
    private void SayMissing()
    {
        if (_saidMissing || !Client.IsClient || !Lacks(CharacterBody.ProportionsCapability)) return;
        _saidMissing = true;
        Log.Warn($"Figures are kept but not drawn here ({Capabilities.Why(CharacterBody.ProportionsCapability)})");
    }

    internal static bool Lacks(string capability) => Capabilities.Get(capability).State == CapabilityState.Unavailable;

    [Subscribe]
    private void OnOpened(CharacterEditorOpenedEvent e)
    {
        SayMissing();
        if (_editor is null || _session is null) return;
        _editor.Begin(e.Mode, e.Character.Id);
        _session.Open(LiveEditorGame.Now(e.Mode), _settings!.Value);
    }

    [Subscribe]
    private void OnTab(CharacterEditorTabChangedEvent e)
    {
        if (e.TabId == FigureTab.Id) _session?.Refresh();
    }

    [Subscribe]
    private void OnReset(CharacterEditorDraftResetEvent e)
    {
        if (e.Mode == CharacterEditorMode.Barber) _session?.Reset(e.Look);
    }

    [Subscribe]
    private void OnFinished(CharacterEditorFinishedEvent e)
    {
        if (_editor is null || !_editor.Matches(e.Mode, e.Character.Id)) return;
        _session?.Close(e.Applied && _editor.SameWorld, e.Character.Id);
        _editor?.Closed();
    }

    // The look can arrive before the character file. Kiln scans every 25 steps and accepts imports for
    // 15 seconds. A successful import releases the wait early. A tie or empty offer raises no event.
    private const int ImportWindowSeconds = 17;
    private sealed class Arrival(uint handle)
    {
        public uint Handle { get; } = handle;
        public double Seconds;
    }

    private readonly Dictionary<EntityId, Arrival> _joining = [];

    [Subscribe]
    private void OnJoined(PlayerJoinedEvent e) => _joining[e.Player.Entity] = new Arrival(e.Player.Handle);

    [Subscribe]
    private void OnLook(CharacterLookChangedEvent e)
    {
        if (e.Source is not (LookChangeSource.Join or LookChangeSource.Barber)) return;
        if (!Capabilities.Is("kiln.players") || Players.Find(e.Character) is not { } p) return;
        if (e.Source == LookChangeSource.Join && e.Old is null)
        {
            if (!_joining.TryGetValue(e.Character, out var current) || current.Handle != p.Handle)
                _joining[e.Character] = new Arrival(p.Handle);
        }
        else if (e.Source == LookChangeSource.Barber)
        {
            var key = CharacterData.KeyOf(e.Character);
            var before = (e.Old ?? e.Look).Body;
            Context.Scheduler.Post(() =>
            {
                if (CharacterData.KeyOf(p.Entity) == key) _server?.AfterBarber(p.Entity, before);
            });
        }
    }

    [Subscribe]
    private void OnImported(CharacterImportedEvent e)
    {
        if (_joining.TryGetValue(e.Player, out var pending) && CharacterData.KeyOf(e.Player) == e.Character)
            pending.Seconds = ImportWindowSeconds;
    }

    [Subscribe]
    private void OnLeft(PlayerLeftEvent e)
    {
        if (_joining.TryGetValue(e.Player.Entity, out var pending) && pending.Handle == e.Player.Handle)
            _joining.Remove(e.Player.Entity);
    }

    [Subscribe]
    private void OnStop(ServerStoppingEvent _) => _joining.Clear();

    private void OnTick(in TickInfo tick)
    {
        if (_joining.Count == 0 || !Capabilities.Is("kiln.saves") || !Saves.WorldDataReady) return;
        var imports = CharacterData.Status.ImportsAllowed;
        foreach (var (player, arrival) in _joining.ToArray())
        {
            arrival.Seconds += Math.Clamp(tick.WallDelta.TotalSeconds, 0, 0.04);
            var peer = Network.PeerOf(player);
            var local = Client.IsHosting && Client.LocalPlayer == player;
            // Even a server with imports disabled needs to know whether a joining client has a creator
            // choice. Its channel list isn't meaningful until the handshake finishes.
            if (arrival.Seconds < ImportWindowSeconds && WaitForPeer(local, imports, peer?.State,
                    peer?.HasChannel("kiln:character") == true)) continue;
            if (!Capabilities.Is("kiln.players") || Players.Find(player) is not { } p || p.Handle != arrival.Handle)
            {
                _joining.Remove(player);
                continue;
            }
            if (!p.InGame) continue;
            var id = CharacterData.KeyOf(player).Id;
            if (id == Guid.Empty || Appearance.Of(player) is null) continue;
            _joining.Remove(player);
            // A client with the mod hands over its creator choice in Ask before the default is considered.
            if (local || (Client.IsHosting && Client.LocalPlayer.IsNone && p.Slot == 0))
            {
                if (_editor?.TransferLocal(player, id) == true) continue;
            }
            else if (peer?.HasChannel(Limits.Channel) == true) continue;
            _server?.Welcome(player, true);
        }
    }

    internal static bool WaitForPeer(bool local, bool imports, NetPeerState? state, bool hasCharacterChannel) =>
        local ? imports : state is null or NetPeerState.Connecting || (imports && state == NetPeerState.Ready && hasCharacterChannel);

    [Command("figure", Description = "your character's figure: /figure for the refined one, /figure off for the game's body, /figure body on or off for the detailed body, /figure face on or off for the detailed face, /figure skinlight on, off or strong for the light under the skin, /figure strong, /figure waist -40")]
    private void Figure(CommandContext c, string? what = null, string? number = null, string? last = null)
    {
        if (!c.Source.IsPlayer) throw new CommandException("/figure changes the body of the player who types it");
        var me = c.Source.Player;
        var (reply, choice) = _server!.Command(me, what, number, last);
        c.Reply(reply);
        foreach (var line in LocalWarnings(me, choice, Client.IsClient, Client.IsHosting, Client.LocalPlayer,
                     () => CharacterEditor.NativeTabsAvailable, Lacks, Capabilities.Why))
            c.Reply(line);
    }

    internal static IEnumerable<string> LocalWarnings(EntityId player, Choice choice, bool isClient, bool isHosting,
        EntityId localPlayer, Func<bool> nativeTabs, Func<string, bool> lacks, Func<string, string> why)
    {
        if (!isClient || !isHosting || player.IsNone || localPlayer != player) yield break;
        if (choice.Light is not (null or SkinLight.Off) && lacks("vfx.subsurface"))
            yield return $"It is kept, but not drawn here: {why("vfx.subsurface")}";
        if (!nativeTabs())
            yield return "The Figure tab isn't available on this build.";
        if (lacks(CharacterBody.ProportionsCapability))
            yield return $"It is kept, but not drawn here: {why(CharacterBody.ProportionsCapability)}";
    }
}
