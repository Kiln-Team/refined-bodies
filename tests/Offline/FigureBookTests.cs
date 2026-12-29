// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

public sealed class FigureBookTests
{
    private static readonly FigureBook Book = FigureBook.Embedded;

    [Fact]
    public void Values_come_back_from_the_saved_sizes_without_drift()
    {
        var random = new Random(7);
        var shape = BodyShape.Normal;
        for (var round = 0; round < 400; round++)
        {
            var values = Book.Parts.Select(_ => random.Next(FigureBook.Least, FigureBook.Most + 1)).ToArray();
            shape = Book.With(shape, values);
            Assert.Equal(values, Book.Values(shape));
            Assert.Equal(shape, Book.With(shape, Book.Values(shape)));
        }
        Assert.Equal(BodyShape.Normal, Book.With(shape, new int[Book.Parts.Count]));
    }

    [Fact]
    public void Every_figure_can_be_picked_and_is_different()
    {
        foreach (var body in new[] { BodyType.Female, BodyType.Male })
        {
            foreach (var pick in Book.Picks) Assert.Equal(pick.For(body), Book.Values(Book.With(BodyShape.Normal, pick.For(body))));
            Assert.Equal(Book.Picks.Count, Book.Picks.Select(p => string.Join(',', p.For(body))).Distinct().Count());
        }
        // each part has one slider on one page
        Assert.Equal(Enumerable.Range(0, Book.Parts.Count), Book.Pages.SelectMany(p => p.Parts).Order());
    }

    [Fact]
    public void Height_and_other_mods_bones_stay()
    {
        var theirs = new BodyShape
        {
            Height = 1.1f, Width = 1.21f, Labels = 0.9f,
            Proportions = new()
            {
                Torso = new(1.05f, 1.2f),
                Legs = new(1.02f, 1),
                Bones = new Dictionary<string, BoneSize> { ["j40"] = new(1.3f, 1.4f), ["Spine"] = new(1, 1.1f), ["j3_KneeL"] = new(1.05f, 1.3f) },
            },
        };
        var values = Book.Values(theirs);
        values[Book.Find("waist")] = -40;
        values[Book.Find("legLength")] = 50;
        var mine = Book.With(theirs, values);

        Assert.Equal((theirs.Height, theirs.Width, theirs.Labels), (mine.Height, mine.Width, mine.Labels));
        Assert.Equal((theirs.Proportions!.Torso, theirs.Proportions.Legs), (mine.Proportions!.Torso, mine.Proportions.Legs));
        Assert.Equal(new BoneSize(1.3f, 1.4f), mine.Proportions.Bones["j40"]);
        Assert.Equal(new BoneSize(1, 1.1f), mine.Proportions.Bones["Spine"]);
        // the knee somebody saved under its long name keeps the name and its thickness, and gets our length
        Assert.False(mine.Proportions.Bones.ContainsKey("j3"));
        Assert.Equal(1.3f, mine.Proportions.Bones["j3_KneeL"].Thickness);
        // our sizes are on top of theirs: the waist is slimmer than their spine, not than the game's
        Assert.True(mine.Proportions.Bones["j12"].Thickness < 1.1f && mine.Proportions.Bones["j12"].Thickness > 0.9f);
        Assert.Equal(-40, Book.Values(mine)[Book.Find("waist")]);

        // and back at 0 our bones are gone, theirs are as they were
        values[Book.Find("waist")] = 0;
        var back = Book.With(mine, values);
        Assert.False(back.Proportions!.Bones.ContainsKey("j12"));
        Assert.Equal(new BoneSize(1, 1.1f), back.Proportions.Bones["Spine"]);
    }

