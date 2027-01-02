// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Fit;

/// <summary>What a mod says of a piece of armor; nothing for the game's own.</summary>
/// <param name="Bones">The bone set its model moves with ("mod:set"), or null.</param>
/// <param name="Hides">The parts of the body it hides.</param>
internal sealed record Piece(string? Bones, IReadOnlyCollection<string> Hides)
{
    public static readonly Piece Game = new(null, []);

    public bool HidesPart(string part) => Hides.Any(h => Bare(h).Equals(part, StringComparison.OrdinalIgnoreCase));

    private static string Bare(string name) => name.StartsWith("BodyPart_", StringComparison.OrdinalIgnoreCase) ? name[9..] : name.StartsWith("Body", StringComparison.OrdinalIgnoreCase) ? name[4..] : name;
}

/// <summary>A player's body in this game's world.</summary>
/// <param name="Body">Another number: another body, which has none of our turns yet.</param>
/// <param name="Top">The item one sees on the upper body, 0 for none; null: not readable now.</param>
/// <param name="Legs">The same for the lower body.</param>
/// <param name="Covered">The regions something worn hides, as the game draws them now.</param>
internal readonly record struct Dressed(EntityId Who, uint Body, uint? Top, uint? Legs, Tuck Covered = Tuck.None);

/// <summary>Kiln's calls, separate from the rules so that tests can dress players in memory.</summary>
internal interface IFitWorld
{
    /// <summary>Another number: another world.</summary>
    uint World { get; }
    EntityId Me { get; }
    IEnumerable<Dressed> Players();
    /// <summary>What a mod made of the item; <see cref="Piece.Game"/>: no mod did.</summary>
    Piece PieceOf(uint item);
    /// <summary>The loaded bone sets.</summary>
    IReadOnlyCollection<string> Sets { get; }
    /// <summary>False: the bone isn't there yet.</summary>
    bool Turn(EntityId who, string bone, BoneTurn turn);
    void Free(EntityId who, string bone);
    /// <summary>Whether our turn is still on that bone.</summary>
    bool Holds(EntityId who, string bone);
    /// <summary>This player's own saved shape; null: this PC doesn't know it (a guest).</summary>
    BodyShape? MyShape();
    /// <summary>Shows a shape in the game's pictures of the player, null: its own again.</summary>
    void Picture(BodyShape? shape);
}

/// <summary>Tucks the body in under armor that neither hides it nor moves with its bones, so that it doesn't poke through. Each game does it for the players
/// it draws, for itself: nothing is saved, sent or written into a character, and the sliders never see it.</summary>
internal sealed class ArmorFit(IFitWorld world, Func<bool> on)
{
    public const int LookEvery = 6, CheckEvery = 60;    // steps

    private readonly record struct Done(uint Body, Tuck Tuck, bool All);
    private readonly Dictionary<EntityId, Done> _done = [];
    private readonly Dictionary<uint, Piece> _pieces = [];
    private uint _world;
    private int _step;
    private volatile bool _now;
    private (BodyShape? Own, Tuck Tuck, int Sets) _from;
    private volatile BodyShape? _picture;
    private BodyShape? _shown;
    private int _frames;

    /// <summary>The setting has changed: looked at with the next step. Any thread.</summary>
    public void Again() => _now = true;

    /// <summary>What to tuck in under these pieces. A region without armor over it, or with armor that follows the body or hides it, keeps its full contours.</summary>
    public static Tuck Needed(uint top, uint legs, Func<uint, Piece> pieceOf) =>
        (Stiff(top, pieceOf, "Chest") ? Tuck.Chest : Tuck.None) | (Stiff(legs, pieceOf, "Crotch", "UpperLegs") ? Tuck.Hips : Tuck.None);

    /// <param name="parts">What the region's bones move: a piece that leaves one of them to be seen doesn't hide the region.</param>
    private static bool Stiff(uint item, Func<uint, Piece> pieceOf, params string[] parts) =>
        item != 0 && pieceOf(item) is var piece && !(piece.Bones is { } set && ContourBook.IsRig(set)) && !parts.All(piece.HidesPart);

