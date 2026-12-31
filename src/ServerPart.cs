// SPDX-License-Identifier: MIT
using System.Runtime.CompilerServices;
using Kiln;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies;

/// <param name="NewFace">The switch: also on for a character whose face has no version of ours, so that one picked later gets it.</param>
internal sealed record FigureNow(BodyShape Shape, int[] Values, bool NewBody, bool NewFace, bool FaceFits, BodyType Body, SkinLight Light = SkinLight.On, int[]? Contours = null);

/// <summary>Kiln's tick-thread operations, separate from the rules so that tests can use a character in memory.</summary>
internal interface IFigureWorld
{
    CharacterKey Who(EntityId player);
    CharacterLook? Look(EntityId player);
    bool Set(EntityId player, CharacterLook look);
    /// <summary>Null: this character never got or chose a figure. Else <see cref="FigureChoice.Known"/>.</summary>
    int? Figure(CharacterKey key);
    bool? Body(CharacterKey key);
    bool? Face(CharacterKey key);
    SkinLight? Light(CharacterKey key);
    void Record(CharacterKey key, Choice choice);
}

internal sealed class FigureWorld(Func<EntityId, bool> waiting, Logger log) : IFigureWorld
{
    private readonly HashSet<(CharacterKey, string)> _warned = [];

    public CharacterKey Who(EntityId player) =>
        !player.IsNone && !waiting(player) && Capabilities.Is("kiln.players") && Players.Find(player) is { InGame: true } &&
        Capabilities.Is("kiln.saves") && Saves.WorldDataReady ? CharacterData.KeyOf(player) : default;

    public CharacterLook? Look(EntityId player) => Appearance.Of(player);
    public bool Set(EntityId player, CharacterLook look) => Appearance.Set(player, look);
    public int? Figure(CharacterKey key) => !Capabilities.Is("kiln.saves") || !CharacterData.Carried.Contains(key, FigureChoice.Key) ? null
        : Read<FigureChoice>(key, FigureChoice.Key)?.Known ?? 0;
    public bool? Body(CharacterKey key) => Read<BodyChoice>(key, BodyChoice.Key)?.On;
    public bool? Face(CharacterKey key) => Read<BodyChoice>(key, BodyChoice.FaceKey)?.On;

    public SkinLight? Light(CharacterKey key) =>
        Read<LightChoice>(key, LightChoice.Key) is { } choice &&
        Enum.TryParse<SkinLight>(choice.Light, out var light) && Enum.IsDefined(light) ? light : null;

    private T? Read<T>(CharacterKey key, string what) where T : class
    {
        if (!Capabilities.Is("kiln.saves")) return null;
        try
        {
            var got = CharacterData.Carried.TryGet<T>(key, what, out var choice) ? choice : null;
            _warned.Remove((key, what));
            return got;
        }
        catch (InvalidDataException e)
        {
            if (_warned.Add((key, what))) log.Warn($"Could not read carried {what} for {key}: {e.Message}");
            return null;
        }
    }

    private void Write<T>(CharacterKey key, string what, T value) where T : class
    {
        CharacterData.Carried.Set(key, what, value);
        _warned.Remove((key, what));
    }

    public void Record(CharacterKey key, Choice choice)
    {
        if (!Capabilities.Is("kiln.saves")) return;
        var known = OldFigures.Embedded.Count;
        if (choice.Figure && Figure(key) != known) Write(key, FigureChoice.Key, new FigureChoice { On = true, Known = known });
        if (choice.NewBody is { } body && Body(key) != body) Write(key, BodyChoice.Key, new BodyChoice { On = body });
        if (choice.NewFace is { } face && Face(key) != face) Write(key, BodyChoice.FaceKey, new BodyChoice { On = face });
        if (choice.Light is { } light && Light(key) != light) Write(key, LightChoice.Key, new LightChoice { Light = light.ToString() });
    }
}

/// <summary>One small burst per connection. Looking and saving have separate allowances so an immediate Keep works.</summary>
internal sealed class Requests
{
    private long _next;
    public bool Admit(long now)
    {
        if (_next > now + 400) return false;
        _next = Math.Max(now, _next) + 200;
        return true;
    }
}

/// <summary>The server and the host's own character. The player comes from Kiln, never from a message.</summary>
internal sealed class ServerPart(FigureBook book, NewBody newBody, NewFace newFace, Func<ServerSettings> settings, IFigureWorld world)
{
    internal static string Loading => Words.English("note.loading");
    private readonly ConditionalWeakTable<NetPeer, Requests> _reads = new(), _writes = new();

    public NewBody NewBody => newBody;
    public NewFace NewFace => newFace;

    public void Receive(Ask ask, NetContext c)
    {
        if (_reads.GetOrCreateValue(c.Sender).Admit(Environment.TickCount64)) c.Reply(Answer(ask, c.Player));
    }

