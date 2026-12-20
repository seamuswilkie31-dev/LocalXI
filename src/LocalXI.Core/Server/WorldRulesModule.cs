using System.Globalization;
using LocalXI.Core.Config;

namespace LocalXI.Core.Server;

/// <summary>
/// The world rules that LandSandBoat has no setting for, as LocalXI's own server module (modules/localxi/world_rules.lua,
/// rewritten each time the downloaded server starts).
/// </summary>
public static class WorldRulesModule
{
    public const string ModuleFile = "world_rules.lua";

    /// <summary>Monster respawn times offered, in percent of each monster's own.</summary>
    public static readonly IReadOnlyList<int> RespawnPercents = [100, 75, 50, 25, 10];

    /// <summary>Treasure Hunter levels offered on top of every character's own.</summary>
    public static readonly IReadOnlyList<int> TreasureHunterBonuses = [0, 1, 2, 3, 4];

    // Full Speed Ahead!: retail gives 10 minutes, motivation drops 2 a tick and each feeding gives back 15.
    private const int EasyFsaDuration = 1200;
    private const int EasyFsaDecay = 1;
    private const int EasyFsaFoodBonus = 30;

    /// <summary>The module, or null when every rule it covers is at LandSandBoat's own.</summary>
    public static string? Module(WorldRules rules)
    {
        var guilds = rules.GuildRestock != GuildRestock.Normal;
        var vendors = rules.RegionalVendorsAlwaysOpen;
        var treasureHunter = Math.Clamp(rules.TreasureHunterBonus, 0, 10);
        var fsa = rules.EasyFullSpeedAhead;
        var respawn = Math.Clamp(rules.RespawnPercent, 1, 100);
        var playerHp = Math.Clamp(rules.PlayerHpPercent, 10, 200) - 100;
        var playerMp = Math.Clamp(rules.PlayerMpPercent, 10, 200) - 100;
        if (!guilds && !vendors && treasureHunter == 0 && !fsa && respawn == 100 && playerHp == 0 && playerMp == 0)
        {
            return null;
        }

        var lines = new List<string>
        {
            "-----------------------------------",
            "-- Written by LocalXI each time the server starts; changes here are overwritten.",
            "-- World rules from LocalXI's Settings page (Server > World rules).",
            "-----------------------------------",
            "require('modules/module_utils')",
            "-----------------------------------",
            "",
            "local m = Module:new('localxi_world_rules')",
        };

        if (guilds)
        {
            AddGuildShops(lines, rules.GuildRestock == GuildRestock.NeverRunOut);
        }

        if (vendors)
        {
            AddRegionalVendors(lines);
        }

        if (fsa)
        {
            AddFullSpeedAhead(lines);
        }

        if (respawn != 100)
        {
            AddRespawn(lines, respawn);
        }

        // Always declared, so the module has an override even when only Full Speed Ahead! is changed (a module with
        // none makes LandSandBoat log an error).
        lines.Add("");
        lines.Add($"local treasureHunterBonus = {treasureHunter}");
        lines.Add($"local playerHpBonus = {playerHp}");
        lines.Add($"local playerMpBonus = {playerMp}");
        lines.Add("");
        lines.Add("-- Every character's Treasure Hunter goes up by the bonus, and their maximum HP and MP change by the percentages");
        lines.Add("-- from Settings. A local variable marks the character as done: both last as long as the character's server");
        lines.Add("-- object, so the bonuses are added once whether or not zoning keeps it.");
        lines.Add("m:addOverride('xi.player.onGameIn', function(player, firstLogin, zoning)");
        lines.Add("    super(player, firstLogin, zoning)");
        lines.Add("    if player:getLocalVar('[LocalXI]WorldRules') ~= 0 then");
        lines.Add("        return");
        lines.Add("    end");
        lines.Add("");
        lines.Add("    player:setLocalVar('[LocalXI]WorldRules', 1)");
        lines.Add("    if treasureHunterBonus > 0 then");
        lines.Add("        player:addMod(xi.mod.TREASURE_HUNTER, treasureHunterBonus)");
        lines.Add("    end");
        lines.Add("    if playerHpBonus ~= 0 or playerMpBonus ~= 0 then");
        lines.Add("        player:addMod(xi.mod.HPP, playerHpBonus)");
        lines.Add("        player:addMod(xi.mod.MPP, playerMpBonus)");
        lines.Add("        player:updateHealth()");
        lines.Add("    end");
        lines.Add("end)");

        return string.Join("\n", lines) + "\n";
    }

