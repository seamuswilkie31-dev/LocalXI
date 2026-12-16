using System.Globalization;
using LocalXI.Core.Config;
using LocalXI.Core.Database;

namespace LocalXI.Core.Server;

/// <summary>Groups of auction house categories the bot can stock (item_basic.aH).</summary>
[Flags]
public enum AuctionBotCategories
{
    None = 0,
    Weapons = 1,
    Armor = 2,
    Scrolls = 4,
    Medicines = 8,
    Crystals = 16,
    Materials = 32,
    Food = 64,
    Furnishings = 128,
    Others = 256,
    All = Weapons | Armor | Scrolls | Medicines | Crystals | Materials | Food | Furnishings | Others,
}

/// <summary>
/// LandSandBoat has no auction house bot, so LocalXI runs its own while the server is up, working straight on the
/// auction house table. It keeps items listed (as seller 0, "AHBot") and, if asked, buys what players list; the
/// server's own auction_house_buy trigger then pays the player through their delivery box, as on retail.
/// </summary>
public static class AuctionHouseBot
{
    public const string SellerName = "AHBot";

    /// <summary>How the bot prices an item: retail AH prices are usually several times what an NPC pays.</summary>
    private const int NpcPriceFactor = 4;

    /// <summary>The price of an item no NPC buys (rare or special ones).</summary>
    private const int NoNpcPrice = 1000;

    public static readonly IReadOnlyList<int> PricePercents = [25, 50, 75, 100, 150, 200, 300];
    public static readonly IReadOnlyList<int> StockCounts = [1, 2, 3, 5, 10];
    public static readonly IReadOnlyList<int> BuyDelays = [0, 5, 15, 60, 240, 1440];
    public static readonly IReadOnlyList<int> Intervals = [1, 5, 15, 30, 60];

    public static readonly IReadOnlyList<(AuctionBotCategories Group, string Name, int[] Categories)> Groups =
    [
        (AuctionBotCategories.Weapons, "Weapons, ammunition and grips", [.. Enumerable.Range(1, 15), 47, 48, 62]),
        (AuctionBotCategories.Armor, "Armor and accessories", [.. Enumerable.Range(16, 11)]),
        (AuctionBotCategories.Scrolls, "Scrolls (spells, songs, ninjutsu)", [28, 29, 30, 31, 32, 45, 60]),
        (AuctionBotCategories.Medicines, "Medicines", [33]),
        (AuctionBotCategories.Crystals, "Crystals", [35]),
        (AuctionBotCategories.Materials, "Crafting materials", [38, 39, 40, 41, 42, 43, 44, 63]),
        (AuctionBotCategories.Food, "Food and ingredients", [.. Enumerable.Range(51, 9)]),
        (AuctionBotCategories.Furnishings, "Furnishings", [34]),
        (AuctionBotCategories.Others, "Others (ninja tools, cards, beast-made...)", [36, 37, 46, 49, 50, 61, 64, 65]),
    ];

    // Never listed: items the auction house refuses, exclusive ones and GM items.
    private const int Excluded = 64 | 16384 | 2;

    /// <summary>The AH categories (item_basic.aH) in the chosen groups.</summary>
    public static IReadOnlyList<int> CategoriesOf(AuctionBotCategories groups) =>
        Groups.Where(g => groups.HasFlag(g.Group)).SelectMany(g => g.Categories).Distinct().Order().ToList();

    /// <summary>The bot's price for one item or a full stack, in SQL over item_basic aliased as i.</summary>
    private static string PriceSql(int percent, bool stack) =>
        $"GREATEST(1, CAST((IF(i.BaseSell > 0, i.BaseSell * {NpcPriceFactor}, {NoNpcPrice}) * {percent} / 100)" +
        (stack ? " * i.stackSize * 9 / 10" : "") + " AS UNSIGNED))";

