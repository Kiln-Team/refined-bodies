// SPDX-License-Identifier: MIT
// Refined Bodies: four tabs in the barber and in the character creator, "Figure", "Build", "Sculpt" and "Face", with figures to pick and sliders.
// Figure/ is the mathematics (plain classes), Editor/ the tabs, ServerPart what changes a character. A figure
// is nothing but bone sizes in the character's saved look (CharacterBody), so Kiln saves, sends and draws it.
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Fit;
using RefinedBodies.Net;
using Limits = RefinedBodies.Net.Limits;

namespace RefinedBodies;

public sealed class RefinedBodiesMod : Mod
{
    private readonly FigureBook _book = FigureBook.Embedded;
    private ModConfig<ServerSettings>? _settings;
    private NetChannel? _channel, _bounceChannel;
    private BounceSetting? _bounce;         // on a client only
    private FitSetting? _fitSetting;        // on a client only
    private ArmorFit? _fit;                 // on a client only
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
        _bounceChannel = Network.Channel(Limits.BounceChannel, Limits.BounceVersion, required: false, maxMessageBytes: 16)
            .Register<SetBounce>((m, _) => ChooseBounce(m.Percent), NetDirection.ToClient)
            .Register<SetArmorFit>((m, _) => _fitSetting?.Choose(m.On), NetDirection.ToClient);
        if (Client.IsClient) OpenOwnSettings();

