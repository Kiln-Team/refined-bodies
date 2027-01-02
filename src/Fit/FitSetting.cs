// SPDX-License-Identifier: MIT
using Kiln;

namespace RefinedBodies.Fit;

/// <summary>Whether bodies are tucked in under armor on this PC.</summary>
public enum ArmorFitMode
{
    /// <summary>Under armor that neither hides the body nor moves with it.</summary>
    Auto,
    /// <summary>Never: full contours under everything.</summary>
    Off,
}

/// <summary>"Armor fit" of this PC: in the settings file and the Kiln menu, and /figure armorfit.</summary>
internal sealed class FitSetting
{
    private readonly ModConfig<ClientSettings> _settings;
    private volatile bool _on;

    public FitSetting(ModConfig<ClientSettings> settings)
    {
        _settings = settings;
        _on = Read();
        settings.Changed += _ =>
        {
            if (_on == Read()) return;
            _on = !_on;
            Changed?.Invoke();
        };
    }

    public event Action? Changed;

    public bool On => _on;
    public string? NotSaved => _settings.LastWriteError;

    /// <summary>Counts at once and is saved. Tick thread.</summary>
    public void Choose(bool on)
    {
        if (on == _on) return;
        _on = on;
        _settings.Set(nameof(ClientSettings.ArmorFit), on ? ArmorFitMode.Auto : ArmorFitMode.Off);
        Changed?.Invoke();
    }

    private bool Read() => _settings.Value.ArmorFit != ArmorFitMode.Off;
}
