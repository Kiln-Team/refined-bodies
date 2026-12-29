// SPDX-License-Identifier: MIT
using Kiln.TestKit;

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
}
