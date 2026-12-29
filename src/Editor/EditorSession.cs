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
/// (a server doesn't send the rest).</summary>
internal sealed record Known(int[] Values, bool NewBody, bool NewFace, BodyShape? Shape, string Refused = "");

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

    /// <summary>Has the character shaped now. False: it could not be sent.</summary>
    bool Wear(Where where, int[]? values, Choice choice, Action<Known> answer);

    /// <summary>The player chose a body model for a character that isn't in a world yet.</summary>
    void Remember(Guid character, Choice choice);

    NewBody NewBody { get; }
    NewFace NewFace { get; }

    /// <summary>Shows the tab as it is now.</summary>
    void Show(TabState state);
}

/// <summary>All the tab shows. Immutable. A model switch is null when the package has no such model.</summary>
/// <param name="FaceFits">Whether the face on the screen has a version of ours.</param>
internal sealed record TabState(Where Where, BodyType Body, Color Skin, BodyShape Shape, int[] Values, int Page, bool Ready,
    bool Unsaved, bool? NewBody, bool? NewFace, bool FaceFits, string Note);

/// <summary>The tab's rules: what a click changes, and when a character is touched. Callbacks may come from any thread.</summary>
internal sealed class EditorSession(FigureBook book, IEditorGame game)
{
    private readonly object _gate = new();
    private int _visit;                     // each opening of a screen; an answer to an earlier one is dropped
    private Where _where;
    private BodyShape _shape = BodyShape.Normal;
    private int[] _values = new int[book.Parts.Count];
    private bool _newBody, _newFace, _ready, _bodyTouched, _faceTouched, _figureTouched;
    private int? _pick;
    private BodyType _body;
    private CharacterLook? _shown;
    private CharacterPresetRef? _face;      // the one the screen opened with
    private BodyShape? _drafted;
    private bool _hasOtherDraft;
    private int _page;
    private string _note = "";

    public const string NoMod = "This server doesn't have Refined Bodies, so your figure can't be kept here.";

    public void Open(Where where, ServerSettings defaults)
    {
        lock (_gate)
        {
            _visit++;
            _where = where;
            _page = 0;
            _note = "";
            _pick = null;
            _drafted = null;
            _hasOtherDraft = false;
            _figureTouched = _bodyTouched = _faceTouched = _newBody = _newFace = false;
            _body = game.Draft?.Body ?? default;
            _face = game.Draft?.Preset;
            _shape = game.Draft?.Shape ?? BodyShape.Normal;
            _values = book.Values(_shape);
            _ready = where == Where.Creator;
            if (where == Where.Creator)
            {
                _newBody = defaults.NewBodyForEverybody && game.NewBody.Exists;
                _newFace = defaults.NewFaceForEverybody && game.NewFace.Exists;
                if (_newBody || _newFace) PutDraft();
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
            if (!_ready && (_note == NoMod || _note.StartsWith("Not kept", StringComparison.Ordinal))) Ask();
            Follow();
            Show();
        }
    }

    private void Ask()
    {
        var visit = _visit;
        _note = game.Ask(_where, known => Learn(visit, known)) ? ServerPart.Loading : NoMod;
    }

    // One of the game's or a mod's presets can change the sex and the face, and take the models off, while this tab is hidden. Only a
    // picked figure follows the new sex. After a manual edit the numbers belong to the player.
    public void Follow()
    {
        lock (_gate)
        {
            if (_where == Where.Closed || !_ready || game.Draft is not { } look || look == _shown) return;
            var changed = _body != look.Body;
            var preset = look.Preset != _shown?.Preset;
            var redraw = changed || preset || look.Skin != _shown?.Skin;
            _shown = look;
            _body = look.Body;
            if (changed && _pick is { } pick) _values = [.. book.Picks[pick].For(_body)];
            _face ??= look.Preset;
            var bare = Bare(look) && Dressed(look) != look;
            if ((_figureTouched && game.KilnKeepsDraft(_where) && (changed || (preset && look.Shape != _drafted))) || bare) PutDraft();
            if (redraw) Show();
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
                game.Wear(where, send ? _values : null, Chosen, _ => { });
            }
        }
    }

