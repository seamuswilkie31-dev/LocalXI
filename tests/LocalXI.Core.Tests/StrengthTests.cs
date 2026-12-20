using LocalXI.Core.Config;
using LocalXI.Core.Server;

namespace LocalXI.Core.Tests;

public class StrengthTests
{
    [Fact]
    public void Settings_LeaveNormalStrengthAlone()
    {
        var settings = ServerTuning.Settings(new ServerOptions());
        Assert.DoesNotContain(settings.Keys, k => k.Contains("_HP_") || k.Contains("_MP_") || k.Contains("_TP_"));
    }

    [Fact]
    public void Settings_SetLandSandBoatMultipliers()
    {
        var options = new ServerOptions
        {
            Rules = new WorldRules { MonsterHpPercent = 50, NmMpPercent = 200, TrustHpPercent = 150, TrustTpPercent = 125, PlayerTpPercent = 300, MonsterTpPercent = 75 },
        };

        var settings = ServerTuning.Settings(options);
        Assert.Equal("0.5", settings["XI_MAP_MOB_HP_MULTIPLIER"]);
        Assert.Equal("2", settings["XI_MAP_NM_MP_MULTIPLIER"]);
        Assert.Equal("1.5", settings["XI_MAP_ALTER_EGO_HP_MULTIPLIER"]);
        Assert.Equal("1.25", settings["XI_MAP_TRUST_TP_MULTIPLIER"]);
        Assert.Equal("1.25", settings["XI_MAP_FELLOW_TP_MULTIPLIER"]);
        Assert.Equal("3", settings["XI_MAP_PLAYER_TP_MULTIPLIER"]);
        Assert.Equal("0.75", settings["XI_MAP_MOB_TP_MULTIPLIER"]);
        Assert.False(settings.ContainsKey("XI_MAP_NM_HP_MULTIPLIER"));
    }

    [Fact]
    public void Settings_KeepHpWithinLandSandBoatsRange()
    {
        var settings = ServerTuning.Settings(new ServerOptions { Rules = new WorldRules { MonsterHpPercent = 900, NmHpPercent = 1 } });
        Assert.Equal("2", settings["XI_MAP_MOB_HP_MULTIPLIER"]);
        Assert.Equal("0.1", settings["XI_MAP_NM_HP_MULTIPLIER"]);
    }

    [Fact]
    public void Module_ChangesPlayerHpAndMpOnce()
    {
        var module = WorldRulesModule.Module(new WorldRules { PlayerHpPercent = 150, PlayerMpPercent = 50 })!;
        Assert.Contains("local playerHpBonus = 50", module);
        Assert.Contains("local playerMpBonus = -50", module);
        Assert.Contains("player:addMod(xi.mod.HPP, playerHpBonus)", module);
        Assert.Contains("player:setLocalVar('[LocalXI]WorldRules', 1)", module);
    }

    [Fact]
    public void Module_IsNotWrittenForNormalPlayers()
    {
        Assert.Null(WorldRulesModule.Module(new WorldRules()));
    }
}
