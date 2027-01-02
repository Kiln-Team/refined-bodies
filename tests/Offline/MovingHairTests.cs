// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Kiln;
using Kiln.TestKit;

namespace RefinedBodies.Offline;

/// <summary>
/// Hair that moves, after the mod has really loaded. Up to 0.3.6 the 19 sets of bones stood only in assets/cook.json: everything was cooked and packed, and in the
/// game no hair moved, without a word. RB_HAIR names the folder tools/hair_folder.py makes of a finished package, its own program in it, with what was cooked:
/// tools/release-build.sh runs these tests with it. Without it only the recipe is held against the mod, when it is there (tools/from_package.py, or RB_STAGE).
/// </summary>
[Collection("words")]
public sealed class MovingHairTests
{
    private const string NotCooked = "nothing cooked here: RB_HAIR";
    private static readonly bool Finished = Environment.GetEnvironmentVariable("RB_HAIR") is { Length: > 0 };

    private static string Repo => Path.GetDirectoryName(Look.Folder)!;

    private static string Folder()
    {
        if (Environment.GetEnvironmentVariable("RB_HAIR") is { Length: > 0 } hair) return Path.Combine(Repo, hair);
        var asked = Environment.GetEnvironmentVariable("RB_STAGE");
        var stage = Path.Combine(Repo, asked ?? (File.Exists(Path.Combine(Repo, MovingHair.Recipe)) ? "." : "stage-next"));
        if (asked is null) Assert.SkipUnless(File.Exists(Path.Combine(stage, MovingHair.Recipe)), "no models here: python3 tools/from_package.py PACKAGE.kiln");
        return stage;
    }

