using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LocalXI.Core.Config;
using LocalXI.Core.Server;

namespace LocalXI.App.ViewModels;

public sealed partial class AuctionCategoryRow(AuctionBotCategories group, string name, bool enabled) : ObservableObject
{
    public AuctionBotCategories Group { get; } = group;
    public string Name { get; } = name;

    [ObservableProperty]
    private bool _enabled = enabled;
}

/// <summary>The AH Bot page: LocalXI's own auction house bot, which stocks the auction house and buys what players sell.</summary>
public sealed partial class AuctionBotViewModel(MainViewModel main) : PageViewModel(main)
{
    public ObservableCollection<AuctionCategoryRow> Categories { get; } = [];

    public IReadOnlyList<NumberOption> PricePercents { get; } =
        AuctionHouseBot.PricePercents.Select(p => new NumberOption(p, p == 100 ? "Normal (100%)" : $"{p}%")).ToList();

    public IReadOnlyList<NumberOption> StockCounts { get; } =
        AuctionHouseBot.StockCounts.Select(n => new NumberOption(n, n == 1 ? "1 of each" : $"{n} of each")).ToList();

    public IReadOnlyList<NumberOption> BuyDelays { get; } =
        AuctionHouseBot.BuyDelays.Select(m => new NumberOption(m, m switch
        {
            0 => "Right away",
            < 60 => $"After {m} minutes",
            60 => "After an hour",
            1440 => "After a day",
            _ => $"After {m / 60} hours",
        })).ToList();

    public IReadOnlyList<NumberOption> Intervals { get; } =
        AuctionHouseBot.Intervals.Select(m => new NumberOption(m, m == 1 ? "Every minute" : $"Every {m} minutes")).ToList();

    [ObservableProperty]
    private bool _enabled;

    [ObservableProperty]
    private bool _sellItems;

    [ObservableProperty]
    private bool _buyFromPlayers;

    [ObservableProperty]
    private NumberOption? _selectedPrice;

    [ObservableProperty]
    private NumberOption? _selectedStock;

    [ObservableProperty]
    private NumberOption? _selectedBuyDelay;

    [ObservableProperty]
    private NumberOption? _selectedInterval;

    [ObservableProperty]
    private string _status = "";

    public bool RunsLocalServer => Launcher.Config.RunsLocalServer;

    public override void OnShown()
    {
        var settings = Launcher.Config.Server.AuctionBot;
        Enabled = settings.Enabled;
        SellItems = settings.SellItems;
        BuyFromPlayers = settings.BuyFromPlayers;
        SelectedPrice = PricePercents.FirstOrDefault(o => o.Value == settings.PricePercent) ?? PricePercents[3];
        SelectedStock = StockCounts.FirstOrDefault(o => o.Value == settings.StockPerItem) ?? StockCounts[1];
        SelectedBuyDelay = BuyDelays.FirstOrDefault(o => o.Value == settings.BuyAfterMinutes) ?? BuyDelays[2];
        SelectedInterval = Intervals.FirstOrDefault(o => o.Value == settings.IntervalMinutes) ?? Intervals[1];

        Categories.Clear();
        foreach (var (group, name, _) in AuctionHouseBot.Groups)
        {
            Categories.Add(new AuctionCategoryRow(group, name, settings.Categories.HasFlag(group)));
        }

        OnPropertyChanged(nameof(RunsLocalServer));
        _ = RefreshStatusAsync();
    }

    private async Task RefreshStatusAsync()
    {
        if (!RunsLocalServer)
        {
            Status = "The auction house bot runs on your own server, so it's off while you're joining a friend's.";
            return;
        }

        if (!Launcher.Server.IsRunning)
        {
            Status = Enabled ? "On: it starts its rounds when the server starts." : "Off.";
            return;
        }

        try
        {
            var count = await AuctionHouseBot.ListingCountAsync(Launcher.Database);
            Status = Launcher.AuctionBotRunning
                ? $"Running: {count:N0} items on sale from the bot right now."
                : "Off" + (count > 0 ? $" ({count:N0} of its listings are still being taken down)." : ".");
        }
        catch (Exception e)
        {
            Status = "Couldn't read the auction house: " + e.Message;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var settings = Launcher.Config.Server.AuctionBot;
        settings.Enabled = Enabled;
        settings.SellItems = SellItems;
        settings.BuyFromPlayers = BuyFromPlayers;
        settings.PricePercent = SelectedPrice?.Value ?? 100;
        settings.StockPerItem = SelectedStock?.Value ?? 2;
        settings.BuyAfterMinutes = SelectedBuyDelay?.Value ?? 15;
        settings.IntervalMinutes = SelectedInterval?.Value ?? 5;
        settings.Categories = Categories.Where(c => c.Enabled).Aggregate(AuctionBotCategories.None, (all, c) => all | c.Group);
        Launcher.SaveConfig();

        // Applies straight away when the server is up: the bot restarts with the new settings (or takes its listings down).
        Launcher.RestartAuctionBot();
        Main.Status = Enabled ? "Auction house bot saved." : "Auction house bot turned off.";
        await Task.Delay(500);
        await RefreshStatusAsync();
    }
}