    [Fact]
    public void A_size_beyond_the_sliders_stays_until_its_slider_moves()
    {
        // the first try of this mod allowed three times as much
        var old = new BodyShape { Proportions = new() { Bones = new Dictionary<string, BoneSize> { ["Neck"] = new(1.12f, 0.52f) } } };
        var values = Book.Values(old);
        Assert.Equal(-100, values[Book.Find("neck")]);
        values[Book.Find("head")] = 20;
        Assert.Equal(new BoneSize(1.12f, 0.52f), Book.With(old, values).Proportions!.Bones["Neck"]);
        values[Book.Find("neck")] = 0;
        Assert.Equal(new BoneSize(1.12f, 1), Book.With(old, values).Proportions!.Bones["Neck"]);
        values[Book.Find("neckLength")] = 0;
        Assert.False(Book.With(old, values).Proportions!.Bones.ContainsKey("Neck"));
    }

    [Fact]
    public void Saved_single_bone_for_neck_or_hips_is_read_and_edited()
    {
        var saved = new BodyShape
        {
            Proportions = new()
            {
                Bones = new Dictionary<string, BoneSize>
                {
                    ["j16"] = new(1.14f, 0.8f),
                    ["j40"] = new(1.3f, 1.4f),
                },
            },
        };
        var values = Book.Values(saved);
        Assert.Equal(-50, values[Book.Find("neck")]);
        Assert.Equal(40, values[Book.Find("neckLength")]);

        var afterNeck = Book.With(saved, FigureCommand.Read(Book, BodyType.Female, values, "neck", "50").Values!);
        Assert.Equal(2, afterNeck.Proportions!.Bones.Count);
        Assert.False(afterNeck.Proportions.Bones.ContainsKey("Neck"));
        Assert.Equal(new BoneSize(1.14f, 1.2f), afterNeck.Proportions.Bones["j16"]);
        Assert.Equal(new BoneSize(1.3f, 1.4f), afterNeck.Proportions.Bones["j40"]);
        Assert.Equal(50, Book.Values(afterNeck)[Book.Find("neck")]);
        Assert.Equal(40, Book.Values(afterNeck)[Book.Find("neckLength")]);

        var afterLength = Book.With(afterNeck, FigureCommand.Read(Book, BodyType.Female, Book.Values(afterNeck), "neckLength", "-40").Values!);
        Assert.False(afterLength.Proportions!.Bones.ContainsKey("Neck"));
        Assert.Equal(new BoneSize(0.86f, 1.2f), afterLength.Proportions.Bones["j16"]);
        Assert.Equal(50, Book.Values(afterLength)[Book.Find("neck")]);
        Assert.Equal(-40, Book.Values(afterLength)[Book.Find("neckLength")]);

        var reset = Book.Values(afterLength);
        reset[Book.Find("neck")] = 0;
        reset[Book.Find("neckLength")] = 0;
        var cleared = Book.With(afterLength, reset);
        Assert.False(cleared.Proportions!.Bones.ContainsKey("j16"));
        Assert.False(cleared.Proportions.Bones.ContainsKey("Neck"));
        Assert.Equal(new BoneSize(1.3f, 1.4f), cleared.Proportions.Bones["j40"]);

        var pelvis = new BodyShape
        {
            Proportions = new()
            {
                Bones = new Dictionary<string, BoneSize>
                {
                    ["j1_Pelvis"] = new(1.05f, 0.85f),
                    ["j40"] = new(1.3f, 1.4f),
                },
            },
        };
        var afterHips = Book.With(pelvis, FigureCommand.Read(Book, BodyType.Female, Book.Values(pelvis), "hips", "50").Values!);
        Assert.Equal(2, afterHips.Proportions!.Bones.Count);
        Assert.False(afterHips.Proportions.Bones.ContainsKey("Hips"));
        Assert.Equal(1.05f, afterHips.Proportions.Bones["j1_Pelvis"].Length);
        Assert.Equal(1.05 * 1.075, afterHips.Proportions.Bones["j1_Pelvis"].Thickness, 5);
        Assert.Equal(new BoneSize(1.3f, 1.4f), afterHips.Proportions.Bones["j40"]);
        Assert.Equal(50, Book.Values(afterHips)[Book.Find("hips")]);

        var shortHips = new BodyShape { Proportions = new() { Bones = new Dictionary<string, BoneSize> { ["j1"] = new(1f, 0.85f) } } };
        Assert.Equal(-100, Book.Values(shortHips)[Book.Find("hips")]);
        var editedShort = Book.With(shortHips, FigureCommand.Read(Book, BodyType.Female, Book.Values(shortHips), "hips", "50").Values!);
        Assert.False(editedShort.Proportions!.Bones.ContainsKey("Hips"));
        Assert.Equal(new BoneSize(1f, 1.075f), editedShort.Proportions.Bones["j1"]);
        Assert.Equal(50, Book.Values(editedShort)[Book.Find("hips")]);

        var overPart = new BodyShape { Proportions = new() { Neck = new(1.05f, 1.1f), Bones = new Dictionary<string, BoneSize> { ["j16"] = new(1.05f, 0.88f) } } };
        Assert.Equal(-50, Book.Values(overPart)[Book.Find("neck")]);
        var backToPart = Book.With(overPart, new int[Book.Parts.Count]);
        Assert.Empty(backToPart.Proportions!.Bones);
        Assert.Equal(new BoneSize(1.05f, 1.1f), backToPart.Proportions.Neck);
    }