        MovingHair.Define(Context.Files, Client.IsClient, Log);
        Context.Tick.Pre += OnTick;
        Words.Player = key => Context.Locale.TryGet(key, out var text) ? text : null;
        if (Client.IsClient) OpenTab();
        else SayMissing();
        Log.Info($"Refined Bodies {Context.Info.Version} loaded: {(_session is not null ? "tabs in the barber and the character creator" : "server part")}, texts in {string.Join(", ", Context.Locale.Languages)}: {string.Join(", ", Tabs.Ids.Select(Tabs.Title))}");
    }

    public override void OnUnload()
    {
        if (_bounce is not null && Ui.Screens.Available) Ui.Screens.UiTick -= OnFrame;
        _bounce?.Save(Environment.TickCount64, atOnce: true);
        _bounce = null;
        _fit?.Stop();
        _fit = null;
        _fitSetting = null;
        _editor?.Dispose();
        _editor = null;
        _session = null;
        Words.Player = null;
        _channel?.Dispose();
        _channel = null;
        _bounceChannel?.Dispose();
        _bounceChannel = null;
    }

    private void OpenOwnSettings()
    {
        var settings = Config.Register<ClientSettings>(ConfigKind.Client);
        _fitSetting = new FitSetting(settings);
        _fit = new ArmorFit(new KilnFitWorld(Log), () => _fitSetting?.On == true);
        _fitSetting.Changed += _fit.Again;
        _bounce = new BounceSetting(settings,
            (bones, strength) => CharacterBones.SetSpringStrength(bones, strength), () => Events.Enqueue(new BounceSaveEvent()));
        _bounce.Edited += () => _session?.Redraw();
        if (Ui.Screens.Available) Ui.Screens.UiTick += OnFrame;       // the menu too, where the mod's tick doesn't run
    }

    private void OnFrame(GameScreen screen)
    {
        _bounce?.TellAgain(Environment.TickCount64);
        _fit?.Frame(KilnFitWorld.ShowsMe(screen));
    }

    [Subscribe]
    private void OnBounceSave(BounceSaveEvent _) => _bounce?.Save(Environment.TickCount64);

    private void ChooseBounce(int percent)
    {
        if (_bounce is null) return;
        _bounce.Choose(percent);
        _bounce.Save(Environment.TickCount64, atOnce: true);
        _session?.Redraw();
    }

    private void OpenTab()
    {
        // Transfer creator choices even when this build has no native tabs.
        _editor = new LiveEditorGame(_book, Context, _server!, _channel!) { Springs = _bounce };
        if (!CharacterEditor.NativeTabsAvailable)
        {
            Log.Warn($"The tabs in the barber and the character creator don't work here ({Capabilities.Why(CharacterEditor.NativeTabsCapability)}) " +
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
        if (Tabs.Ids.Contains(e.TabId)) _session?.Refresh();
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

    [Subscribe]
    private void OnLookDisplaying(CharacterLookDisplayingEvent e)
    {
        SkinLight? saved = e.TryGetCarried<LightChoice>(LightChoice.Key, out var lc) &&
                           Enum.TryParse<SkinLight>(lc.Light, out var parsed) && Enum.IsDefined(parsed) ? parsed : null;
        var (wantBody, wantFace, light, bandages) = Displayed(
            e.TryGetCarried<BodyChoice>(BodyChoice.Key, out var bc) ? bc.On : null,
            e.TryGetCarried<BodyChoice>(BodyChoice.FaceKey, out var fc) ? fc.On : null,
            saved, e.TryGetCarried<BodyChoice>(BodyChoice.BandagesKey, out var wraps) ? wraps.On : null, _editor?.Pending(e.CharacterId), _settings?.Value ?? new ServerSettings());
        var next = NewFace.OfThisMod.Put(NewBody.OfThisMod.Put(e.Look, wantBody, light, bandages), wantFace, light);
        next = ContourBook.SyncMirrors(next);
        if (next != e.Look) e.Look = next;
    }

    /// <summary>What a character wears in the main menu, as the next world will dress it (<see cref="ServerPart"/>): its saved choice, then the one made in
    /// the creator that no world has taken yet, then the settings.</summary>
    internal static (bool Body, bool Face, SkinLight Light, bool Bandages) Displayed(bool? body, bool? face, SkinLight? light, bool? bandages, Choice? pending, ServerSettings defaults) =>
        (body ?? pending?.NewBody ?? defaults.NewBodyForEverybody, face ?? pending?.NewFace ?? defaults.NewFaceForEverybody,
            light ?? pending?.Light ?? SkinLight.On, bandages ?? pending?.Bandages ?? defaults.BandagesForEverybody);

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
        _bounce?.TellAgain(Environment.TickCount64);
        _fit?.Step();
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

    [Command("figure", Description = "your character's figure and contours: /figure for the refined one, /figure off for the game's body, /figure body on|off, /figure face on|off (its sliders: /face), /figure bandages on|off, /figure skinlight on|off|strong, /figure strong, /figure waist -40, /figure breastSize 50, /figure glutes 30, /figure gluteLift 20, /figure hipWidth 40, /figure bounce 0 to 400, off or default (how strongly the body springs on your PC), /figure armorfit auto|off (tuck the body in under armor on your PC)")]
    private void Figure(CommandContext c, string? what = null, string? number = null, string? last = null)
    {
        if (!c.Source.IsPlayer) throw new CommandException("/figure changes the body of the player who types it");
        var me = c.Source.Player;
        if (FigureCommand.ReadBounce(what, number, last, out var percent))
        {
            c.Reply(Bounce(me, percent));
            return;
        }
        if (FigureCommand.ReadArmorFit(what, number, last, out var fit))
        {
            c.Reply(Fits(me, fit));
            return;
        }
        var (reply, choice) = _server!.Command(me, what, number, last);
        c.Reply(reply);
        foreach (var line in LocalWarnings(me, choice, Client.IsClient, Client.IsHosting, Client.LocalPlayer,
                     () => CharacterEditor.NativeTabsAvailable, Lacks, Capabilities.Why))
            c.Reply(line);
    }

    [Command("face", Description = "your character's face: /face elven or another ready face, /face reset, /face jawWidth 20 or another slider from -100 to 100, /face nose for the sliders of the nose, /face nose reset")]
    private void Face(CommandContext c, string? what = null, string? number = null, string? last = null)
    {
        if (!c.Source.IsPlayer) throw new CommandException("/face changes the face of the player who types it");
        c.Reply(_server!.Face(c.Source.Player, what, number, last));
    }

    // Kiln runs the command where the world is. The host's own setting is right here, a guest's is on the guest's PC. Nothing is kept for them here.
    private string Bounce(EntityId player, int? percent)
    {
        if (_bounce is not null && Client.IsHosting && Client.LocalPlayer == player)
        {
            if (percent is { } mine) ChooseBounce(mine);
            return FigureCommand.DescribeBounce(_bounce.Percent) + (percent is not null && _bounce.NotSaved is { } why ? $" Only until you close the game: {why}" : "");
        }
        return ToGuest(percent, () => Network.PeerOf(player) is { } peer && peer.HasChannel(Limits.BounceChannel) ? message => _bounceChannel!.SendTo(peer, message) : null);
    }

    private string Fits(EntityId player, bool? on)
    {
        if (_fitSetting is not null && Client.IsHosting && Client.LocalPlayer == player)
        {
            if (on is { } mine) _fitSetting.Choose(mine);
            return FigureCommand.DescribeArmorFit(_fitSetting.On) + (on is not null && _fitSetting.NotSaved is { } why ? $" Only until you close the game: {why}" : "");
        }
        return ToGuest(on, () => Network.PeerOf(player) is { } peer && peer.HasChannel(Limits.BounceChannel) ? message => _bounceChannel!.SendTo(peer, message) : null);
    }

    internal static string ToGuest(bool? on, Func<Func<SetArmorFit, bool>?> open)
    {
        if (on is not { } wanted) return "Your PC keeps that: see \"Armor fit\" of Refined Bodies in the Kiln menu's settings. /figure armorfit auto or off changes it.";
        var send = open() ?? throw new CommandException("the armor fit needs Refined Bodies 1.1.1 or newer in your own game");
        return send(new SetArmorFit(wanted)) ? FigureCommand.DescribeArmorFit(wanted) : throw new CommandException("your game could not be reached. Try again.");
    }

    /// <param name="open">How to send to that player's game; null: it has no Refined Bodies that knows the setting.</param>
    internal static string ToGuest(int? percent, Func<Func<SetBounce, bool>?> open)
    {
        if (percent is not { } wanted)
            return "Your PC keeps that: see \"Bounce\" on the second page of the Sculpt tab. /figure bounce and a number from 0 to 400 changes it.";
        var send = open() ?? throw new CommandException("the bounce needs Refined Bodies 1.1.1 or newer in your own game");
        return send(new SetBounce(wanted)) ? FigureCommand.DescribeBounce(wanted) : throw new CommandException("your game could not be reached. Try again.");
    }

    internal static IEnumerable<string> LocalWarnings(EntityId player, Choice choice, bool isClient, bool isHosting,
        EntityId localPlayer, Func<bool> nativeTabs, Func<string, bool> lacks, Func<string, string> why)
    {
        if (!isClient || !isHosting || player.IsNone || localPlayer != player) yield break;
        if (choice.Light is not (null or SkinLight.Off) && lacks("vfx.subsurface"))
            yield return $"It is kept, but not drawn here: {why("vfx.subsurface")}";
        if (!nativeTabs())
            yield return "The tabs in the barber aren't available on this build.";
        if (lacks(CharacterBody.ProportionsCapability))
            yield return $"It is kept, but not drawn here: {why(CharacterBody.ProportionsCapability)}";
    }
}