    public void Receive(Wear wear, NetContext c)
    {
        if (_writes.GetOrCreateValue(c.Sender).Admit(Environment.TickCount64)) c.Reply(Answer(wear, c.Player));
    }

    public Guid Character(EntityId player) => world.Who(player).Id;

    public FigureNow? Read(EntityId player)
    {
        var key = world.Who(player);
        if (key.Id == Guid.Empty || world.Look(player) is not { } look) return null;
        var fits = newFace.Fits(look);
        return new(look.Shape, book.Values(look.Shape), newBody.IsOn(look), fits ? newFace.IsOn(look) : newFace.Exists && WantsFace(key), fits, look.Body, Light(key), ContourBook.Values(look.Shape));
    }

    /// <summary>Use one look change for both edits. Never persist a switch or choice if another mod refuses the change.</summary>
    public bool Put(EntityId player, IReadOnlyList<int>? values, Choice choice, IReadOnlyList<int>? contours = null)
    {
        var key = world.Who(player);
        if (key.Id == Guid.Empty || world.Look(player) is not { } look) return false;
        var shape = values is null ? look.Shape : book.With(look.Shape, values);
        if (contours is not null) shape = ContourBook.With(shape, contours);
        var next = shape == look.Shape ? look : look with { Shape = shape };
        var light = choice.Light ?? Light(key);
        next = newFace.Put(newBody.Put(next, choice.NewBody, light), choice.NewFace, light);
        if (next != look && !world.Set(player, next)) return false;
        world.Record(key, choice);
        return true;
    }

    public (string Reply, Choice Choice) Command(EntityId player, string? what, string? number = null, string? last = null)
    {
        var now = Read(player) ?? throw new CommandException("your character isn't ready yet: try again in a moment");
        var (values, contours, choice) = FigureCommand.Read(book, now.Body, now.Values, now.Contours ?? ContourBook.Zero(), what, number, last);
        if (!newBody.Exists) choice = choice with { NewBody = null };
        if (!newFace.Exists) choice = choice with { NewFace = null };
        if (choice.Light is { } light && !newBody.Has(light) && !newFace.Has(light)) choice = choice with { Light = null };
        if (choice == Choice.None) throw new CommandException("this version of the mod doesn't have that model");
        if (!Put(player, values, choice, contours)) throw new CommandException("another mod refused the change");
        var after = world.Look(player) ?? throw new CommandException("your character isn't ready yet: try again in a moment");
        return (FigureCommand.Describe(book, choice, Worn(after)), choice);
    }

    private WornLook Worn(CharacterLook look) =>
        new(book.Values(look.Shape), newBody.Worn(look), newFace.Worn(look), newFace.Fits(look),
            [.. newBody.Lights(look).Concat(newFace.Lights(look)).Distinct()], ContourBook.Values(look.Shape));

    /// <summary>Only the first eligible join can supply a figure. Changing a hairstyle or removing a mod's bones
    /// does not reinstate a previously granted figure. Never infer a choice from height alone. An unchanged Refined of an
    /// earlier version becomes today's, unless this version's sliders set those sizes.</summary>
    public void Welcome(EntityId player, bool joining)
    {
        var key = world.Who(player);
        if (key.Id == Guid.Empty || world.Look(player) is not { } look) return;
        var figure = world.Figure(key);
        var renewed = joining ? OldFigures.Embedded.Renew(look.Shape, look.Body, figure ?? 0) : null;
        var give = joining && settings().NewFigureForEverybody && figure is null && look.Shape.Proportions is null;
        var next = renewed is not null ? look with { Shape = renewed }
            : give ? look with { Shape = book.With(look.Shape, book.Picks[1].For(look.Body)) } : look;
        if (Dress(player, key, look, next) && (give || renewed is not null)) world.Record(key, Choice.None with { Figure = true });
    }

    /// <summary>After the barber's Apply. One of the game's or a mod's presets takes the new body's parts off, and can change the
    /// sex: the body goes back on, and a figure that was picked and not changed by hand follows. The face depends on the one picked
    /// now: ours comes and goes with the game's face it belongs to. Another mod's head stays.</summary>
    public void AfterBarber(EntityId player, BodyType before)
    {
        var key = world.Who(player);
        if (key.Id == Guid.Empty || world.Look(player) is not { } look) return;
        var next = look;
        if (look.Body != before && look.Shape.Proportions is not null)
        {
            var pick = book.Picks.Skip(1).FirstOrDefault(p => book.Matches(look.Shape, p.For(before)));
            if (pick is not null) next = look with { Shape = book.With(look.Shape, pick.For(look.Body)) };
        }
        Dress(player, key, look, next);
    }

    private SkinLight Light(CharacterKey key) => world.Light(key) ?? SkinLight.On;
    private bool WantsFace(CharacterKey key) => world.Face(key) ?? settings().NewFaceForEverybody;