    [Fact]
    public void A_single_bone_covering_its_group_wins_and_clears_cleanly()
    {
        var shadowed = new BodyShape
        {
            Proportions = new()
            {
                Bones = new Dictionary<string, BoneSize>
                {
                    ["Neck"] = new(1.1f, 1.2f),
                    ["j16"] = new(1f, 0.8f),
                    ["Hips"] = new(1f, 1.15f),
                    ["j1_Pelvis"] = new(1f, 0.85f),
                },
            },
        };
        var values = Book.Values(shadowed);
        Assert.Equal(-50, values[Book.Find("neck")]);
        Assert.Equal(0, values[Book.Find("neckLength")]);
        Assert.Equal(-100, values[Book.Find("hips")]);

        var edited = Book.With(shadowed, FigureCommand.Read(Book, BodyType.Female, values, "neck", "50").Values!);
        Assert.False(edited.Proportions!.Bones.ContainsKey("Neck"));
        Assert.Equal(new BoneSize(1f, 1.2f), edited.Proportions.Bones["j16"]);
        Assert.Equal(50, Book.Values(edited)[Book.Find("neck")]);
        Assert.Equal(0, Book.Values(edited)[Book.Find("neckLength")]);

        var zeroed = Book.With(shadowed, new int[Book.Parts.Count]);
        Assert.Equal(BodyShape.Normal, zeroed);
        Assert.Equal(0, Book.Values(zeroed)[Book.Find("neck")]);
        Assert.Equal(0, Book.Values(zeroed)[Book.Find("neckLength")]);
        Assert.Equal(0, Book.Values(zeroed)[Book.Find("hips")]);

        var refined = Book.With(BodyShape.Normal, Book.Picks[1].Female);
        var covered = new Dictionary<string, BoneSize>(refined.Proportions!.Bones, StringComparer.Ordinal) { ["j16"] = new(1f, 0.8f) };
        Assert.False(Book.Matches(refined with { Proportions = refined.Proportions with { Bones = covered } }, Book.Picks[1].Female));
    }

    [Theory]
    [InlineData(null, null, "refined")]
    [InlineData("OFF", null, "game")]
    [InlineData("Original", null, "game")]
    [InlineData("game", null, "game")]
    [InlineData("STRONG", null, "strong")]
    public void The_command_picks_figures(string? what, string? number, string figure) =>
        Assert.Equal(Book.Picks.Single(p => p.Id == figure).For(BodyType.Male),
            FigureCommand.Read(Book, BodyType.Male, new int[Book.Parts.Count], what, number).Values);

    [Theory]
    [InlineData(null, null, null, null, true)]
    [InlineData("off", null, false, false, true)]
    [InlineData("game", null, null, null, true)]
    [InlineData("Body", "ON", true, null, false)]
    [InlineData("body", "off", false, null, false)]
    [InlineData("face", "on", null, true, false)]
    [InlineData("Face", "OFF", null, false, false)]
    public void The_command_switches_the_models(string? what, string? number, bool? body, bool? face, bool figure)
    {
        var (values, choice) = FigureCommand.Read(Book, BodyType.Male, new int[Book.Parts.Count], what, number);
        Assert.Equal((new Choice(figure, body, face), figure), (choice, values is not null));
    }

