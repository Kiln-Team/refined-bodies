// SPDX-License-Identifier: MIT
// The hair that moves on Kiln's own strand solver. The cook makes a set of bones out of each "boneSet" step of assets/cook.json, but in the running
// game Kiln knows only the sets a mod defines: without this the models at rest show and nothing says so. The steps are read here instead of written
// a second time, so a set and what was cooked of it cannot differ.
// The other "boneSet" steps ("swing": buns, short hair, beards) need nothing: the game itself swings those, by what the cook wrote into the models.
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Kiln;

namespace RefinedBodies;

internal static class MovingHair
{
    public const string Recipe = "assets/cook.json", Capability = "visuals.strands";
    private const string Cooker = "modelcook";

    private static readonly JsonSerializerOptions AsWritten = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,       // a word this Kiln doesn't know would be lost without a trace
    };

    /// <summary>The sets with strands in the recipe, by name.</summary>
    public static IReadOnlyDictionary<string, BoneSetBlock> Read(string recipe)
    {
        var sets = new Dictionary<string, BoneSetBlock>(StringComparer.Ordinal);
        var (defaultTool, steps) = Parse(recipe);
        foreach (var step in steps)
        {
            var (name, set) = ReadStep(step, defaultTool);
            sets.Add(name, set);
        }
        return sets;
    }

    private static (JsonNode? DefaultTool, JsonObject[] Steps) Parse(string recipe)
    {
        var doc = JsonNode.Parse(recipe)!.AsObject();
        var defaultTool = doc.TryGetPropertyValue("tool", out var tool) ? tool : JsonValue.Create(Cooker);
        return (defaultTool, doc["steps"]!.AsArray().OfType<JsonObject>().Where(IsStrandStep).ToArray());
    }

    private static bool IsStrandStep(JsonObject step) =>
        step["op"] is JsonValue op && op.TryGetValue<string>(out var s) && s == "boneSet" && step["strands"] is not null;

    private static (string Name, BoneSetBlock Set) ReadStep(JsonObject step, JsonNode? defaultTool)
    {
        var block = (JsonObject)step.DeepClone();
        if (block["name"] is not JsonValue n || !n.TryGetValue<string>(out var name) || string.IsNullOrWhiteSpace(name))
            throw new JsonException("name is missing");
        var tool = block.TryGetPropertyValue("tool", out var own) ? own : defaultTool;
        if (tool is not JsonValue t || !t.TryGetValue<string>(out var cooker) || cooker != Cooker)
            throw new JsonException($"tool {tool?.ToJsonString() ?? "null"} is not {Cooker}");
        block.Remove("op");
        block.Remove("name");           // of the step: the block's own name
        block.Remove("tool");
        block.Remove("comment");
        return (name, block.Deserialize<BoneSetBlock>(AsWritten)!);
    }

    /// <summary>Defines them all, on a server too. What is wrong with one costs that hair its movement, never the mod.</summary>
    /// <param name="files">The mod's own files. An installed mod is one packed file: there is no folder to look in.</param>
    /// <param name="drawn">Whether this game draws: then each set needs what was cooked of it.</param>
    /// <returns>How many are there, of how many.</returns>
    public static (int There, int Of) Define(ModFiles files, bool drawn, Logger log)
    {
        JsonNode? defaultTool;
        JsonObject[] steps;
        try
        {
            using var recipe = new StreamReader(files.Open(Recipe));
            (defaultTool, steps) = Parse(recipe.ReadToEnd());
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log.Warn($"Long hair doesn't move: {Recipe} can't be read ({e.Message})");
            return (0, 0);
        }
        var there = 0;
        for (var i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            var label = step["name"] is JsonValue n && n.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s : $"#{i + 1}";
            try
            {
                var (name, set) = ReadStep(step, defaultTool);
                var why = Blocks.Define(name, set).LeftOut ?? (drawn && !Cooked(name) ? "what was cooked of it is missing or of another version" : null);
                if (why is null) there++;
                else log.Warn($"The hair {name} doesn't move: {why}");
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                log.Warn($"The hair {label} doesn't move: {e.Message}");
            }
        }
        log.Info($"Hair that moves: {there} of {steps.Length} sets of bones" +
                 (!drawn ? "" : Capabilities.Is(Capability) ? ", and this game can move them" : $", but this game can't move them ({Capabilities.Why(Capability)})"));
        return (there, steps.Length);
    }

    // Kiln takes a cooked file only when its name and its strands are the block's, and says so here.
    private static bool Cooked(string name) => Blocks.Lowered(name) is { } made && (bool?)JsonNode.Parse(made)!["boneSet"]?["cooked"] == true;
}
