using LocalXI.Core.Config;
using LocalXI.Core.Game;
using LocalXI.Core.Server;

namespace LocalXI.Core.Tests;

// The 0.3.0 additions: Settings-page addons, world rules, the auction house bot and PlayOnline editions.

public class SettingsAddonTests
{
    [Fact]
    public void Xiv1ui_BringsNameplateAlong()
    {
        var resolved = AddonManager.Resolve(new AddonSettings { Enabled = ["xiv1ui"] }).Select(a => a.Id).ToList();
        Assert.Contains("xiv1ui", resolved);
        Assert.Contains("nameplate", resolved);
    }

    [Fact]
    public void DrawDistanceAndFps_LoadFromTheSettingsPage()
    {
        var settings = new AddonSettings { Enabled = [], DrawDistance = 5, Fps60 = true };
        var resolved = AddonManager.Resolve(settings);
        Assert.Contains(AddonManager.DrawDistanceAddon, resolved);
        Assert.Contains(AddonManager.FpsAddon, resolved);

        var commands = AddonManager.SettingCommands(settings, resolved);
        Assert.Contains("/fps 1", commands);
        Assert.Contains("/drawdistance setworld 5", commands);

        Assert.Empty(AddonManager.Resolve(new AddonSettings { Enabled = [] }));
    }

    [Fact]
    public void Upgrade_MovesDrawDistanceOffTheAddonList()
    {
        var ticked = new AddonSettings { Enabled = ["drawdistance", "distance"], DrawDistance = 6 };
        AddonManager.Upgrade(ticked);
        Assert.DoesNotContain("drawdistance", ticked.Enabled);
        Assert.Equal(6, ticked.DrawDistance); // it was in use: the distance carries over to the Settings page

        var unticked = new AddonSettings { Enabled = ["distance"], DrawDistance = 6 };
        AddonManager.Upgrade(unticked);
        Assert.Equal(0, unticked.DrawDistance); // never loaded before, so the game's own distance stays
    }

    [Fact]
    public void WatchExp_IsListedAsUnavailable() =>
        Assert.Contains(AddonManager.Unavailable, u => u.Name.Contains("WatchExp"));
}

public class WorldRulesTests
{
    [Fact]
    public void NormalRules_WriteNoModule() => Assert.Null(WorldRulesModule.Module(new WorldRules()));

    [Fact]
    public void EachRule_AddsItsOverride()
    {
        var module = WorldRulesModule.Module(new WorldRules
        {
            GuildRestock = GuildRestock.NeverRunOut,
            RegionalVendorsAlwaysOpen = true,
            TreasureHunterBonus = 2,
            EasyFullSpeedAhead = true,
            RespawnPercent = 50,
        })!;

        Assert.Contains("Module:new('localxi_world_rules')", module);
        Assert.Contains("m:addOverride('xi.guildShops.onPlayerBuy'", module);
        Assert.Contains("local neverRunOut = true", module);
        Assert.Contains("m:addOverride('xi.shop.handleRegionalShop'", module);
        Assert.Contains("local treasureHunterBonus = 2", module);
        Assert.Contains("duration              = 1200", module);
        Assert.Contains("m:addOverride('xi.mob.onMobDeathEx'", module);
        Assert.Contains("local respawnPercent = 50", module);
    }

    [Fact]
    public void FullSpeedAheadAlone_StillHasAnOverride() =>
        Assert.Contains("m:addOverride(", WorldRulesModule.Module(new WorldRules { EasyFullSpeedAhead = true })!);

    [Fact]
    public void CofferWait_ScalesBothIllusionRanges()
    {
        var settings = ServerTuning.Settings(new ServerOptions { Rules = new WorldRules { CofferWaitPercent = 10 } });
        Assert.Equal("90", settings["XI_MAIN_COFFER_MIN_ILLUSION_TIME"]);
        Assert.Equal("360", settings["XI_MAIN_CHEST_MAX_ILLUSION_TIME"]);
        Assert.Equal("0", ServerTuning.Settings(new ServerOptions { Rules = new WorldRules { CofferWaitPercent = 0 } })["XI_MAIN_COFFER_MAX_ILLUSION_TIME"]);
    }
}

