// SPDX-License-Identifier: MIT
using Kiln;

namespace RefinedBodies;

/// <summary>This PC's settings (kiln/config/refined-bodies-client.json, and the mod's page in the Kiln menu). A server neither has nor sends them. Refined Bodies
/// Nude reads the file too, so that its bones spring alike: keep its name and the setting's (IDS.md).</summary>
public sealed class ClientSettings
{
    [Comment("How strongly the soft parts of every detailed body spring on this PC: 0 not at all, 1 as made, 4 the most. \"Bounce\" in the Sculpt tab and " +
        "/figure bounce set the same in percent: 100 there is 1 here.")]
    [Range(0, 4, 0.1)]
    public float SpringStrength { get; set; } = 1;

    [Comment("Auto: under armor that neither hides the body nor moves with it, the chest and hips are tucked in on this PC, so that they don't poke through. " +
        "Off: full contours under everything. It changes only what you see, no character. /figure armorfit sets the same.")]
    public Fit.ArmorFitMode ArmorFit { get; set; } = Fit.ArmorFitMode.Auto;
}

/// <summary>Brings <see cref="BounceSetting.Save"/> to the tick thread. Kiln delivers it in the main menu too, where the mod's own tick doesn't run.</summary>
internal sealed class BounceSaveEvent : KilnEvent;

/// <summary>How strongly the body's own bones spring on this PC. Never the character's: no server is asked, and nothing of a look changes.</summary>
internal sealed class BounceSetting
{
    public const string Bones = "body-bones";
    public const int Usual = 100, Most = 400, Step = 10;       // percent
    private const long TellAgainMs = 1000, SaveAgainMs = 100;

    private readonly object _gate = new();
    private readonly ModConfig<ClientSettings> _settings;
    private readonly Func<string, float, bool> _tell;
    private readonly Action _saveSoon;
    private float _strength;
    private bool _unsaved;
    private volatile bool _there;
    private long _tellNext, _saveNext;

    /// <param name="tell">Kiln's CharacterBones.SetSpringStrength: false while the bones aren't there yet.</param>
    /// <param name="saveSoon">Has <see cref="Save"/> called on the tick thread. Any thread.</param>
    public BounceSetting(ModConfig<ClientSettings> settings, Func<string, float, bool> tell, Action saveSoon)
    {
        _settings = settings;
        _tell = tell;
        _saveSoon = saveSoon;
        _strength = settings.Value.SpringStrength;
        Tell();
        settings.Changed += _ => Read();
    }

    /// <summary>The file was changed by hand or in the Kiln menu. Tick thread.</summary>
    public event Action? Edited;

    public int Percent
    {
        get { lock (_gate) return (int)MathF.Round(_strength * 100); }
    }

    /// <summary>Why the last change is not in the file; null: it is.</summary>
    public string? NotSaved => _settings.LastWriteError;

    /// <summary>Counts at once; the file follows. Any thread: a slider is moved on the game's UI thread.</summary>
    public void Choose(int percent)
    {
        lock (_gate)
        {
            var strength = Math.Clamp(percent, 0, Most) / 100f;
            if (strength == _strength) return;
            _strength = strength;
            Tell();
            if (_unsaved) return;
            _unsaved = true;
        }
        _saveSoon();
    }

    /// <summary>Writes what was chosen, at most ten times a second while a slider moves. Tick thread.</summary>
    public void Save(long now, bool atOnce = false)
    {
        float strength;
        lock (_gate)
        {
            if (!_unsaved) return;
            strength = _strength;
            if (atOnce || now >= _saveNext) _unsaved = false;
        }
        if (!atOnce && now < _saveNext)
        {
            _saveSoon();
            return;
        }
        _saveNext = now + SaveAgainMs;
        _settings.Set(nameof(ClientSettings.SpringStrength), strength);
    }

    /// <summary>Until the bones are there: once a second. Any thread.</summary>
    public void TellAgain(long now)
    {
        if (_there || now < Volatile.Read(ref _tellNext)) return;
        Volatile.Write(ref _tellNext, now + TellAgainMs);
        lock (_gate) Tell();
    }

    // Under _gate, so that the last one said is the last one chosen.
    private void Tell() => _there = _tell(Bones, _strength);

    private void Read()
    {
        lock (_gate)
        {
            var strength = _settings.Value.SpringStrength;
            if (_unsaved || strength == _strength) return;      // our own save, or the slider has moved on since
            _strength = strength;
            Tell();
        }
        Edited?.Invoke();
    }
}
