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
/// (a server doesn't send the rest). <paramref name="Light"/> null: not known from the answer. <paramref name="Bandages"/> null: a server that
/// doesn't know them, they stay on. <paramref name="LowerKept"/> false: a server from before those contours (<see cref="ContourPart.Since111"/>), which are 0 in
/// <paramref name="Contours"/> whatever the character has. <paramref name="Face"/> null: a server that doesn't know the sliders of the face.</summary>
internal sealed record Known(int[] Values, bool NewBody, bool NewFace, BodyShape? Shape, string Refused = "", SkinLight? Light = null, int[]? Contours = null,
    bool? Bandages = null, bool LowerKept = true, int[]? Face = null);

/// <summary>What the tabs ask of the game and of the network. Any thread; no answer comes back inside the call.</summary>
internal interface IEditorGame
{
    /// <summary>The look on the screen, with what the player changed there; null when no screen is open.</summary>
    CharacterLook? Draft { get; }

    bool SetDraft(CharacterLook look);

    /// <summary>Whether Kiln itself keeps the draft's shape when the barber is applied there.</summary>
    bool KilnKeepsDraft(Where where);

    /// <summary>Asks the one who keeps the character how it is. False: nobody there can answer.</summary>
    bool Ask(Where where, Action<Known> answer);

    /// <summary>Has the character shaped now, own-bone contours and the face included. False: it could not be sent.</summary>
    bool Wear(Where where, int[]? values, int[]? contours, int[]? face, Choice choice, Action<Known> answer);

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

    /// <summary>How strongly the body springs on this PC, in percent.</summary>
    int Bounce => BounceSetting.Usual;

    /// <summary>Changes that at once. It is this PC's own setting: no server is asked, and the character stays as it is.</summary>
    void SetBounce(int percent) { }

    /// <summary>Shows the tabs as they are now.</summary>
    void Show(TabState state);
}

/// <summary>All the four tabs show. Immutable. A model switch is null when the package has no such model.</summary>
/// <param name="Figure">Which of the book's figures a slider goes back to: the last one picked, or the nearest.</param>
/// <param name="Build">The open page of the Build tab.</param>
/// <param name="Sculpt">The open page of the Sculpt tab.</param>
/// <param name="FaceFits">Whether the face on the screen has a version of ours.</param>
/// <param name="BandagesKept">Whether the one who keeps the character knows the bandages.</param>
/// <param name="LowerKept">Whether the one who keeps the character knows all sliders of the glutes and hips, or just the first.</param>
/// <param name="Bounce">This PC's own setting, in percent. It is there without <paramref name="Ready"/> and is never <paramref name="Unsaved"/>.</param>
internal sealed record TabState(Where Where, BodyType Body, BodyShape Shape, int[] Values, int[] Contours, int Figure, int Build, int Sculpt, bool Ready,
    bool Unsaved, bool? NewBody, bool? NewFace, bool FaceFits, string Note,
    bool? Bandages = null, bool BandagesKept = true, bool LowerKept = true, int Bounce = BounceSetting.Usual)
{
    /// <summary>The sliders of the face, in the order of <see cref="FaceBook.Parts"/>.</summary>
    public int[] Face { get; init; } = FaceBook.Zero();

    /// <summary>The open page of the Face tab.</summary>
    public int FacePage { get; init; }

    /// <summary>Whether the one who keeps the character knows the sliders of the face.</summary>
    public bool FaceKept { get; init; } = true;

    /// <summary>Whether the face on the screen is one of ours: only those have the bones.</summary>
    public bool FaceMoves => NewFace == true && FaceFits;
}

/// <summary>The tabs' rules, the same for all four: what a click changes, and when a character is touched. Callbacks may come from any thread.</summary>
internal sealed class EditorSession(FigureBook book, IEditorGame game)
{
    private readonly object _gate = new();
    private int _visit;                     // each opening of a screen; an answer to an earlier one is dropped
    private Where _where;
    private BodyShape _shape = BodyShape.Normal;
    private int[] _values = new int[book.Parts.Count];
    private int[] _contours = ContourBook.Zero();
    private int[] _sliders = FaceBook.Zero();       // the face's
    private bool _newBody, _newFace, _ready, _bodyTouched, _faceTouched, _figureTouched, _askAgain;
    private bool _bandages = true, _bandagesKept = true, _bandagesTouched, _lowerKept = true, _faceKept = true;
    private bool _switched;                 // "Detail" or "Bandages" was clicked on this visit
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
    private BodyShape _opened = BodyShape.Normal;   // as Kiln knows it, before anything was changed
    private bool _hasOtherDraft;
    private int _build, _sculpt, _facePage; // the open pages
    private string _note = "";