    /// <summary>
    /// Guild shops (scripts/globals/guild_shops.lua) restock from their data table, xi.data.guildShops: the module
    /// raises each item's restock to fill it in a day, and for "never run out" keeps the shelf at its most and puts it
    /// back after every purchase. The data is changed before any shop rolls its first day.
    /// </summary>
    private static void AddGuildShops(List<string> lines, bool neverRunOut)
    {
        lines.Add("");
        lines.Add($"local neverRunOut = {(neverRunOut ? "true" : "false")}");
        lines.Add("local guildsPatched = false");
        lines.Add("");
        lines.Add("local function patchGuildShops()");
        lines.Add("    if guildsPatched or not xi.data or not xi.data.guildShops then");
        lines.Add("        return");
        lines.Add("    end");
        lines.Add("");
        lines.Add("    guildsPatched = true");
        lines.Add("    for _, shop in pairs(xi.data.guildShops) do");
        lines.Add("        for _, cfg in ipairs(shop.stock or {}) do");
        lines.Add("            if neverRunOut then");
        lines.Add("                cfg.targetStock = cfg.maxStock");
        lines.Add("            end");
        lines.Add("");
        lines.Add("            cfg.initial     = math.max(cfg.initial, cfg.targetStock)");
        lines.Add("            cfg.restockRate = math.max(cfg.restockRate, cfg.targetStock)");
        lines.Add("        end");
        lines.Add("    end");
        lines.Add("end");
        lines.Add("");
        lines.Add("local function refill(npc, result)");
        lines.Add("    if not neverRunOut or type(result) ~= 'table' or (result.tradeCode or 0) <= 0 then");
        lines.Add("        return");
        lines.Add("    end");
        lines.Add("");
        lines.Add("    local name  = npc:getName()");
        lines.Add("    local entry = xi.data.guildShops[name]");
        lines.Add("    local key   = (entry and entry.sharedStock) or name");
        lines.Add("    local shop  = xi.data.guildShops[key]");
        lines.Add("    local state = xi.guildShops.state[key]");
        lines.Add("    if not shop or not state or not state.items[result.itemNo] then");
        lines.Add("        return");
        lines.Add("    end");
        lines.Add("");
        lines.Add("    for _, cfg in ipairs(shop.stock or {}) do");
        lines.Add("        if cfg.id == result.itemNo then");
        lines.Add("            state.items[result.itemNo].stock = cfg.maxStock");
        lines.Add("            result.count = cfg.maxStock");
        lines.Add("        end");
        lines.Add("    end");
        lines.Add("end");
        foreach (var name in new[] { "onTrigger", "onPlayerBuy", "onBuyList", "onPlayerSell", "onSellList", "onGameHour", "onShopClose" })
        {
            lines.Add("");
            lines.Add($"m:addOverride('xi.guildShops.{name}', function(player, npc, ...)");
            lines.Add("    patchGuildShops()");
            lines.Add("    local result = super(player, npc, ...)");
            if (name == "onPlayerBuy")
            {
                lines.Add("    refill(npc, result)");
            }

            lines.Add("    return result");
            lines.Add("end)");
        }
    }

    /// <summary>
    /// Regional vendors (xi.shop.handleRegionalShop) only sell while their own nation holds the region in Conquest.
    /// The module answers that check with the vendor's own nation, worked out from the city it stands in.
    /// </summary>
    private static void AddRegionalVendors(List<string> lines)
    {
        lines.Add("");
        lines.Add("local vendorNation =");
        lines.Add("{");
        foreach (var (zone, nation) in new[]
                 {
                     ("SOUTHERN_SAN_DORIA", "SANDORIA"), ("NORTHERN_SAN_DORIA", "SANDORIA"), ("PORT_SAN_DORIA", "SANDORIA"),
                     ("BASTOK_MINES", "BASTOK"), ("BASTOK_MARKETS", "BASTOK"), ("PORT_BASTOK", "BASTOK"), ("METALWORKS", "BASTOK"),
                     ("WINDURST_WATERS", "WINDURST"), ("WINDURST_WALLS", "WINDURST"), ("PORT_WINDURST", "WINDURST"), ("WINDURST_WOODS", "WINDURST"),
                 })
        {
            lines.Add($"    [xi.zone.{zone}] = xi.nation.{nation},");
        }

        lines.Add("}");
        lines.Add("");
        lines.Add("m:addOverride('xi.shop.handleRegionalShop', function(player, npc)");
        lines.Add("    local nation = vendorNation[npc:getZoneID()]");
        lines.Add("    if nation == nil then");
        lines.Add("        return super(player, npc)");
        lines.Add("    end");
        lines.Add("");
        lines.Add("    -- The shop looks GetRegionOwner up in its own environment when it runs.");
        lines.Add("    local env      = getfenv(super)");
        lines.Add("    local original = env.GetRegionOwner");
        lines.Add("    env.GetRegionOwner = function()");
        lines.Add("        return nation");
        lines.Add("    end");
        lines.Add("");
        lines.Add("    local ok, err = pcall(super, player, npc)");
        lines.Add("    env.GetRegionOwner = original");
        lines.Add("    if not ok then");
        lines.Add("        error(err)");
        lines.Add("    end");
        lines.Add("end)");
    }

