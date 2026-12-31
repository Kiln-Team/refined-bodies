// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Editor;

/// <summary>Which screen is open, and who keeps the character.</summary>
internal enum Where
{
    Closed,

    /// <summary>The character creator: Kiln carries the draft into the new character.</summary>
    Creator,

    /// <summary>The barber in a world this game runs: Kiln applies the draft with the barber's own Apply.</summary>
    OwnWorld,

    /// <summary>The barber on somebody else's server: the server part of this mod is asked.</summary>
    Server,
}

/// <summary>How a character is, as far as the one who keeps it says. <paramref name="Shape"/> null: only the values are known
/// (a server doesn't send the rest). <paramref name="Light"/> null: not known from the answer.</summary>
internal sealed record Known(int[] Values, bool NewBody, bool NewFace, BodyShape? Shape, string Refused = "", SkinLight? Light = null, int[]? Contours = null);

/// <summary>What the tab asks of the game and of the network. Any thread; no answer comes back inside the call.</summary>
internal interface IEditorGame
{
    /// <summary>The look on the screen, with what the player changed there; null when no screen is open.</summary>
    CharacterLook? Draft { get; }

    bool SetDraft(CharacterLook look);

    /// <summary>Whether Kiln itself keeps the draft's shape when the barber is applied there.</summary>
    bool KilnKeepsDraft(Where where);

    /// <summary>Asks the one who keeps the character how it is. False: nobody there can answer.</summary>
    bool Ask(Where where, Action<Known> answer);

    /// <summary>Has the character shaped now, own-bone contours included. False: it could not be sent.</summary>
    bool Wear(Where where, int[]? values, int[]? contours, Choice choice, Action<Known> answer);

    /// <summary>The player chose a body model for a character that isn't in a world yet.</summary>
    void Remember(Guid character, Choice choice);

    NewBody NewBody { get; }
    NewFace NewFace { get; }

    /// <summary>Whether the game's large figure shows what is changed here.</summary>
    bool FigureShows { get; }

    /// <summary>The part the character wears in the world in place of the game's own; None: a mod hid the slot.</summary>
    LookItemRef? Worn(BodyPartSlot slot) => null;

    /// <summary>The game's own part of the look's face.</summary>
    LookItemRef? GamePart(CharacterLook look, BodyPartSlot slot) => null;

    /// <summary>Shows a look on the large figure without drafting it. Null: the draft again.</summary>
    void Preview(CharacterLook? look) { }

    /// <summary>Shows the tab as it is now.</summary>
    void Show(TabState state);
}

/// <summary>All the tab shows. Immutable. A model switch is null when the package has no such model.</summary>
/// <param name="Figure">Which of the book's figures a slider goes back to: the last one picked, or the nearest.</param>
/// <param name="FaceFits">Whether the face on the screen has a version of ours.</param>
internal sealed record TabState(Where Where, BodyType Body, BodyShape Shape, int[] Values, int Figure, int Page, bool Ready,
    bool Unsaved, bool? NewBody, bool? NewFace, bool FaceFits, string Note, int[]? Contours = null);

/// <summary>The tab's rules: what a click changes, and when a character is touched. Callbacks may come from any thread.</summary>
internal sealed class EditorSession(FigureBook book, IEditorGame game)
{
    private readonly object _gate = new();
    private int _visit;                     // each opening of a screen; an answer to an earlier one is dropped
    private Where _where;
    private BodyShape _shape = BodyShape.Normal;
    private int[] _values = new int[book.Parts.Count];
    private int[] _contours = ContourBook.Zero();
    private bool _newBody, _newFace, _ready, _bodyTouched, _faceTouched, _figureTouched, _askAgain;
    private bool _switched;                 // "Detail" was clicked on this visit
    private CharacterLook? _preview;
    private SkinLight _light;
    private int? _pick;                     // while the values are exactly this figure's
    private int? _figure;                   // the one a slider goes back to; null: not known yet
    private int? _savedPick;
    private int? _savedFigure;
    private Known? _saved;
    private BodyType _body;
    private BodyType? _openedBody;
    private CharacterLook? _shown;
    private CharacterPresetRef? _face;      // the one the screen opened with
    private BodyShape? _drafted;
    private bool _hasOtherDraft;
    private int _page;
    private string _note = "";

