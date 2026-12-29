// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Text.Json;
using RefinedBodies.Figure;

namespace RefinedBodies;

/// <summary>The words of the tab, by their key in locales/. The English ones are in the program too: the chat command uses them, and no
/// text is ever missing.</summary>
internal static class Words
{
    private static readonly Dictionary<string, string> InEnglish = Read(OwnFiles.Text("en.json"));

    /// <summary>What Kiln has for a key in the player's language; null: nothing.</summary>
    public static Func<string, string?>? Player { get; set; }

    public static string Of(string key, params object[] with)
    {
        var text = Player?.Invoke(key) ?? InEnglish[key];
        return with.Length == 0 ? text : string.Format(CultureInfo.InvariantCulture, text, with);
    }

    public static string English(string key) => InEnglish[key];

    /// <summary>A server answers in English: the same in the player's language, if it is one of our texts.</summary>
    public static string OfServer(string text) => InEnglish.FirstOrDefault(w => w.Value == text).Key is { } key ? Of(key) : text;

    /// <summary>A file of locales/ as Kiln reads it: { "part": { "waist": "Waist" } } is "part.waist".</summary>
    internal static Dictionary<string, string> Read(string json)
    {
        using var file = JsonDocument.Parse(json);
        var words = new Dictionary<string, string>(StringComparer.Ordinal);
        Add(file.RootElement, "");
        return words;

        void Add(JsonElement group, string before)
        {
            foreach (var word in group.EnumerateObject())
                if (word.Value.ValueKind == JsonValueKind.Object) Add(word.Value, before + word.Name + ".");
                else words.Add(before + word.Name, word.Value.GetString()!);
        }
    }
}
