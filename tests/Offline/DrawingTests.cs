// SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Offline;

public sealed class DrawingTests(ITestOutputHelper output)
{
    private static readonly Color Skin = Color.FromRgba(0xcf9b7eff);

    // tests/Offline/fixtures: numbers of ../figure.py, which was checked against the real game's body
    [Theory]
    [InlineData("female")]
    [InlineData("male")]
    public void The_preview_is_shaped_like_the_games_body(string sex)
    {
        var mesh = sex == "male" ? BodyMesh.Male : BodyMesh.Female;
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", $"skin-{sex}.json")));
        var vertices = fixture.RootElement.GetProperty("vertices").EnumerateArray().Select(v => v.GetInt32()).ToArray();
        foreach (var wanted in fixture.RootElement.GetProperty("cases").EnumerateObject())
        {
            var bones = wanted.Value.GetProperty("bones").EnumerateObject()
                .ToDictionary(b => b.Name, b => new BoneSize(b.Value[0].GetSingle(), b.Value[1].GetSingle()));
            var places = new Vector3[mesh.Vertices];
            var normals = new Vector3[mesh.Vertices];
            mesh.Shape(BodyJoints.Sizes(new BodyShape { Proportions = new() { Bones = bones } }), places, normals);
            for (var i = 0; i < vertices.Length; i++)
            {
                var p = wanted.Value.GetProperty("places")[i];
                var n = wanted.Value.GetProperty("normals")[i];
                var off = Vector3.Distance(places[vertices[i]], new(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()));
                Assert.True(off < 1e-4f, $"{wanted.Name}: vertex {vertices[i]} is {off * 1000:0.00} mm off");
                Assert.True(Vector3.Dot(normals[vertices[i]], new(n[0].GetSingle(), n[1].GetSingle(), n[2].GetSingle())) > 0.9999f, $"{wanted.Name}: normal {vertices[i]}");
            }
        }
    }

    [Fact]
    public void A_step_is_drawn_in_little_time()
    {
        var painter = new FigurePainter();
        var sizes = BodyJoints.Sizes(FigureBook.Embedded.With(BodyShape.Normal, FigureBook.Embedded.Picks[1].Female));
        var times = new List<double>();
        for (var i = 0; i < 60; i++)
        {
            var clock = Stopwatch.StartNew();
            painter.Paint(BodyMesh.Female, sizes, Skin, "torso", 346, 220);
            times.Add(clock.Elapsed.TotalMilliseconds);
        }
        var first = times[0];
        times.Sort();
        var shape = Stopwatch.StartNew();
        var (places, normals) = (new Vector3[BodyMesh.Female.Vertices], new Vector3[BodyMesh.Female.Vertices]);
        for (var i = 0; i < 20; i++) BodyMesh.Female.Shape(sizes, places, normals);
        output.WriteLine($"of it the shaping: {shape.Elapsed.TotalMilliseconds / 20:0.0} ms");
        output.WriteLine($"the tab's picture, close up: {times[30]:0.0} ms (first {first:0.0} ms)");
        // the aim is 10 ms; the wide margin is for a busy build machine
        Assert.True(times[30] < 40, $"{times[30]:0.0} ms");
    }

    [Fact]
    public void Every_figure_is_drawn_to_look()
    {
        var book = FigureBook.Embedded;
        var painter = new FigurePainter();
        foreach (var body in new[] { BodyType.Female, BodyType.Male })
            foreach (var pick in book.Picks)
            {
                var sizes = BodyJoints.Sizes(book.With(BodyShape.Normal, pick.For(body)));
                const int width = 340, height = 400;
                var views = painter.Paint(BodyMesh.Of(body), sizes, Skin, "whole", width, height);
                var picture = new byte[3 * width * height * 4];
                for (var y = 0; y < height; y++)
                    for (var i = 0; i < views.Length; i++)
                        views[i].AsSpan(y * width * 4, width * 4).CopyTo(picture.AsSpan((y * 3 + i) * width * 4));
                Look.Save($"{body}-{pick.Name}.png".ToLowerInvariant(), 3 * width, height, picture);
            }
    }
}