    public void Open(Where where, ServerSettings defaults)
    {
        lock (_gate)
        {
            _visit++;
            _where = where;
            _page = 0;
            _note = "";
            _pick = null;
            _saved = null;
            _savedPick = null;
            _savedFigure = null;
            _drafted = null;
            _hasOtherDraft = false;
            _switched = false;
            _preview = null;                // Kiln clears it with the screen
            _figureTouched = _bodyTouched = _faceTouched = _newBody = _newFace = false;
            _light = SkinLight.On;
            var draft = _shown = game.Draft;
            _body = draft?.Body ?? default;
            _openedBody = draft?.Body;
            _face = draft?.Preset;
            _shape = draft?.Shape ?? BodyShape.Normal;
            _values = book.Values(_shape);
            _contours = ContourBook.Values(_shape);
            _ready = where == Where.Creator;
            _figure = _ready ? book.Nearest(_body, _values) : null;
            if (where == Where.Creator)
            {
                _newBody = defaults.NewBodyForEverybody && game.NewBody.Exists;
                _newFace = defaults.NewFaceForEverybody && game.NewFace.Exists;
                if (_newBody || _newFace) PutDraft(false);
            }
            else
            {
                Ask();
            }
            Show();
        }
    }

    /// <summary>The player may have changed sex or skin on another tab.</summary>
    public void Refresh()
    {
        lock (_gate)
        {
            if (_where == Where.Closed) return;
            if (!_ready && _askAgain) Ask();
            Follow();
            Show();
        }
    }

    private void Ask()
    {
        var visit = _visit;
        _askAgain = !game.Ask(_where, known => Learn(visit, known));
        _note = Words.Of(_askAgain ? "note.noMod" : "note.loading");
    }

    // One of the game's or a mod's presets can change the sex and the face, and take the models off, while this tab is hidden. Only a
    // picked figure follows the new sex. After a manual edit the numbers belong to the player.
    public void Follow()
    {
        lock (_gate)
        {
            if (_where == Where.Closed || !_ready || game.Draft is not { } look) return;
            _face ??= look.Preset;
            _openedBody ??= look.Body;
            if (look == _shown) return;
            var changed = _body != look.Body;
            var preset = look.Preset != _shown?.Preset;
            _shown = look;
            _body = look.Body;
            if (changed && _pick is { } pick) _values = [.. book.Picks[pick].For(_body)];
            var shape = _figureTouched || (_pick is not null && (changed || _drafted is not null) && !book.Values(look.Shape).AsSpan().SequenceEqual(_values));
            var draftShape = shape && game.KilnKeepsDraft(_where) && (changed || (preset && look.Shape != _drafted));
            var bare = Bare(look) && Dressed(look) != look;
            if (draftShape || bare) PutDraft(draftShape || _figureTouched);
            else if (!_figureTouched && changed && _drafted is not null && look.Shape != _drafted) _drafted = null;
            if (changed || preset) Show();
            else Preview();
        }
    }

    public void Close(bool applied, Guid character)
    {
        lock (_gate)
        {
            var where = _where;
            _visit++;
            _where = Where.Closed;
            if (!applied || where == Where.Closed) return;
            if (!Unsaved) return;
            if (where == Where.Creator)
            {
                if (character != Guid.Empty) game.Remember(character, Chosen);
            }
            else if (_ready)
            {
                // Only a draft Kiln drops needs the numbers. A kept one still needs the choice mark, including Game at an existing zero.
                var send = _figureTouched && (_drafted is null || !game.KilnKeepsDraft(where));
                game.Wear(where, send ? _values : null, send ? _contours : null, Chosen, _ => { });
            }
        }
    }

