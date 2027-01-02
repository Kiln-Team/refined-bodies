// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Text.Json;
using Kiln;

namespace RefinedBodies.Fit;

/// <summary>The players this game draws and what one sees them wear, by Kiln's calls. It reads like Kiln's own worn effects do: a hidden slot shows nothing, vanity
/// goes before armor, and where another player's bags are closed to this PC, the picture the server sent counts.</summary>
internal sealed class KilnFitWorld(Logger log) : IFitWorld
{
    private const int MostPlayers = 16;
    private static readonly (PlayerGearSlots Flag, PlayerEquipSlot Vanity, PlayerEquipSlot Armour, VisualSlot Slot, int Index)[] Places =
    [
        (PlayerGearSlots.UpperBody, PlayerEquipSlot.VanityUpperBody, PlayerEquipSlot.ArmourUpperBody, VisualSlot.UpperBody, (int)BodyPart.ArmorUpperBody),
        (PlayerGearSlots.LowerBody, PlayerEquipSlot.VanityLowerBody, PlayerEquipSlot.ArmourLowerBody, VisualSlot.LowerBody, (int)BodyPart.ArmorLowerBody),
    ];

    private (int Size, int Mask, int First, int Stride)? _equipment;
    private (int Size, int Mask)? _render;
    private byte[] _equipmentBytes = [], _renderBytes = [];
    private bool _looked, _said;

    public uint World => Client.InGame ? Client.ClientWorldSession : 0;
    public EntityId Me => Client.LocalPlayer;
    public IReadOnlyCollection<string> Sets => [.. CharacterBones.Sets.Select(s => s.Name)];

    public IEnumerable<Dressed> Players()
    {
        var found = new List<Dressed>();
        if (!Client.InGame || !WorldConcurrent.IsAvailable || !PlayerStates.Available || !Layout()) return found;
        var me = Client.LocalPlayer;
        var host = Client.IsHosting;
        if (host && Kiln.Players.Available)
        {
            foreach (var player in Kiln.Players.All)
                if (!player.Entity.IsNone) Add(player.Entity);
        }
        else
        {
            // A guest's Kiln has no list of the others. Only those in this game's world open.
            if (!me.IsNone) Add(me);
            for (var id = 1u; id <= MostPlayers; id++)
                if (id != me.Value) Add(new EntityId(id));
        }
        return found;

        void Add(EntityId who)
        {
            var body = WorldConcurrent.Open(who, WorldKind.Client);
            if (body.IsOk) found.Add(Look(who, body.Value, host || who == me));
        }
    }

    private Dressed Look(EntityId who, ConcurrentEntity body, bool known)
    {
        var equipment = WorldConcurrent.ReadBytes(body, "Equipment", _equipmentBytes);
        var render = WorldConcurrent.ReadBytes(body, "RenderEquipment", _renderBytes);
        var (sent, drawn) = (equipment.Status == ReadStatus.Ok, render.Status == ReadStatus.Ok);
        var worn = PlayerStates.EquipmentOf(who);
        var shown = PlayerStates.GearVisibilityOf(who)?.Shown;
        if ((!sent && !drawn) || (known && (worn is null || shown is null))) return new Dressed(who, body.Generation, null, null);
        var hidden = (sent ? Word(_equipmentBytes, _equipment!.Value.Mask) : 0) | (drawn ? Word(_renderBytes, _render!.Value.Mask) : 0);
        var items = Places.Select(p => Visible(shown is { } s && (s & p.Flag) == 0 || (hidden & 1u << p.Index) != 0,
            worn?[p.Vanity].Id ?? 0, worn is null ? null : worn[p.Armour].Id is var armour && (known || armour != 0) ? armour : null,
            sent ? Word(_equipmentBytes, _equipment!.Value.First + p.Index * _equipment.Value.Stride) : 0, Visuals.Effective(who, p.Slot))).ToArray();
        return new Dressed(who, body.Generation, items[0], items[1], Covered(hidden));
    }

    /// <summary>The item one sees in a place, 0 for none.</summary>
    /// <param name="armour">Null: this PC can't see into that player's bags.</param>
    /// <param name="sent">What the server says they look like.</param>
    internal static uint Visible(bool hidden, uint vanity, uint? armour, uint sent, VisualOverride? changed)
    {
        if (hidden || changed is { Hidden: true }) return 0;
        var item = vanity != 0 ? vanity : armour ?? sent;
        return changed is { Item: { } other } && (item != 0 || (changed.Value.Flags & VisualOverrideFlags.ApplyWhenEmpty) != 0) ? other.Value : item;
    }

