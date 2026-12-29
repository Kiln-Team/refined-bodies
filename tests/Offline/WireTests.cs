// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

public sealed class WireTests
{
    private static readonly FigureBook Book = FigureBook.Embedded;

    private static (string, long)[] Good => [.. Book.Parts.Select((p, i) => (p.Id, (long)(i * 5 - 30)))];

    [Fact]
    public void Messages_arrive_as_they_were_sent_with_the_transports_zeros_behind_them()
    {
        var wear = new Wear(7, Guid.NewGuid(), new Choice(true, false, true, SkinLight.Strong), Good);
        var r = Padded(wear.Encode);
        var wearBack = Wear.Decode(ref r);
        Assert.Equal(wear.Values, wearBack.Values);
        Assert.Equal((wear.Request, wear.Character, wear.Choice), (wearBack.Request, wearBack.Character, wearBack.Choice));

        var ask = new Ask(8, [(Guid.NewGuid(), new Choice(false, true, false))]);
        r = Padded(ask.Encode);
        Assert.Equal(ask.Chosen, Ask.Decode(ref r).Chosen);

        var has = new Has(8, Guid.NewGuid(), true, Good, true, false, "no");
        r = Padded(has.Encode);
        var hasBack = Has.Decode(ref r);
        Assert.Equal(has.Values, hasBack.Values);
        Assert.Equal((has.NewBody, has.NewFace, has.Character, has.Refused), (hasBack.NewBody, hasBack.NewFace, hasBack.Character, hasBack.Refused));
    }

    [Fact]
    public void Every_choice_has_one_byte_and_every_other_byte_is_refused()
    {
        var good = new HashSet<Choice>();
        for (var b = 0; b < 256; b++)
            try
            {
                var r = new NetReader([(byte)b]);
                var choice = Choice.Decode(ref r);
                Assert.True(good.Add(choice));
                var w = new NetWriter();
                choice.Encode(w);
                Assert.Equal([(byte)b], w.ToArray());
            }
            catch (NetFormatException) { }
        Assert.Equal(72, good.Count);
    }

    [Fact]
    public void The_server_takes_only_what_the_tab_could_have_sent()
    {
        Assert.Null(ServerPart.Check(Book, Good, out var values));
        Assert.Equal(Good.Select(g => (int)g.Item2), values);

        Refuses(g => g[3].Item2 = 101);
        Refuses(g => g[3].Item2 = -101);
        Refuses(g => g[3].Item2 = long.MaxValue);
        Refuses(g => g[3].Item1 = "j40");
        Refuses(g => g[3] = g[4]);
        Assert.NotNull(ServerPart.Check(Book, Good[1..], out _));
        Assert.NotNull(ServerPart.Check(Book, [], out _));

        static void Refuses(Action<(string, long)[]> spoil)
        {
            var bad = Good;
            spoil(bad);
            Assert.NotNull(ServerPart.Check(Book, bad, out _));
        }
    }

    [Fact]
    public void A_message_that_claims_too_much_is_not_read()
    {
        var ask = new NetWriter().UInt32(1).VarUInt(1_000_000).ToArray();
        Assert.Throws<NetFormatException>(() => { var r = new NetReader(ask); Ask.Decode(ref r); });
        BadWear(Header().VarUInt(1_000_000));
        BadWear(Header().Raw([0x80, 0]));
        BadWear(Header().VarUInt(1).String(new string('x', 33)).VarInt(1));
        BadWear(Header().VarUInt(1).String("feet").VarInt(5).Byte(1));
        BadWear(Header().VarUInt(1).String("feet").Raw([0x80, 0x80, 0]));

        static NetWriter Header() => new NetWriter().UInt32(1).Guid(Guid.NewGuid()).Byte(4).Byte(2);
        static void BadWear(NetWriter bytes) =>
            Assert.Throws<NetFormatException>(() => { var r = new NetReader(bytes.ToArray()); Wear.Decode(ref r); });
    }

    private static NetReader Padded(Action<NetWriter> encode)
    {
        var w = new NetWriter();
        encode(w);
        byte[] padded = [.. w.ToArray(), 0, 0, 0];
        return new NetReader(padded);
    }
}