    public void Turn(int page)
    {
        lock (_gate)
        {
            if (_where == Where.Closed || page < 0 || page > book.Pages.Count + 1) return;
            _page = page;
            Show();
        }
    }

    public void Slide(int part, float value) => Change(() =>
    {
        _pick = null;
        _figureTouched = true;
        _values[part] = FigureBook.Snap(value);
    });

    public void SlideContour(int part, float value) => Change(() =>
    {
        _figureTouched = true;
        _contours[part] = FigureBook.Snap(value);
    });

    public void ResetContours(IReadOnlyList<int> parts) => Change(() =>
    {
        if (parts.All(p => _contours[p] == 0)) return;
        foreach (var part in parts) _contours[part] = 0;
        _figureTouched = true;
    });

    public void Pick(int pick) => Change(() =>
    {
        _pick = _figure = pick;
        _figureTouched = true;
        _body = game.Draft?.Body ?? default;
        _values = [.. book.Picks[pick].For(_body)];
    });

    /// <summary>Puts these sliders back to the figure picked last.</summary>
    public void Back(IReadOnlyList<int> parts) => Change(() =>
    {
        var figure = book.Picks[_figure ?? 0].For(_body);
        if (parts.All(p => _values[p] == figure[p])) return;
        foreach (var part in parts) _values[part] = figure[part];
        if (_values.AsSpan().SequenceEqual(figure)) _pick = _figure;
        _figureTouched = true;
    });

    /// <summary>Puts the detailed body and the detailed face on or off. Null: that one stays as it is.</summary>
    public void Switch(bool? body, bool? face) => Change(() =>
    {
        _switched = true;
        _newBody = body ?? _newBody;
        _newFace = face ?? _newFace;
        _bodyTouched |= body is not null;
        _faceTouched |= face is not null;
    }, shape: false);

    /// <summary>The tab's own button: keeps the figure without the barber's Apply, which the game offers only after a change
    /// of its own fields.</summary>
    public void Keep()
    {
        lock (_gate)
        {
            if (_ready && Unsaved && _where is Where.OwnWorld or Where.Server)
            {
                var visit = _visit;
                _ready = false;
                if (!game.Wear(_where, _figureTouched ? _values : null, _figureTouched ? _contours : null, Chosen, known => Learn(visit, known)))
                {
                    _ready = true;
                    _note = NotKept(Words.Of("note.noServer"));
                }
                else if (!_hasOtherDraft && _drafted is not null && !game.KilnKeepsDraft(_where) &&
                         game.Draft is { } look && look.Shape == _drafted)
                {
                    // Keep writes the shape itself. Leave no duplicate shape for a later Apply.
                    game.SetDraft(look with { Shape = BodyShape.Normal });
                    _drafted = null;
                }
            }
            Show();
        }
    }

    private Choice Chosen => new(_figureTouched, _bodyTouched ? _newBody : null, _faceTouched ? _newFace : null);
    private bool Unsaved => Chosen != Choice.None;
    private CharacterLook Dressed(CharacterLook look) => game.NewFace.Put(game.NewBody.Put(look, _newBody, _light), _newFace, _light);

    // Whether the figure on the screen wears only the parts the draft names. At the barber it wears the character's own beside them, which the
    // draft doesn't tell, until another face is picked: that one takes them all off, on the screen and with Apply.
    private bool Bare(CharacterLook look) => _where == Where.Creator || (game.KilnKeepsDraft(_where) && _face is { } own && look.Preset != own);

    private void Change(Action change, bool shape = true)
    {
        lock (_gate)
        {
            if (_ready && _where != Where.Closed)
            {
                change();
                _note = "";
                if (game.KilnKeepsDraft(_where) && ((shape && _figureTouched) || (game.Draft is { } look && Bare(look)))) PutDraft(_figureTouched);
            }
            Show();
        }
    }