    /// <summary>What is on a player now. Tests.</summary>
    internal Tuck On(EntityId who) => _done.TryGetValue(who, out var done) ? done.Tuck : Tuck.None;

    /// <summary>Every step of the world this game draws. Tick thread.</summary>
    public void Step()
    {
        if (!_now && _step++ % LookEvery != 0) return;
        _now = false;
        if (_world != world.World)
        {
            // Kiln took the turns with the world. What an item is can have changed too.
            _world = world.World;
            _done.Clear();
            _pieces.Clear();
        }
        var check = _step % CheckEvery <= LookEvery;
        var sets = world.Sets;
        var mine = TuckBook.BodySets.Where(sets.Contains).ToArray();
        var me = world.Me;
        var wanted = on();
        var seen = new HashSet<EntityId>();
        foreach (var player in world.Players())
        {
            if (!seen.Add(player.Who)) continue;
            if (wanted && (player.Top is null || player.Legs is null)) continue;    // as it was
            var tuck = wanted ? Needed(player.Top!.Value, player.Legs!.Value, PieceOf) & ~player.Covered : Tuck.None;
            var before = _done.GetValueOrDefault(player.Who, new Done(player.Body, Tuck.None, true));
            if (before.Body != player.Body) before = before with { Body = player.Body, All = before.Tuck == Tuck.None };    // another body under the same id
            if (check && before is { All: true, Tuck: not Tuck.None } && mine.Any(set => TuckBook.Bones.Any(b => before.Tuck.HasFlag(b.Region) && !world.Holds(player.Who, $"{set}/{b.Name}"))))
                before = before with { All = false };
            if (before.Tuck != tuck || !before.All) before = Put(player, before.Tuck, tuck, mine);
            _done[player.Who] = before;
        }
        foreach (var gone in _done.Keys.Where(who => !seen.Contains(who)).ToArray()) _done.Remove(gone);
        DrawPicture(me.IsNone ? Tuck.None : On(me), sets);
    }

    private Done Put(Dressed player, Tuck before, Tuck tuck, string[] sets)
    {
        var all = true;
        foreach (var set in sets)
            foreach (var bone in TuckBook.Bones)
            {
                var name = $"{set}/{bone.Name}";
                if (tuck.HasFlag(bone.Region)) all &= world.Turn(player.Who, name, bone.Turn);
                else if (before.HasFlag(bone.Region)) world.Free(player.Who, name);
            }
        return new Done(player.Body, tuck, all);
    }

    private Piece PieceOf(uint item)
    {
        if (_pieces.TryGetValue(item, out var known)) return known;
        return _pieces[item] = world.PieceOf(item);
    }

    private void DrawPicture(Tuck tuck, IReadOnlyCollection<string> sets)
    {
        var own = tuck == Tuck.None ? null : world.MyShape();
        var from = (own, tuck, sets.Count);
        if (from == _from) return;
        _from = from;
        _picture = own is null ? null : TuckBook.Shown(own, tuck, sets);
    }

    /// <summary>Every frame of the game's screens: its inventory, character and dye pages show the player in a picture of its own, which no turn reaches. Kiln takes
    /// the shape back when the page closes. At the barber and in the creator the picture is the one being edited and stays so. UI thread.</summary>
    /// <param name="page">One of those pages is open, and no editor.</param>
    public void Frame(bool page)
    {
        if (!page)
        {
            _frames = 0;
            _shown = null;
            return;
        }
        // Kiln may see the page a frame after us, and takes no shape before that.
        var picture = _picture;
        var first = _frames < 3;
        if (first) _frames++;
        if (ReferenceEquals(picture, _shown) && (!first || picture is null)) return;
        world.Picture(picture);
        _shown = picture;
    }

    /// <summary>Everything back, at the mod's unload.</summary>
    public void Stop()
    {
        foreach (var (who, done) in _done)
            foreach (var set in TuckBook.BodySets)
                foreach (var bone in TuckBook.Bones.Where(b => done.Tuck.HasFlag(b.Region))) world.Free(who, $"{set}/{bone.Name}");
        _done.Clear();
    }
}