    /// <summary>The game's mask of what isn't drawn: what each worn piece hides, one bit for a part of the body. The glutes reach into the upper legs (since 1.1.1),
    /// so the hips are covered when neither is drawn.</summary>
    internal static Tuck Covered(uint hidden) =>
        ((hidden & 1u << (int)BodyPart.Chest) != 0 ? Tuck.Chest : Tuck.None) | ((hidden & HipParts) == HipParts ? Tuck.Hips : Tuck.None);

    private const uint HipParts = 1u << (int)BodyPart.Crotch | 1u << (int)BodyPart.UpperLegs;

    private static uint Word(byte[] data, int at) => at >= 0 && at <= data.Length - 4 ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at)) : 0;

    private bool Layout()
    {
        if (_looked) return _equipment is not null && _render is not null;
        if (!GameTypes.Available) return false;
        _looked = true;
        if (GameTypes.Find("keen::ecs::Equipment") is { } type && type.Field("visualMask") is { Type.Size: 4 } mask && type.Field("equipmentVisuals") is { } field &&
            field.Type.Resolved is { ArrayLength: 24, Inner: { } visual } && visual.Resolved.Field("itemInstance") is { } instance &&
            instance.Type.Resolved.Field("itemId") is { Type.Size: 4 } item)
            _equipment = (type.Size, mask.Offset, field.Offset + instance.Offset + item.Offset, visual.Size);
        if (GameTypes.Find("keen::ecs::RenderEquipment") is { } render && render.Field("hideMask") is { Type.Size: 4 } hide) _render = (render.Size, hide.Offset);
        if (_equipment is null || _render is null)
        {
            log.Warn("This game keeps what players wear in another way than known: bodies are not tucked in under armor.");
            return false;
        }
        (_equipmentBytes, _renderBytes) = (new byte[_equipment.Value.Size], new byte[_render.Value.Size]);
        return true;
    }

    public Piece PieceOf(uint item)
    {
        try
        {
            foreach (var (mod, report) in Blocks.Report())
                foreach (var name in report.Blocks)
                    if (Blocks.Find(name, mod)?.Id == item) return Read(Blocks.Lowered(name, mod));
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or JsonException)
        {
            if (!_said) log.Warn($"What mods' armor does to the body could not be read: {e.Message}");
            _said = true;
        }
        return Piece.Game;
    }

    /// <summary>Kiln's report of a block: its "worn" has the bone set by its full name and what the piece hides.</summary>
    internal static Piece Read(string? report)
    {
        if (report is null) return Piece.Game;
        using var json = JsonDocument.Parse(report);
        if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("worn", out var worn) || worn.ValueKind != JsonValueKind.Object) return Piece.Game;
        return new Piece(worn.TryGetProperty("bones", out var bones) && bones.ValueKind == JsonValueKind.String ? bones.GetString() : null,
            worn.TryGetProperty("hides", out var hides) && hides.ValueKind == JsonValueKind.Array
                ? [.. hides.EnumerateArray().Where(h => h.ValueKind == JsonValueKind.String).Select(h => h.GetString()!)] : []);
    }

    public bool Turn(EntityId who, string bone, BoneTurn turn) => CharacterBones.Set(who, bone, turn);
    public void Free(EntityId who, string bone) => CharacterBones.Clear(who, bone);
    public bool Holds(EntityId who, string bone) => CharacterBones.Of(who, bone).Any(t => t.Mod == "refined-bodies");

    // A guest's Kiln tells nobody the shape of their own character outside the barber.
    public BodyShape? MyShape() => Client.IsHosting && !Client.LocalPlayer.IsNone && CharacterEditor.PreviewShapeAvailable ? CharacterBody.Of(Client.LocalPlayer) : null;

    public void Picture(BodyShape? shape)
    {
        try
        {
            CharacterEditor.SetPreviewShape(shape);
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException)
        {
            if (!_said) log.Warn($"The player's own picture shows the full contours under armor: {e.Message}");
            _said = true;
        }
    }

    /// <summary>The game's pages with a picture of the player (Kiln's SetPreviewShape).</summary>
    public static bool ShowsMe(GameScreen screen) => screen.Hud is HudScreen.InGameMenu or HudScreen.Character or HudScreen.Backpack or HudScreen.ItemTinting && !CharacterEditor.IsOpen;
}