    private void PutDraft(bool shape)
    {
        if (game.Draft is not { } look) return;
        var seen = look == _shown;
        if (shape)
        {
            // Keep changes made by another tab since we last wrote the draft.
            if (look.Shape != _drafted && !look.Shape.IsNormal)
            {
                _hasOtherDraft = true;
                _shape = Merge(_shape, look.Shape);
            }
            _drafted = CurrentShape();
            look = look with { Shape = _drafted };
        }
        // Only a bare draft gets our parts; on the barber's opening face the character's held parts aren't in it, so switches go with Wear.
        if (!game.SetDraft(Bare(look) ? Dressed(look) : look))
        {
            _drafted = null;
            _note = Words.Of("note.noDraft");
        }
        else if (seen) _shown = game.Draft;
    }

    /// <summary>The barber's own Reset: Kiln has put the draft back to the look the screen opened with. What was changed here goes too.</summary>
    public void Reset(CharacterLook look)
    {
        lock (_gate)
        {
            if (_where is Where.Closed or Where.Creator || _saved is null) return;
            // The event may come some pictures after the draft: Follow has then written the picked figure into it once more.
            var ours = _drafted;
            Restore(look);
            if (ours is not null && ours != look.Shape && game.Draft is { } draft && draft.Shape == ours) game.SetDraft(draft with { Shape = look.Shape });
            Show();
        }
    }

    private void Restore(CharacterLook look)
    {
        var saved = _saved!;
        _shown = look;
        _body = look.Body;
        _shape = saved.Shape ?? ContourBook.With(book.With(look.Shape, saved.Values), saved.Contours ?? ContourBook.Values(look.Shape));
        _values = [.. saved.Values];
        _contours = saved.Contours is { Length: > 0 } sc ? [.. sc] : ContourBook.Values(_shape);
        _pick = _savedPick is { } pick && _values.AsSpan().SequenceEqual(book.Picks[pick].For(_body)) ? pick : null;
        _figure = _savedFigure ?? book.Nearest(_body, _values);
        _newBody = saved.NewBody;
        _newFace = saved.NewFace;
        _light = saved.Light ?? SkinLight.On;
        _bodyTouched = _faceTouched = _figureTouched = _switched = false;
        _drafted = null;
        _hasOtherDraft = false;
        _askAgain = false;
        _note = "";
    }

    // A barber draft may only name a height or a single other bone.
    internal static BodyShape Merge(BodyShape saved, BodyShape draft)
    {
        if (draft.IsNormal || draft == saved) return saved;
        var p = draft.Proportions;
        if (saved.Proportions is { } previous && p is not null)
        {
            var bones = new Dictionary<string, BoneSize>(previous.Bones);
            foreach (var (name, size) in p.Bones) bones[BodyJoints.NameIn(bones, name)] = size;
            p = p with
            {
                Head = p.Head ?? previous.Head, Neck = p.Neck ?? previous.Neck, Torso = p.Torso ?? previous.Torso,
                Arms = p.Arms ?? previous.Arms, Hands = p.Hands ?? previous.Hands, Legs = p.Legs ?? previous.Legs,
                Feet = p.Feet ?? previous.Feet, Bones = bones,
            };
        }
        // One that still has the figure was made from the whole shape: a bone it doesn't name was taken off there.
        var whole = saved.Proportions is not null && draft.Proportions == saved.Proportions;
        var ownBones = whole ? draft.OwnBones : saved.OwnBones;
        if (!whole && draft.OwnBones.Count > 0)
        {
            var mergedOwn = new Dictionary<string, BoneAdjustment>(saved.OwnBones, StringComparer.Ordinal);
            foreach (var (k, v) in draft.OwnBones) mergedOwn[k] = v;
            ownBones = mergedOwn;
        }
        return draft with
        {
            Height = draft.Height == 1 ? saved.Height : draft.Height, Width = draft.Width ?? saved.Width,
            Camera = draft.Camera ?? saved.Camera, Colliders = draft.Colliders ?? saved.Colliders, Labels = draft.Labels ?? saved.Labels,
            Step = draft.Step ?? saved.Step, Proportions = p ?? saved.Proportions, OwnBones = ownBones,
        };
    }