    /// <summary>
    /// Full Speed Ahead! (scripts/quests/full_speed_ahead.lua) reads its timing from public values it sets when it
    /// loads. The module sets the easier ones now if that file has loaded, and otherwise swaps them in as it loads.
    /// </summary>
    private static void AddFullSpeedAhead(List<string> lines)
    {
        lines.Add("");
        lines.Add("local easierRide =");
        lines.Add("{");
        lines.Add($"    duration              = {EasyFsaDuration},");
        lines.Add($"    motivation_decay      = {EasyFsaDecay},");
        lines.Add($"    motivation_food_bonus = {EasyFsaFoodBonus},");
        lines.Add("}");
        lines.Add("");
        lines.Add("xi.full_speed_ahead = xi.full_speed_ahead or {}");
        lines.Add("if xi.full_speed_ahead.duration ~= nil then");
        lines.Add("    for key, value in pairs(easierRide) do");
        lines.Add("        xi.full_speed_ahead[key] = value");
        lines.Add("    end");
        lines.Add("else");
        lines.Add("    setmetatable(xi.full_speed_ahead, {");
        lines.Add("        __newindex = function(t, key, value)");
        lines.Add("            if easierRide[key] ~= nil then");
        lines.Add("                value = easierRide[key]");
        lines.Add("            end");
        lines.Add("");
        lines.Add("            rawset(t, key, value)");
        lines.Add("        end,");
        lines.Add("    })");
        lines.Add("end");
    }

    /// <summary>
    /// Respawn times come from the server's zone data (data/zones/*/mobs.yaml). When a monster dies, the module sets
    /// the time before it returns to the percent of its own, remembering the original the first time; a time a
    /// script set since (notorious monsters, events) becomes the new original.
    /// </summary>
    private static void AddRespawn(List<string> lines, int percent)
    {
        lines.Add("");
        lines.Add($"local respawnPercent = {percent.ToString(CultureInfo.InvariantCulture)}");
        lines.Add("local respawnOriginal = {}");
        lines.Add("");
        lines.Add("local function shortened(seconds)");
        lines.Add("    return math.max(1, math.floor(seconds * respawnPercent / 100))");
        lines.Add("end");
        lines.Add("");
        lines.Add("m:addOverride('xi.mob.onMobDeathEx', function(mob, player, isKiller, isWeaponSkillKill)");
        lines.Add("    super(mob, player, isKiller, isWeaponSkillKill)");
        lines.Add("    local id  = mob:getID()");
        lines.Add("    local now = GetMobRespawnTime(id)");
        lines.Add("    local original = respawnOriginal[id]");
        lines.Add("    if original == nil or (now ~= original and now ~= shortened(original)) then");
        lines.Add("        original = now");
        lines.Add("        respawnOriginal[id] = now");
        lines.Add("    end");
        lines.Add("");
        lines.Add("    if original > 0 and now ~= shortened(original) then");
        lines.Add("        mob:setRespawnTime(shortened(original))");
        lines.Add("    end");
        lines.Add("end)");
    }

    public static void WriteModule(string serverDir, WorldRules rules)
    {
        var folder = Path.Combine(serverDir, "modules", LocalXiModule.Folder);
        var file = Path.Combine(folder, ModuleFile);
        if (Module(rules) is not { } module)
        {
            File.Delete(file);
            return;
        }

        Directory.CreateDirectory(folder);
        File.WriteAllText(file, module);
    }
}
