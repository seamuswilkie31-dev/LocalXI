using LocalXI.Core.Config;

namespace LocalXI.Core.Server;

/// <summary>
/// The seasonal events LandSandBoat runs, and how LocalXI switches them on outside their dates or off altogether.
/// Starlight Celebration and the Egg Hunt decide from the date alone (scripts/events), so LocalXI's server module
/// overrides their checks; the Harvest Festival has its own settings (HALLOWEEN_2005, HALLOWEEN_YEAR_ROUND).
/// </summary>
public static class SeasonalEvents
{
    public const string ModuleFile = "seasonal_events.lua";

    public sealed record EventInfo(string Name, string Dates, Func<SeasonalEventSettings, EventMode> Get, Action<SeasonalEventSettings, EventMode> Set);

    public static readonly IReadOnlyList<EventInfo> Events =
    [
        new("Harvest Festival", "October 20 to November 1", s => s.HarvestFestival, (s, m) => s.HarvestFestival = m),
        new("Starlight Celebration", "December", s => s.StarlightCelebration, (s, m) => s.StarlightCelebration = m),
        new("Egg Hunt Egg-stravaganza", "April 6 to 17", s => s.EggHunt, (s, m) => s.EggHunt = m),
    ];

    /// <summary>
    /// XI_MAIN_* settings for the Harvest Festival. LandSandBoat ships it switched off (HALLOWEEN_2005 = 0), so "on its
    /// usual dates" turns the 2005 version on and lets the calendar decide.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Settings(SeasonalEventSettings events) => new Dictionary<string, string>
    {
        ["XI_MAIN_HALLOWEEN_2005"] = events.HarvestFestival == EventMode.Off ? "0" : "1",
        ["XI_MAIN_HALLOWEEN_YEAR_ROUND"] = events.HarvestFestival == EventMode.AlwaysOn ? "1" : "0",
    };

    /// <summary>
    /// The server module that forces Starlight Celebration and the Egg Hunt on or off. Events left on their usual
    /// dates get no override. Each registered event keeps its own copy of its date check, so the module also swaps that
    /// copy before LandSandBoat checks the events (at start-up and every JST midnight).
    /// <para>
    /// With zones loaded on demand, Starlight Celebration only decorates the cities already loaded when the event
    /// starts (none, at start-up), so the module also decorates each city as it loads while the event is on.
    /// </para>
    /// Null when there's nothing to do: a module with no overrides makes LandSandBoat log an error, so there's no
    /// file then.
    /// </summary>
    public static string? Module(SeasonalEventSettings events, bool lazyZones = false)
    {
        var forced = new List<(string Id, string Check, bool On)>();
        if (events.StarlightCelebration != EventMode.UsualDates)
        {
            forced.Add(("StarlightCelebration", "xi.events.starlightCelebration.enabledCheck", events.StarlightCelebration == EventMode.AlwaysOn));
        }

        if (events.EggHunt != EventMode.UsualDates)
        {
            forced.Add(("egg_hunt", "xi.events.eggHunt.enabledCheck", events.EggHunt == EventMode.AlwaysOn));
        }

        var decorateOnLoad = lazyZones && events.StarlightCelebration != EventMode.Off;
        if (forced.Count == 0 && !decorateOnLoad)
        {
            return null;
        }

        var lines = new List<string>
        {
            "-----------------------------------",
            "-- Written by LocalXI each time the server starts; changes here are overwritten.",
            "-- Seasonal events switched on or off from LocalXI's Settings page (Server > Seasonal events).",
            "-----------------------------------",
            "require('modules/module_utils')",
            "-----------------------------------",
            "",
            "local m = Module:new('localxi_seasonal_events')",
            "",
        };

        if (forced.Count > 0)
        {
            lines.Add("local forced =");
            lines.Add("{");
            lines.AddRange(forced.Select(f => $"    ['{f.Id}'] = {(f.On ? "true" : "false")},"));
            lines.Add("}");
            lines.Add("");
            lines.Add("m:addOverride('xi.events.handler.checkSeasonalEvents', function()");
            lines.Add("    for _, event in pairs(xi.events.registeredEvents) do");
            lines.Add("        local on = forced[event.id]");
            lines.Add("        if on ~= nil then");
            lines.Add("            event.enableCheck = function()");
            lines.Add("                return on");
            lines.Add("            end");
            lines.Add("        end");
            lines.Add("    end");
            lines.Add("");
            lines.Add("    super()");
            lines.Add("end)");
            foreach (var (_, check, on) in forced)
            {
                lines.Add("");
                lines.Add($"m:addOverride('{check}', function()");
                lines.Add($"    return {(on ? "true" : "false")}");
                lines.Add("end)");
            }
        }

        if (decorateOnLoad)
        {
            // Zone scripts loaded on demand never get module overrides, so this hooks the player entering a zone
            // (a global script) and decorates each city the first time someone enters it while the event is on. The
            // entities are the ones starlight_celebration.lua's generateEntities makes, listed with the event's own
            // so they disappear when it ends.
            lines.Add("");
            lines.Add("local decorated = {}");
            lines.Add("");
            lines.Add("local function decorate(zone)");
            lines.Add("    local starlight = xi.events.starlightCelebration");
            lines.Add("    local zoneId = zone:getID()");
            lines.Add("    if decorated[zoneId] or not starlight or not starlight.data[zoneId] or not starlight.enabledCheck() then");
            lines.Add("        return");
            lines.Add("    end");
            lines.Add("");
            lines.Add("    -- Already decorated by the event itself (the zone was loaded when it started).");
            lines.Add("    decorated[zoneId] = true");
            lines.Add("    for _, entityId in pairs(starlight.entities) do");
            lines.Add("        local entity = GetNPCByID(entityId)");
            lines.Add("        if entity and entity:getZoneID() == zoneId then");
            lines.Add("            return");
            lines.Add("        end");
            lines.Add("    end");
            lines.Add("");
            lines.Add("    for _, entry in pairs(starlight.data[zoneId]) do");
            lines.Add("        local npc = zone:insertDynamicEntity({");
            lines.Add("            objtype = xi.objType.NPC,");
            lines.Add("            name = '     ',");
            lines.Add("            look = entry[5],");
            lines.Add("            x = entry[2],");
            lines.Add("            y = entry[3],");
            lines.Add("            z = entry[4],");
            lines.Add("            rotation = entry[1],");
            lines.Add("            widescan = 0,");
            lines.Add("            entityFlags = 2075,");
            lines.Add("            namevis = 64,");
            lines.Add("            releaseIdOnDisappear = true,");
            lines.Add("        })");
            lines.Add("        if npc then");
            lines.Add("            table.insert(starlight.entities, npc:getID())");
            lines.Add("        end");
            lines.Add("    end");
            lines.Add("end");
            lines.Add("");
            lines.Add("m:addOverride('xi.player.onGameIn', function(player, firstLogin, zoning)");
            lines.Add("    super(player, firstLogin, zoning)");
            lines.Add("    local zone = player:getZone()");
            lines.Add("    if zone then");
            lines.Add("        decorate(zone)");
            lines.Add("    end");
            lines.Add("end)");
        }

        return string.Join("\n", lines) + "\n";
    }

    public static void WriteModule(string serverDir, SeasonalEventSettings events, bool lazyZones = false)
    {
        var folder = Path.Combine(serverDir, "modules", LocalXiModule.Folder);
        var file = Path.Combine(folder, ModuleFile);
        if (Module(events, lazyZones) is not { } module)
        {
            File.Delete(file);
            return;
        }

        Directory.CreateDirectory(folder);
        File.WriteAllText(file, module);
    }
}