    private void Learn(int visit, Known known)
    {
        lock (_gate)
        {
            if (visit != _visit) return;
            _ready = known.Values.Length == book.Parts.Count;
            _askAgain = known.Refused.Length > 0;
            _note = _askAgain ? NotKept(Words.OfServer(known.Refused)) : "";
            if (_ready)
            {
                var lightChanged = known.Light is { } light && light != _light;
                if (lightChanged) _light = known.Light!.Value;
                _saved = known with { Light = _light };
                // A server sends only slider numbers; Kiln puts the real shape into the draft before we write one.
                var draft = game.KilnKeepsDraft(_where) ? game.Draft?.Shape : null;
                var fromDraft = known.Shape is null && _figure is null && _drafted is null && draft is not null;
                var baseShape = known.Shape ?? book.With(fromDraft ? draft! : _shape, known.Values);
                if (known.Shape is null && known.Contours is { Length: > 0 }) baseShape = ContourBook.With(baseShape, known.Contours);
                _shape = baseShape;
                if (!fromDraft && draft is not null && draft != _drafted) _shape = Merge(_shape, draft);
                if (known.Refused.Length == 0 || !Unsaved)
                {
                    var values = book.Values(_shape);
                    var contours = known.Contours is { Length: > 0 } kc ? [.. kc] : ContourBook.Values(_shape);
                    _pick ??= SavedPick(_shape, _openedBody ?? _body);
                    if (_pick is { } pick && !values.AsSpan().SequenceEqual(book.Picks[pick].For(_body)))
                    {
                        var other = _body == BodyType.Male ? BodyType.Female : BodyType.Male;
                        if (values.AsSpan().SequenceEqual(book.Picks[pick].For(other))) values = [.. book.Picks[pick].For(_body)];
                        else _pick = null;
                    }
                    _values = values;
                    _contours = contours;
                    _figure = _pick ?? _figure ?? book.Nearest(_body, _values);
                    _savedPick = _pick;
                    _savedFigure = _figure;
                    _newBody = known.NewBody;
                    _newFace = known.NewFace;
                    _bodyTouched = _faceTouched = _figureTouched = false;
                }
                Follow();       // another face may be picked before the answer is here
                if (lightChanged && game.Draft is { } current && Bare(current) && Dressed(current) != current) PutDraft(false);
            }
            Show();
        }
    }

    private int? SavedPick(BodyShape shape, BodyType body)
    {
        if (shape.Proportions is null) return null;
        for (var i = 1; i < book.Picks.Count; i++)
            if (book.Matches(shape, book.Picks[i].For(body))) return i;
        return null;
    }

    // On the face the barber opened with the draft doesn't carry our parts, they go with Wear. So the large figure is shown a look of its own, made
    // from the draft each time that changes: hair and colours come from it too.
    private void Preview()
    {
        CharacterLook? shown = null;
        if (_switched && _where != Where.Creator && game.Draft is { } look && look.Preset == _face)
        {
            LookItemRef? Own(BodyPartSlot slot) => game.GamePart(look, slot);
            shown = game.NewFace.Show(game.NewBody.Show(look, _newBody, _light, game.Worn, Own), _newFace, _light, game.Worn, Own);
            if (shown == look) shown = null;
        }
        if (shown == _preview) return;
        _preview = shown;
        game.Preview(shown);
    }

    private BodyShape CurrentShape() => ContourBook.With(book.With(_shape, _values), _contours);

    private void Show()
    {
        Preview();
        var draft = game.Draft;
        game.Show(new TabState(_where, draft?.Body ?? default, CurrentShape(), [.. _values], _figure ?? 0, _page, _ready,
            Unsaved, game.NewBody.Exists ? _newBody : null, game.NewFace.Exists ? _newFace : null, draft is not null && game.NewFace.Fits(draft),
            _note.Length > 0 || game.FigureShows ? _note : Words.Of("note.unseen"), [.. _contours]));
    }

    private static string NotKept(string why) => Words.Of("note.notKept", why);
}
