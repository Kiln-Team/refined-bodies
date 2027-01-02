// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.TestKit;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

public sealed class ModTests
{
    [Fact]
    public void The_mod_loads_and_unloads_where_every_service_it_uses_is_missing()
    {
        using var kiln = new KilnHarness();
        var mod = kiln.Load<RefinedBodiesMod>();
        kiln.Step(3);
        Assert.True(mod.IsLoaded, mod.Error ?? kiln.DumpLogs());
        Assert.True(kiln.HasLog("Refined Bodies", mod.Id), kiln.DumpLogs());
        kiln.Players.Join("Ada");
        kiln.Step(3);
        kiln.Unload(mod);
        kiln.Step();
    }

    [Fact]
    public void The_main_menu_shows_the_saved_choice_then_the_creators_then_the_settings()
    {
        var off = new ServerSettings { NewBodyForEverybody = false, NewFaceForEverybody = false };
        var on = new ServerSettings { NewBodyForEverybody = true, NewFaceForEverybody = true };
        var creator = new Choice(false, true, false, SkinLight.Strong);
        Assert.Equal((false, true, SkinLight.Off, true), RefinedBodiesMod.Displayed(false, true, SkinLight.Off, null, creator, off));
        Assert.Equal((true, false, SkinLight.Strong, true), RefinedBodiesMod.Displayed(null, null, null, null, creator, on));
        Assert.Equal((true, false, SkinLight.Strong, true), RefinedBodiesMod.Displayed(null, null, null, null, creator, off));
        Assert.Equal((true, true, SkinLight.On, true), RefinedBodiesMod.Displayed(null, null, null, null, Choice.None, on));
        Assert.Equal((false, false, SkinLight.On, true), RefinedBodiesMod.Displayed(null, null, null, null, null, off));
    }

    [Fact]
    public void A_guest_on_a_host_does_not_get_the_hosts_graphics_and_editor_warnings()
    {
        using var kiln = new KilnHarness();
        kiln.Capabilities.Override("vfx.subsurface", false, "kiln-vfx.dll is off");
        kiln.Capabilities.Override(CharacterBody.ProportionsCapability, false, "proportions off");
        EntityId host = new(1), guest = new(2);
        var strong = Choice.None with { Light = SkinLight.Strong };
        var lightOn = Choice.None with { Light = SkinLight.On };
        var lightOff = Choice.None with { Light = SkinLight.Off };
        var figure = Choice.None with { Figure = true };

        var probedTabs = false;
        bool NoTabs() { probedTabs = true; return false; }

        Assert.Empty(RefinedBodiesMod.LocalWarnings(guest, strong, isClient: true, isHosting: true, host, NoTabs, RefinedBodiesMod.Lacks, Capabilities.Why));
        Assert.Empty(RefinedBodiesMod.LocalWarnings(guest, figure, isClient: true, isHosting: true, host, NoTabs, RefinedBodiesMod.Lacks, Capabilities.Why));
        Assert.False(probedTabs);

        var hostStrong = RefinedBodiesMod.LocalWarnings(host, strong, isClient: true, isHosting: true, host, NoTabs, RefinedBodiesMod.Lacks, Capabilities.Why).ToArray();
        Assert.Equal([
            $"It is kept, but not drawn here: {Capabilities.Why("vfx.subsurface")}",
            "The tabs in the barber aren't available on this build.",
            $"It is kept, but not drawn here: {Capabilities.Why(CharacterBody.ProportionsCapability)}",
        ], hostStrong);

        var hostOn = RefinedBodiesMod.LocalWarnings(host, lightOn, isClient: true, isHosting: true, host, () => true,
            cap => cap == "vfx.subsurface", Capabilities.Why).ToArray();
        Assert.Equal([$"It is kept, but not drawn here: {Capabilities.Why("vfx.subsurface")}"], hostOn);

        var hostOff = RefinedBodiesMod.LocalWarnings(host, lightOff, isClient: true, isHosting: true, host, NoTabs, RefinedBodiesMod.Lacks, Capabilities.Why).ToArray();
        Assert.Equal([
            "The tabs in the barber aren't available on this build.",
            $"It is kept, but not drawn here: {Capabilities.Why(CharacterBody.ProportionsCapability)}",
        ], hostOff);

        Assert.Empty(RefinedBodiesMod.LocalWarnings(host, strong, isClient: true, isHosting: true, host, () => true, _ => false, _ => "unused"));
    }

    [Fact]
    public void Local_warnings_stay_silent_when_the_players_pc_is_unknown()
    {
        EntityId player = new(1);
        var strong = Choice.None with { Light = SkinLight.Strong };
        var probed = false;
        bool Fail() { probed = true; return true; }

        Assert.Empty(RefinedBodiesMod.LocalWarnings(player, strong, isClient: true, isHosting: true, EntityId.None, () => !Fail(), _ => Fail(), _ => "off"));
        Assert.Empty(RefinedBodiesMod.LocalWarnings(EntityId.None, strong, isClient: true, isHosting: true, EntityId.None, () => !Fail(), _ => Fail(), _ => "off"));
        Assert.Empty(RefinedBodiesMod.LocalWarnings(player, strong, isClient: true, isHosting: false, player, () => !Fail(), _ => Fail(), _ => "off"));
        Assert.Empty(RefinedBodiesMod.LocalWarnings(player, strong, isClient: false, isHosting: false, EntityId.None, () => !Fail(), _ => Fail(), _ => "off"));
        Assert.False(probed);
    }
}