    [Theory]
    [InlineData("skinlight", "off", 1)]
    [InlineData("SkinLight", "On", 0)]
    [InlineData("skinlight", "STRONG", 2)]
    public void The_command_sets_the_light_under_the_skin(string what, string number, int light)
    {
        var (values, choice) = FigureCommand.Read(Book, BodyType.Male, new int[Book.Parts.Count], what, number);
        Assert.Equal((null, Choice.None with { Light = (SkinLight)light }), (values, choice));
        Assert.EndsWith("neither.", FigureCommand.Describe(Book, choice, new WornLook(new int[Book.Parts.Count], WornModel.Game, WornModel.Game, true, [])));
        foreach (var wrong in new[] { null, "1", "off, on", "bright" })
            Assert.Throws<CommandException>(() => FigureCommand.Read(Book, BodyType.Male, new int[Book.Parts.Count], what, wrong));
    }

    [Theory]
    [InlineData("neckLength", "-40", null)]
    [InlineData("Neck length", "-40", null)]
    [InlineData("neck", "length", "-40")]
    public void Neck_length_and_thickness_are_independent(string what, string number, string? last)
    {
        var now = Book.Picks[1].Female;
        var values = FigureCommand.Read(Book, BodyType.Female, now, what, number, last).Values!;
        var size = Book.With(BodyShape.Normal, values).Proportions!.Bones["Neck"];
        Assert.Equal(0.86 * (1 + now[Book.Find("height")] / 1000.0), size.Length, 5);
        Assert.Equal(Book.With(BodyShape.Normal, now).Proportions!.Bones["Neck"].Thickness, size.Thickness);
        Assert.Equal(-40, Book.Values(Book.With(BodyShape.Normal, values))[Book.Find("neckLength")]);
    }

    [Theory]
    [InlineData("armLength", "100", null, 1.1)]
    [InlineData("arm", "length", "-100", 0.9)]
    [InlineData("Arm length", "0", null, 1)]
    public void Arm_length_makes_upper_and_forearm_longer_and_nothing_else(string what, string number, string? last, double factor)
    {
        var now = Book.Picks[1].Female;
        Assert.Equal(50, now[Book.Find("armLength")]);          // 5 percent: the game's own arm length again
        Assert.Equal(0, Book.Picks[1].Male[Book.Find("armLength")]);
        var before = Book.With(BodyShape.Normal, now).Proportions!.Bones;
        var after = Book.With(BodyShape.Normal, FigureCommand.Read(Book, BodyType.Female, now, what, number, last).Values!).Proportions!.Bones;
        Assert.Equal(before["Arms"].Length * factor / 1.05, after["Arms"].Length, 5);
        Assert.Equal(before["Arms"].Thickness, after["Arms"].Thickness);
        Assert.Equal(before.Where(b => b.Key != "Arms").OrderBy(b => b.Key), after.Where(b => b.Key != "Arms").OrderBy(b => b.Key));
    }

    [Fact]
    public void The_command_sets_one_part_and_refuses_nonsense()
    {
        var now = Book.Picks[1].For(BodyType.Female);
        var other = now[Book.Find("waist")] == -40 ? -45 : -40;  // the refined figure's own numbers are still being tuned
        var values = FigureCommand.Read(Book, BodyType.Female, now, "waist", other.ToString(System.Globalization.CultureInfo.InvariantCulture)).Values!;
        Assert.Equal(other, values[Book.Find("waist")]);
        Assert.Equal(now.Length - 1, now.Zip(values).Count(p => p.First == p.Second));
        foreach (var (what, number) in new[] { ("waist", null), ("waist", "101"), ("waist", "NaN"), ("tail", "5"), ("60", null), ("body", null), ("body", "50"), ("face", null), ("face", "5"), ("off", "5") })
            Assert.Throws<CommandException>(() => FigureCommand.Read(Book, BodyType.Female, now, what, number));
    }
}