    private static Dictionary<string, JsonObject> Steps(string folder) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(folder, MovingHair.Recipe)))!["steps"]!.AsArray().OfType<JsonObject>()
            .Where(s => (string?)s["op"] == "boneSet" && s.ContainsKey("strands")).ToDictionary(s => (string)s["name"]!);

    /// <summary>All that is written is there, and the same. A number for a strand's whole length stands for three.</summary>
    private static void Same(JsonNode? want, JsonNode? got, string at)
    {
        switch (want)
        {
            case JsonObject o:
                foreach (var (k, v) in o) Same(v, (got as JsonObject)?[k], $"{at}.{k}");
                break;
            case JsonArray { Count: 3 } a when a.All(x => x is JsonValue v && v.TryGetValue<double>(out _)):
                Assert.Equal(a.Select(x => (double)x!), got is JsonArray b ? b.Select(x => (double)x!) : Enumerable.Repeat((double)got!, 3));
                break;
            case JsonArray a:
                Assert.True(got is JsonArray c && c.Count == a.Count, at);
                for (var i = 0; i < a.Count; i++) Same(a[i], got![i], $"{at}[{i}]");
                break;
            default:
                Assert.True(JsonNode.DeepEquals(want, got) || want is JsonValue x && x.TryGetValue<double>(out var p) && got is JsonValue y && y.TryGetValue<double>(out var q) && p == q, $"{at}: {want} became {got}");
                break;
        }
    }

    [Fact]
    public void The_steps_are_read_with_every_word_in_them()
    {
        var steps = Steps(Folder());
        var sets = MovingHair.Read(File.ReadAllText(Path.Combine(Folder(), MovingHair.Recipe)));
        Assert.Equal(17, steps.Count);
        Assert.Equal(steps.Keys.Order(), sets.Keys.Order());
        foreach (var (name, step) in steps)
        {
            step.Remove("op");
            step.Remove("name");
            Same(step, JsonSerializer.SerializeToNode(sets[name], new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }), name);
        }
    }

    [Fact]
    public void A_word_this_Kiln_does_not_know_is_not_lost_without_a_trace() => Assert.Throws<JsonException>(() =>
        MovingHair.Read("""{"steps":[{"op":"boneSet","name":"a","model":"a.glb","strands":[{"rootJoint":"a","tipJoint":"b","twist":1}]}]}"""));

    [Fact]
    public void A_step_with_an_explicit_modelcook_tool_is_read()
    {
        var sets = MovingHair.Read("""{"tool":"soundcook","steps":[{"op":"boneSet","tool":"modelcook","comment":"braid","name":"a","model":"a.glb","strands":[{"rootJoint":"a","tipJoint":"b"}]}]}""");
        Assert.Equal("a.glb", Assert.Single(sets).Value.Model);
        Assert.Throws<JsonException>(() =>
            MovingHair.Read("""{"steps":[{"op":"boneSet","tool":"soundcook","name":"a","model":"a.glb","strands":[{"rootJoint":"a","tipJoint":"b"}]}]}"""));
    }

    /// <summary>Kiln's own list of what it hands to the part that draws: name, number, bones, strands, and the cooked file, "" where it took none.</summary>
    private static Dictionary<string, (uint Number, int Strands, string Cooked)> Catalogue()
    {
        var list = (System.Collections.IEnumerable)typeof(CharacterBones).Assembly.GetType("Kiln.BoneCatalog", true)!.GetProperty("Sets", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        object? Of(object e, string p) => e.GetType().GetProperty(p)!.GetValue(e);
        return list.Cast<object>().ToDictionary(e => (string)Of(e, "Full")!, e => ((uint)Of(e, "Number")!, ((System.Collections.ICollection)Of(e, "Strands")!).Count, (string)Of(e, "Cooked")!));
    }

    private static void WithLoaded(bool drawn, Action<JsonObject>? editRecipe, Action<KilnHarness, ModHandle, Dictionary<string, JsonObject>> check)
    {
        var from = Folder();
        var steps = Steps(from);
        var dir = Directory.CreateTempSubdirectory("moving-hair-").FullName;
        var draws = typeof(Blocks).Assembly.GetType("Kiln.Compiler", true)!.GetField("BonesDrawnHere", BindingFlags.Static | BindingFlags.NonPublic)!;
        var before = draws.GetValue(null);
        try
        {
            Put(from, dir, steps.Values);
            if (editRecipe is not null)
            {
                var path = Path.Combine(dir, MovingHair.Recipe);
                var doc = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                editRecipe(doc);
                File.WriteAllText(path, doc.ToJsonString());
            }
            draws.SetValue(null, () => drawn);
            using var kiln = new KilnHarness();
            var mod = LoadPacked(kiln, dir);
            kiln.Step(3);
            check(kiln, mod, steps);
            kiln.Unload(mod);
            Assert.Empty(Catalogue());
        }
        finally
        {
            draws.SetValue(null, before);
            Directory.Delete(dir, true);
        }
    }

    /// <summary>As a player has it: one packed file. Up to the first 0.3.9 the tests loaded a folder, and the recipe was looked for beside the packed file, where nothing is:
    /// no hair moved. The test kit takes only libraries as packages, so this is its own way in for them.</summary>
    private static ModHandle LoadPacked(KilnHarness kiln, string dir)
    {
        var file = Path.Combine(kiln.ModsDirectory, "refined-bodies.kiln");
        ZipFile.CreateFromDirectory(dir, file);
        return (ModHandle)typeof(KilnHarness).GetMethod("Admit", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(string), typeof(string)])!.Invoke(kiln, ["refined-bodies", file])!;
    }

    [Fact]
    public void Nothing_looks_for_the_mods_files_in_a_folder()
    {
        var folder = new Regex(@"Info\.Directory|\.Location\b|BaseDirectory|CurrentDirectory|CodeBase");
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(Repo, "src"), "*.cs", SearchOption.AllDirectories).SelectMany(File.ReadLines).Where(l => folder.IsMatch(l)));
    }

    private static JsonObject FindStep(JsonObject doc, string name) =>
        doc["steps"]!.AsArray().OfType<JsonObject>().Single(s => (string?)s["op"] == "boneSet" && (string?)s["name"] == name);

    [Theory, InlineData(true), InlineData(false)]
    public void Every_hair_with_strands_is_in_Kilns_list_once_the_mod_is_loaded(bool drawn)
    {
        Assert.SkipWhen(drawn && !Finished, NotCooked);
        WithLoaded(drawn, null, (kiln, mod, steps) =>
        {
            Assert.True(mod.IsLoaded, mod.Error ?? kiln.DumpLogs());
            Assert.True(kiln.HasLog("Hair that moves: 17 of 17", mod.Id), kiln.DumpLogs());
            var list = Catalogue();
            Assert.Equal(steps.Keys.Select(n => "refined-bodies:" + n).Order(), list.Keys.Order());
            foreach (var (name, step) in steps)
            {
                var (number, strands, file) = list["refined-bodies:" + name];
                Assert.Equal(step["strands"]!.AsArray().Count, strands);
                if (!drawn) { Assert.Equal("", file); continue; }
                Assert.EndsWith($"{name}.kbones", file);
                Assert.Equal(BinaryPrimitives.ReadUInt32LittleEndian(File.ReadAllBytes(file).AsSpan(44)), number);
            }
        });
    }

    [Fact]
    public void An_explicit_modelcook_tool_on_one_step_still_registers_every_hair() =>
        WithLoaded(Finished, doc => FindStep(doc, "hair_braid_01")["tool"] = "modelcook", (kiln, mod, steps) =>
        {
            Assert.True(mod.IsLoaded, mod.Error ?? kiln.DumpLogs());
            Assert.True(kiln.HasLog("Hair that moves: 17 of 17", mod.Id), kiln.DumpLogs());
            foreach (var name in steps.Keys) Assert.NotNull(Blocks.Find(name, mod.Id));
            Assert.Equal(steps.Keys.Select(n => "refined-bodies:" + n).Order(), Catalogue().Keys.Order());
        });

    [Fact]
    public void One_unreadable_step_does_not_disable_the_other_sets() =>
        WithLoaded(Finished, doc => FindStep(doc, "hair_braid_01")["strands"]!.AsArray()[0]!.AsObject()["twist"] = 1, (kiln, mod, steps) =>
        {
            Assert.True(mod.IsLoaded, mod.Error ?? kiln.DumpLogs());
            Assert.True(kiln.HasLog("The hair hair_braid_01 doesn't move:", mod.Id), kiln.DumpLogs());
            Assert.False(kiln.HasLog("can't be read", mod.Id), kiln.DumpLogs());
            Assert.True(kiln.HasLog("Hair that moves: 16 of 17", mod.Id), kiln.DumpLogs());
            Assert.Null(Blocks.Find("hair_braid_01", mod.Id));
            var list = Catalogue();
            foreach (var name in steps.Keys.Where(n => n != "hair_braid_01"))
            {
                Assert.NotNull(Blocks.Find(name, mod.Id));
                Assert.Contains("refined-bodies:" + name, list.Keys);
            }
        });

    [Fact]
    public void Each_cooked_set_takes_the_place_of_a_model_of_ours()
    {
        var from = Folder();
        Assert.SkipUnless(Finished, NotCooked);
        var listed = JsonNode.Parse(File.ReadAllText(Path.Combine(from, "assets", "assets.json")))!["entries"]!.AsArray().Where(e => (string?)e!["kind"] == "resource")
            .GroupBy(e => Guid.Parse((string)e!["guid"]!)).ToDictionary(g => g.Key, g => g.Select(e => ((string)e!["file"]!, (string?)e["mode"])).ToArray());
        foreach (var name in Steps(from).Keys)
        {
            var file = File.ReadAllBytes(Path.Combine(from, "assets", "cooked", name + ".kbones"));
            Assert.True(file.AsSpan().IndexOf("KST1"u8) > 0, $"{name}: cooked without strands");
            Guid At(int fromEnd) => new(file.AsSpan(file.Length - fromEnd, 16), bigEndian: !listed.ContainsKey(new Guid(file.AsSpan(file.Length - fromEnd, 16))));
            Assert.Equal(($"cooked/refined_{name}.bin", "override"), Assert.Single(listed[At(32)]));        // the model at rest, in place of the game's
            var (moving, mode) = Assert.Single(listed[At(16)]);                                             // the one the strands move
            Assert.StartsWith($"cooked/refined_{name}-strand-", moving);
            Assert.Equal("new", mode);
        }
    }

    /// <summary>The mod as a package lays it down, with nothing but what the sets need. Of a finished package its own program, else the one of these tests.</summary>
    private static void Put(string from, string to, IEnumerable<JsonObject> steps)
    {
        void Take(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(to, file))!);
            File.Copy(Path.Combine(from, file), Path.Combine(to, file), true);
        }
        if (Finished)
        {
            Take("RefinedBodies.dll");
            Take("kiln.mod.json");
        }
        else
        {
            var mod = typeof(RefinedBodiesMod).Assembly.Location;
            File.Copy(mod, Path.Combine(to, Path.GetFileName(mod)));
            File.Copy(Path.Combine(Path.GetDirectoryName(mod)!, "RefinedBodies.kiln.mod.json"), Path.Combine(to, "kiln.mod.json"));
        }
        Take(MovingHair.Recipe);
        foreach (var s in steps)
        {
            foreach (var file in new[] { s["model"], s["rest"], s["female"]?["rest"] }) if (file is not null) Take((string)file!);
            if (Finished) Take($"assets/cooked/{(string)s["name"]!}.kbones");
        }
    }
}