    // The new body and face as this character's player, or else the server, wants them, and everything in one change of the look.
    private bool Dress(EntityId player, CharacterKey key, CharacterLook look, CharacterLook next)
    {
        next = newBody.Put(next, world.Body(key) ?? settings().NewBodyForEverybody, Light(key));
        next = newFace.Put(next, WantsFace(key), Light(key));
        next = ContourBook.SyncMirrors(next);
        return next == look || world.Set(player, next);
    }

    public Has Answer(Ask ask, EntityId player)
    {
        var key = world.Who(player);
        if (key.Id == Guid.Empty || world.Look(player) is null) return NotReady(ask.Request);
        Choice? mine = null;
        foreach (var (character, choice) in ask.Chosen)
        {
            if (character != key.Id) continue;
            if (mine is not null) return Now(ask.Request, key, player, false, "duplicate choice");
            mine = choice;
        }
        // A retry after a lost reply must never undo a later change in the barber.
        if (mine is not null)
        {
            if (world.Body(key) is not null) mine = mine with { NewBody = null };
            if (world.Face(key) is not null) mine = mine with { NewFace = null };
            if (mine != Choice.None && !Put(player, null, mine)) return Now(ask.Request, key, player, false, Words.English("note.refused"));
            Welcome(player, true);
        }
        return Now(ask.Request, key, player, mine is not null, "");
    }

    public Has Answer(Wear wear, EntityId player)
    {
        var key = world.Who(player);
        if (key.Id == Guid.Empty || key.Id != wear.Character) return NotReady(wear.Request);
        int[]? values = null;
        int[]? contours = null;
        if (wear.Values is not null)
        {
            if (!wear.Choice.Figure) return Now(wear.Request, key, player, false, "unexpected slider values");
            if (CheckAll(book, wear.Values, out values, out contours) is { } wrong) return Now(wear.Request, key, player, false, wrong);
        }
        return Now(wear.Request, key, player, false, Put(player, values, wear.Choice, contours) ? "" : Words.English("note.refused"));
    }

    public static string? Check(FigureBook book, IReadOnlyList<(string Part, long Value)> input, out int[] values)
    {
        values = new int[book.Parts.Count];
        if (input.Count != values.Length) return "wrong number of parts";
        var seen = new bool[values.Length];
        foreach (var (part, value) in input)
        {
            var i = book.Find(part);
            if (i < 0 || book.Parts[i].Id != part) return "unknown part of the body";
            if (seen[i]) return $"{part} twice";
            if (value is < FigureBook.Least or > FigureBook.Most) return $"{part} is outside {FigureBook.Least} to {FigureBook.Most}";
            seen[i] = true;
            values[i] = (int)value;
        }
        return null;
    }

    /// <summary>Validates all 15 figure proportion sliders plus the own-bone contour sliders carried in <see cref="Wear"/>/<see cref="Has"/>: all of
    /// them or none, because one that is missing would count as 0.</summary>
    public static string? CheckAll(FigureBook book, IReadOnlyList<(string Part, long Value)> input, out int[] values, out int[]? contours)
    {
        values = new int[book.Parts.Count];
        contours = null;
        var seenFig = new bool[values.Length];
        var seenCon = new bool[ContourBook.Parts.Count];
        var figCount = 0;
        foreach (var (part, value) in input)
        {
            if (value is < FigureBook.Least or > FigureBook.Most) return $"{part} is outside {FigureBook.Least} to {FigureBook.Most}";
            var fi = book.Find(part);
            if (fi >= 0 && book.Parts[fi].Id == part)
            {
                if (seenFig[fi]) return $"{part} twice";
                seenFig[fi] = true;
                values[fi] = (int)value;
                figCount++;
                continue;
            }
            var ci = ContourBook.Find(part);
            if (ci >= 0 && ContourBook.Parts[ci].Id == part)
            {
                if (seenCon[ci]) return $"{part} twice";
                seenCon[ci] = true;
                contours ??= ContourBook.Zero();
                contours[ci] = (int)value;
                continue;
            }
            return "unknown part of the body";
        }
        if (figCount != values.Length || (contours is not null && seenCon.Contains(false))) return "wrong number of parts";
        return null;
    }

    public static Has NotReady(uint request) => new(request, Guid.Empty, false, [], false, false, Loading);

    private Has Now(uint request, CharacterKey key, EntityId player, bool taken, string refused) => Read(player) is { } now
        ? new Has(request, key.Id, taken, PackValues(book, now.Values, now.Contours), now.NewBody, now.NewFace, refused)
        : NotReady(request);

    internal static (string Part, long Value)[] PackValues(FigureBook book, IReadOnlyList<int> values, IReadOnlyList<int>? contours)
    {
        var list = new List<(string, long)>(book.Parts.Count + ContourBook.Parts.Count);
        for (var i = 0; i < book.Parts.Count; i++) list.Add((book.Parts[i].Id, values[i]));
        if (contours is not null)
            for (var i = 0; i < ContourBook.Parts.Count && i < contours.Count; i++)
                list.Add((ContourBook.Parts[i].Id, contours[i]));
        return [.. list];
    }
}