public class WorldRuleSettingsFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("localxi-rules-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Multipliers_GoInMapAndMainLua()
    {
        var defaults = Path.Combine(_root, "settings", "default");
        Directory.CreateDirectory(defaults);
        File.WriteAllText(Path.Combine(defaults, "map.lua"),
            "xi.settings.map =\n{\n    EXP_RATE = 1.0,\n    SKILLUP_CHANCE_MULTIPLIER = 1.0,\n    CRAFT_CHANCE_MULTIPLIER = 1.0,\n" +
            "    DROP_RATE_MULTIPLIER = 1.0,\n    MOB_GIL_MULTIPLIER = 1.0,\n}\n");
        File.WriteAllText(Path.Combine(defaults, "main.lua"),
            "xi.settings.main =\n{\n    SERVER_NAME = 'Nameless',\n    NM_LOTTERY_CHANCE = 1.0,\n    NM_LOTTERY_COOLDOWN = 1.0,\n" +
            "    CASKET_DROP_RATE = 0.1,\n    GIL_RATE = 1.0,\n}\n");

        var problems = ServerSettingsFiles.Apply(_root, new ServerOptions
        {
            ExpRate = 10.0,
            Rules = new WorldRules { NmSpawnChance = -1, NmCooldown = 0, CasketRate = 0.3, QuestGilRate = 2, SkillUpRate = 3, CraftSkillUpRate = 2, DropRate = 5, MonsterGilRate = 1.5 },
        });

        Assert.Empty(problems);
        var map = File.ReadAllText(Path.Combine(_root, "settings", "map.lua"));
        Assert.Contains("EXP_RATE = 10.0,", map);
        Assert.Contains("SKILLUP_CHANCE_MULTIPLIER = 3.0,", map);
        Assert.Contains("CRAFT_CHANCE_MULTIPLIER = 2.0,", map);
        Assert.Contains("DROP_RATE_MULTIPLIER = 5.0,", map);
        Assert.Contains("MOB_GIL_MULTIPLIER = 1.5,", map);

        var main = File.ReadAllText(Path.Combine(_root, "settings", "main.lua"));
        Assert.Contains("NM_LOTTERY_CHANCE = -1.0,", main);
        Assert.Contains("NM_LOTTERY_COOLDOWN = 0.0,", main);
        Assert.Contains("CASKET_DROP_RATE = 0.3,", main);
        Assert.Contains("GIL_RATE = 2.0,", main);
    }
}

public class AuctionBotTests
{
    [Fact]
    public void Groups_CoverEveryAuctionCategoryOnce()
    {
        var all = AuctionHouseBot.Groups.SelectMany(g => g.Categories).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());

        // Every real auction house category (1 to 65, less the unused 27) belongs to a group.
        var expected = Enumerable.Range(1, 65).Where(c => c != 27);
        Assert.Equal(expected, AuctionHouseBot.CategoriesOf(AuctionBotCategories.All));
    }

    [Fact]
    public void ChosenGroups_OnlyThoseCategories()
    {
        var categories = AuctionHouseBot.CategoriesOf(AuctionBotCategories.Crystals | AuctionBotCategories.Medicines);
        Assert.Equal([33, 35], categories);
        Assert.Empty(AuctionHouseBot.CategoriesOf(AuctionBotCategories.None));
    }
}

public class PlayOnlineRegionTests
{
    [Fact]
    public void NorthAmerican_LeavesXiloadersDefault()
    {
        var account = new AccountSettings { Username = "seamus", Password = "hunter22" };
        Assert.DoesNotContain("--lang", GameLauncher.XiloaderCommand("127.0.0.1", account));
        Assert.EndsWith("--hide --lang EU", GameLauncher.XiloaderCommand("127.0.0.1", account, PlayOnlineRegion.EU));
        Assert.EndsWith("--hide --lang JP", GameLauncher.XiloaderCommand("127.0.0.1", account, PlayOnlineRegion.JP));
    }

    [Theory]
    [InlineData(PlayOnlineRegion.US, @"SOFTWARE\PlayOnlineUS")]
    [InlineData(PlayOnlineRegion.EU, @"SOFTWARE\PlayOnlineEU")]
    [InlineData(PlayOnlineRegion.JP, @"SOFTWARE\PlayOnline")]
    public void RegistryKeys_AreXiloaders(PlayOnlineRegion region, string key) => Assert.Equal(key, PlayOnlineRegistry.KeyName(region));

    [Fact]
    public void EuropeanCore_MeansEuropean()
    {
        var root = Directory.CreateTempSubdirectory("localxi-pol-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "viewer", "com"));
            File.WriteAllText(Path.Combine(root, "viewer", "com", "polcoreeu.dll"), "");
            Assert.Equal(PlayOnlineRegion.EU, PlayOnlineRegistry.DetectRegion(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

public class SeasonalLazyZoneTests
{
    [Fact]
    public void LazyZones_DecorateStarlightCitiesOnEntry()
    {
        var events = new SeasonalEventSettings();
        Assert.Null(SeasonalEvents.Module(events));                      // nothing forced, every zone loaded at start
        var module = SeasonalEvents.Module(events, lazyZones: true)!;   // zones loaded later miss the decorations
        Assert.Contains("m:addOverride('xi.player.onGameIn'", module);
        Assert.Contains("starlight.data[zoneId]", module);

        events.StarlightCelebration = EventMode.Off;
        Assert.DoesNotContain("xi.player.onGameIn", SeasonalEvents.Module(events, lazyZones: true)!); // forced off: no decorating
    }
}