    /// <summary>One round: keep the shelves stocked, keep the bot's listings from expiring, buy from players.</summary>
    public static async Task<(int Listed, int Bought)> RunOnceAsync(GameDatabase database, AuctionBotSettings settings, CancellationToken cancellationToken = default)
    {
        var listed = 0;
        var bought = 0;
        var categories = CategoriesOf(settings.Categories);
        var price = Math.Clamp(settings.PricePercent, 1, 10000);

        // The server sends unsold listings back to their seller after a while; the bot's own are kept fresh instead.
        await database.ExecuteAsync(
            $"UPDATE auction_house SET date = UNIX_TIMESTAMP() WHERE seller = 0 AND seller_name = '{SellerName}' AND buyer_name IS NULL",
            cancellationToken: cancellationToken);

        if (settings.SellItems && categories.Count > 0)
        {
            var stock = Math.Clamp(settings.StockPerItem, 1, 20);
            var numbers = string.Join(" UNION ALL ", Enumerable.Range(1, stock).Select(n => $"SELECT {n} AS n"));
            var inCategories = string.Join(",", categories);

            // Singles, and full stacks of items that stack; topped up to the chosen count of each.
            foreach (var stack in new[] { false, true })
            {
                var stackFlag = stack ? 1 : 0;
                listed += await database.ExecuteAsync(
                    "INSERT INTO auction_house (itemid, stack, seller, seller_name, date, price) " +
                    $"SELECT i.itemid, {stackFlag}, 0, '{SellerName}', UNIX_TIMESTAMP(), {PriceSql(price, stack)} " +
                    "FROM item_basic i " +
                    $"JOIN ({numbers}) want " +
                    "LEFT JOIN (SELECT itemid, COUNT(*) AS c FROM auction_house " +
                    $"  WHERE seller = 0 AND seller_name = '{SellerName}' AND buyer_name IS NULL AND stack = {stackFlag} GROUP BY itemid) have " +
                    "  ON have.itemid = i.itemid " +
                    $"WHERE i.aH IN ({inCategories}) AND (i.flags & {Excluded}) = 0 " +
                    (stack ? "AND i.stackSize > 1 " : "") +
                    "AND want.n > IFNULL(have.c, 0)",
                    cancellationToken: cancellationToken);
            }
        }

        if (settings.BuyFromPlayers)
        {
            // Anything a player lists at or under the bot's own price for it sells once it has waited long enough.
            var wait = Math.Max(0, settings.BuyAfterMinutes) * 60;
            bought = await database.ExecuteAsync(
                "UPDATE auction_house a JOIN item_basic i ON i.itemid = a.itemid " +
                $"SET a.buyer = 0, a.buyer_name = '{SellerName}', a.sale = a.price, a.sell_date = UNIX_TIMESTAMP() " +
                $"WHERE a.seller <> 0 AND a.buyer_name IS NULL AND a.date <= UNIX_TIMESTAMP() - {wait.ToString(CultureInfo.InvariantCulture)} " +
                $"AND a.price <= IF(a.stack = 1, {PriceSql(price, true)}, {PriceSql(price, false)})",
                cancellationToken: cancellationToken);
        }

        return (listed, bought);
    }

    /// <summary>Takes the bot's unsold listings off the auction house (its past sales stay in the price history).</summary>
    public static Task<int> RemoveListingsAsync(GameDatabase database, CancellationToken cancellationToken = default) =>
        database.ExecuteAsync(
            $"DELETE FROM auction_house WHERE seller = 0 AND seller_name = '{SellerName}' AND buyer_name IS NULL",
            cancellationToken: cancellationToken);

    /// <summary>How many items the bot has on sale now.</summary>
    public static async Task<long> ListingCountAsync(GameDatabase database, CancellationToken cancellationToken = default) =>
        Convert.ToInt64(await database.ScalarAsync(
            $"SELECT COUNT(*) FROM auction_house WHERE seller = 0 AND seller_name = '{SellerName}' AND buyer_name IS NULL",
            cancellationToken: cancellationToken));
}