    public void Open(Where where, ServerSettings defaults)
    {
        lock (_gate)
        {
            _visit++;
            _where = where;
            _build = _sculpt = _facePage = 0;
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
            _bandages = where != Where.Creator || defaults.BandagesForEverybody;
            _bandagesKept = _lowerKept = _faceKept = true;
            _bandagesTouched = false;
            var draft = _shown = game.Draft;
            _body = draft?.Body ?? default;
            _openedBody = draft?.Body;
            _face = draft?.Preset;
            _shape = _opened = draft?.Shape ?? BodyShape.Normal;
            _values = book.Values(_shape);
            _contours = ContourBook.Values(_shape);
            _sliders = FaceBook.Values(_shape);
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
                game.Wear(where, send ? _values : null, send ? _contours : null, send ? _sliders : null, Chosen, _ => { });
            }
        }
    }

    public void TurnBuild(int page) => Turn(ref _build, page, book.Pages.Count);
    public void TurnSculpt(int page) => Turn(ref _sculpt, page, SculptTab.PageCount);
    public void TurnFace(int page) => Turn(ref _facePage, page, FaceBook.Pages.Count);

    private void Turn(ref int open, int page, int count)
    {
        lock (_gate)
        {
            if (_where == Where.Closed || page < 0 || page >= count) return;
            open = page;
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
        if (!Kept(part)) return;
        _figureTouched = true;
        _contours[part] = FigureBook.Snap(value);
    });

    public void ResetContours(IReadOnlyList<int> parts) => Change(() =>
    {
        if (parts.All(p => _contours[p] == 0 || !Kept(p))) return;
        foreach (var part in parts.Where(Kept)) _contours[part] = 0;
        _figureTouched = true;
    });

    /// <summary>All the contours of this body at once: one of the shapes of data/sculpt.json.</summary>
    public void PickSculpt(int pick) => Change(() =>
    {
        _body = game.Draft?.Body ?? default;
        var shape = SculptBook.Embedded.For(_body)[pick].Values;
        int[] parts = [.. ContourBook.ForBody(_body).Where(Kept)];
        if (parts.All(p => _contours[p] == shape[p])) return;
        foreach (var part in parts) _contours[part] = shape[part];
        _figureTouched = true;
    });

    public void SlideFace(int part, float value) => Change(() =>
    {
        if (!_faceKept) return;
        _figureTouched = true;
        _sliders[part] = FigureBook.Snap(value);
    });

    public void ResetFace(IReadOnlyList<int> parts) => Change(() =>
    {
        if (!_faceKept || parts.All(p => _sliders[p] == 0)) return;
        foreach (var part in parts) _sliders[part] = 0;
        _figureTouched = true;
    });

    /// <summary>The whole face at once: one of the ready faces of data/face.json. The first has all sliders at 0.</summary>
    public void PickFace(int pick) => Change(() =>
    {
        _body = game.Draft?.Body ?? default;
        var face = FacePicks.Embedded.For(_body)[pick].Values;
        if (!_faceKept || _sliders.AsSpan().SequenceEqual(face)) return;
        _sliders = [.. face];
        _figureTouched = true;
    });

    /// <summary>Every slider of all tabs back: the proportions to the figure picked last, the contours and the face to none.</summary>
    public void ResetAll() => Change(() =>
    {
        _body = game.Draft?.Body ?? default;
        var figure = book.Picks[_figure ?? 0].For(_body);
        int[] parts = [.. ContourBook.ForBody(_body).Where(Kept)];
        if (_values.AsSpan().SequenceEqual(figure) && parts.All(p => _contours[p] == 0) && (!_faceKept || _sliders.All(v => v == 0))) return;
        _values = [.. figure];
        if (_faceKept) _sliders = FaceBook.Zero();
        foreach (var part in parts) _contours[part] = 0;
        _pick = _figure;
        _figureTouched = true;
    });

    // what the one who keeps the character can't keep stays as it is
    private bool Kept(int contour) => _lowerKept || !ContourBook.Parts[contour].Since111;

    /// <summary>How strongly the body springs on this PC. Not a change of the character: it works while that one loads and on a server without the mod.</summary>
    public void SlideBounce(float percent)
    {
        game.SetBounce((int)MathF.Round(percent / BounceSetting.Step) * BounceSetting.Step);
        Redraw();
    }

    /// <summary>Something the tab shows was changed elsewhere.</summary>
    public void Redraw()
    {
        lock (_gate)
            if (_where != Where.Closed) Show();
    }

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

    /// <summary>Puts the detailed body's bandages on or takes them off.</summary>
    public void Bandage(bool on) => Change(() =>
    {
        if (!_bandagesKept) return;
        _switched = true;
        _bandages = on;
        _bandagesTouched = true;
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
                if (!game.Wear(_where, _figureTouched ? _values : null, _figureTouched ? _contours : null, _figureTouched ? _sliders : null, Chosen, known => Learn(visit, known)))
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

    private Choice Chosen => new(_figureTouched, _bodyTouched ? _newBody : null, _faceTouched ? _newFace : null, Bandages: _bandagesTouched ? _bandages : null);
    private bool Unsaved => Chosen != Choice.None;
    private CharacterLook Dressed(CharacterLook look) => game.NewFace.Put(game.NewBody.Put(look, _newBody, _light, _bandages), _newFace, _light);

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
        _shape = saved.Shape ?? FaceBook.With(ContourBook.With(book.With(look.Shape, saved.Values), saved.Contours ?? ContourBook.Values(look.Shape)), saved.Face ?? FaceBook.Values(look.Shape));
        _values = [.. saved.Values];
        _contours = saved.Contours is { Length: > 0 } sc ? [.. sc] : ContourBook.Values(_shape);
        _sliders = FaceBook.Values(_shape);
        _pick = _savedPick is { } pick && _values.AsSpan().SequenceEqual(book.Picks[pick].For(_body)) ? pick : null;
        _figure = _savedFigure ?? book.Nearest(_body, _values);
        _newBody = saved.NewBody;
        _newFace = saved.NewFace;
        _light = saved.Light ?? SkinLight.On;
        _bandages = saved.Bandages ?? true;
        _bodyTouched = _faceTouched = _bandagesTouched = _figureTouched = _switched = false;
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
                var bandagesBefore = _bandages;
                _bandagesKept = known.Bandages is not null;
                _lowerKept = known.LowerKept;
                _faceKept = known.Shape is not null || known.Face is not null;
                // A server sends only slider numbers; Kiln puts the real shape into the draft before we write one.
                var draft = game.KilnKeepsDraft(_where) ? game.Draft?.Shape : null;
                if (_drafted is null && draft is not null) _opened = draft;
                if (!_lowerKept && known.Contours is { Length: > 0 } some) known = known with { Contours = ContourBook.Filled(some, ContourBook.Values(draft ?? _shape)) };
                _saved = known with { Light = _light };
                var fromDraft = known.Shape is null && _figure is null && _drafted is null && draft is not null;
                var baseShape = known.Shape ?? book.With(fromDraft ? draft! : _shape, known.Values);
                if (known.Shape is null && known.Contours is { Length: > 0 }) baseShape = ContourBook.With(baseShape, known.Contours);
                if (known.Shape is null && known.Face is { } hers) baseShape = FaceBook.With(baseShape, hers);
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
                    _sliders = FaceBook.Values(_shape);
                    _figure = _pick ?? _figure ?? book.Nearest(_body, _values);
                    _savedPick = _pick;
                    _savedFigure = _figure;
                    _newBody = known.NewBody;
                    _newFace = known.NewFace;
                    _bandages = known.Bandages ?? true;
                    _bodyTouched = _faceTouched = _bandagesTouched = _figureTouched = false;
                }
                Follow();       // another face may be picked before the answer is here
                if ((lightChanged || _bandages != bandagesBefore) && game.Draft is { } current && Bare(current) && Dressed(current) != current) PutDraft(false);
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
            shown = game.NewFace.Show(game.NewBody.Show(look, _newBody, _light, _bandages, game.Worn, Own), _newFace, _light, game.Worn, Own);
            if (shown == look) shown = null;
        }
        if (shown == _preview) return;
        _preview = shown;
        game.Preview(shown);
    }

    private BodyShape CurrentShape()
    {
        var shape = FaceBook.With(ContourBook.With(book.With(_shape, _values), _contours), _sliders);
        return _where == Where.Server ? DraftRoom.Fit(shape, _opened) : shape;
    }

    private void Show()
    {
        Preview();
        var draft = game.Draft;
        game.Show(new TabState(_where, draft?.Body ?? default, CurrentShape(), [.. _values], [.. _contours], _figure ?? 0, _build, _sculpt, _ready,
            Unsaved, game.NewBody.Exists ? _newBody : null, game.NewFace.Exists ? _newFace : null, draft is not null && game.NewFace.Fits(draft),
            _note.Length > 0 || game.FigureShows ? _note : Words.Of("note.unseen"),
            game.NewBody.HasBare ? _bandages : null, _bandagesKept, _lowerKept, game.Bounce)
            { Face = [.. _sliders], FacePage = _facePage, FaceKept = _faceKept });
    }

    private static string NotKept(string why) => Words.Of("note.notKept", why);
}