    public void Turn(int page)
    {
        lock (_gate)
        {
            if (_where == Where.Closed || page < 0 || page > book.Pages.Count) return;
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

    public void Pick(int pick) => Change(() =>
    {
        _pick = pick;
        _figureTouched = true;
        _body = game.Draft?.Body ?? default;
        _values = [.. book.Picks[pick].For(_body)];
    });

    public void Reset() => Pick(0);

    public void SwitchBody(bool on) => Change(() =>
    {
        _newBody = on;
        _bodyTouched = true;
    });

    public void SwitchFace(bool on) => Change(() =>
    {
        _newFace = on;
        _faceTouched = true;
    });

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
                if (!game.Wear(_where, _figureTouched ? _values : null, Chosen, known => Learn(visit, known)))
                {
                    _ready = true;
                    _note = "Not kept: the server can't be reached. Try again.";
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
    private CharacterLook Dressed(CharacterLook look) => game.NewFace.Put(game.NewBody.Put(look, _newBody), _newFace);

    // Whether the figure on the screen wears only the parts the draft names. At the barber it wears the character's own beside them, which the
    // draft doesn't tell, until another face is picked: that one takes them all off, on the screen and with Apply.
    private bool Bare(CharacterLook look) => _where == Where.Creator || (game.KilnKeepsDraft(_where) && _face is { } own && look.Preset != own);

    private void Change(Action change)
    {
        lock (_gate)
        {
            if (_ready && _where != Where.Closed)
            {
                change();
                _note = "";
                if (game.KilnKeepsDraft(_where) && (_figureTouched || (game.Draft is { } look && Bare(look)))) PutDraft();
            }
            Show();
        }
    }

    private void PutDraft()
    {
        if (game.Draft is not { } look) return;
        if (_figureTouched)
        {
            // Keep changes made by another tab since we last wrote the draft.
            if (look.Shape != _drafted && !look.Shape.IsNormal)
            {
                _hasOtherDraft = true;
                _shape = Merge(_shape, look.Shape);
            }
            _drafted = book.With(_shape, _values);
            look = look with { Shape = _drafted };
        }
        // The figure on the screen wears the draft's parts over the character's own. A draft can't take a part off: that goes with Wear.
        if (!game.SetDraft(Dressed(look)))
        {
            _drafted = null;
            _note = "The draft could not be updated. Try again.";
        }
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
        return draft with
        {
            Height = draft.Height == 1 ? saved.Height : draft.Height, Width = draft.Width ?? saved.Width,
            Camera = draft.Camera ?? saved.Camera, Colliders = draft.Colliders ?? saved.Colliders, Labels = draft.Labels ?? saved.Labels,
            Step = draft.Step ?? saved.Step, Proportions = p ?? saved.Proportions,
        };
    }

    private void Learn(int visit, Known known)
    {
        lock (_gate)
        {
            if (visit != _visit) return;
            _ready = known.Values.Length == book.Parts.Count;
            _note = known.Refused.Length > 0 ? "Not kept: " + known.Refused : "";
            if (_ready)
            {
                _shape = known.Shape ?? book.With(BodyShape.Normal, known.Values);
                if (game.KilnKeepsDraft(_where) && game.Draft is { } draft && draft.Shape != _drafted)
                    _shape = Merge(_shape, draft.Shape);
                if (known.Refused.Length == 0)
                {
                    _values = book.Values(_shape);
                    _newBody = known.NewBody;
                    _newFace = known.NewFace;
                    _bodyTouched = _faceTouched = _figureTouched = false;
                }
                Follow();       // another face may be picked before the answer is here
            }
            Show();
        }
    }

    private void Show()
    {
        var draft = _shown = game.Draft;
        game.Show(new TabState(_where, draft?.Body ?? default, draft is null ? Skins.Usual : Skins.Of(draft), book.With(_shape, _values),
            [.. _values], _page, _ready, Unsaved, game.NewBody.Exists ? _newBody : null,
            game.NewFace.Exists ? _newFace : null, draft is not null && game.NewFace.Fits(draft), _note));
    }
}

internal static class Skins
{
    public static Color Usual { get; } = Color.FromRgba(0xcf9b7eff);

    /// <summary>The skin tone of a look as the game's own tiles show it.</summary>
    public static Color Of(CharacterLook look) => CharacterCatalog.Color(look.Skin)?.Swatch ?? Usual;
}
