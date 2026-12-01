using System;
using System.Globalization;
using System.Threading.Tasks;

namespace BigBlueFish.Windows;

// 招行黄金账户「灵活买卖」: the App quotes its own buy and sell prices (元/克), built mainly from the exchange's Au99.99 (with
// AU(T+D) and international gold) plus the bank's spread. As announced, the spread went from 0 / −3 to +2 / −3 元/克 on 23 March
// 2026 and to a balanced 2.5 元/克 each way from 29 June 2026. The bank publishes no feed for these prices, so they are worked out
// as the exchange price plus two offsets: the announced spread until the owner reads both prices off the App once (「和 App 对齐」),
// then her own. Only Au99.99 is traded in the gold account.
internal static class CompanionGoldBank
{
    internal const string Code = "AU9999";
    internal const double DefaultBuyOffset = 2.5, DefaultSellOffset = -2.5;
    internal const double MaxOffset = 50; // further from the exchange than this is a typo or another product

    internal static bool Applies(string code) => code == Code;

    internal static double At(double exchange, double offset) => Math.Round(exchange + offset, 2);

    // Offsets from the App's prices, read at the same moment as the exchange price. With only one of the two prices the other
    // keeps today's spread (buy − sell). Null when they cannot be right: no price, sell above buy, or too far from the exchange.
    internal static (double Buy, double Sell)? Offsets(double appBuy, double appSell, double exchange, double spread)
    {
        if (!(exchange > 0) || !double.IsFinite(spread) || spread < 0) return null;
        bool buy = appBuy > 0 && double.IsFinite(appBuy), sell = appSell > 0 && double.IsFinite(appSell);
        if (!buy && !sell) return null;
        if (!buy) appBuy = appSell + spread;
        if (!sell) appSell = appBuy - spread;
        if (appSell > appBuy) return null;
        double up = Math.Round(appBuy - exchange, 2), down = Math.Round(appSell - exchange, 2);
        if (Math.Abs(up) > MaxOffset || Math.Abs(down) > MaxOffset) return null;
        return (up, down);
    }

    // Settings from an older version or edited by hand: offsets that cannot be right go back to the announced spread.
    internal static (double Buy, double Sell) Sane(double buy, double sell) =>
        double.IsFinite(buy) && double.IsFinite(sell) && Math.Abs(buy) <= MaxOffset && Math.Abs(sell) <= MaxOffset && sell <= buy
            ? (Math.Round(buy, 2), Math.Round(sell, 2)) : (DefaultBuyOffset, DefaultSellOffset);

    // "+ 2.50", "− 2.50": how a price is made from the exchange price.
    internal static string Signed(double offset) =>
        (offset < 0 ? "− " : "+ ") + Math.Abs(offset).ToString("0.00", CultureInfo.InvariantCulture);
}

public partial class MainWindow
{
    // Prices are shown and alerted on as the App's buy / sell prices (Au99.99 only).
    private bool GoldBankMode => preferences.GoldBankPrice && CompanionGoldBank.Applies(preferences.GoldVariety);

    private bool GoldBankAligned => preferences.GoldBankAligned.Length > 0;

    // The exchange price the App follows now: the live price while the exchange trades; while it is shut the App keeps quoting
    // on international gold, so the indicative price (last trade moved by gold abroad and the yuan) when there is one.
    private double GoldBankBase(GoldQuote quote) => GoldIndicativeNow() is { } indicative ? indicative.Price : quote.Price;

    private double GoldBankBuy(double exchange) => CompanionGoldBank.At(exchange, preferences.GoldBankBuyOffset);
    private double GoldBankSell(double exchange) => CompanionGoldBank.At(exchange, preferences.GoldBankSellOffset);
    // Halfway between: the bank's own reference price (the other alert levels are watched on it).
    private double GoldBankMid(double exchange) => CompanionGoldBank.At(exchange, (preferences.GoldBankBuyOffset + preferences.GoldBankSellOffset) / 2);

    // The spread for the break-even card: the owner's own figure, else the gold account's.
    private double GoldEffectiveSpread => preferences.GoldSpread > 0 ? preferences.GoldSpread
        : GoldBankMode ? Math.Round(preferences.GoldBankBuyOffset - preferences.GoldBankSellOffset, 2) : 0;

    // "买入 = 金交所价 + 2.50、卖出 = 金交所价 − 2.50（12 月 1 日 10:05 和招行 App 对齐）"
    private string GoldBankRule()
    {
        string rule = $"买入 = 金交所 Au99.99 {CompanionGoldBank.Signed(preferences.GoldBankBuyOffset)}、卖出 = 金交所 Au99.99 {CompanionGoldBank.Signed(preferences.GoldBankSellOffset)}";
        if (!GoldBankAligned) return rule + "（按招行公布的点差估算，还没和招行 App 对齐）";
        return DateTime.TryParseExact(preferences.GoldBankAligned, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
            ? rule + $"（{at.Month} 月 {at.Day} 日 {at:HH:mm} 和招行 App 对齐）" : rule + "（和招行 App 对齐过）";
    }

    // One line for the summaries: "招行灵活买卖：买入 1018.08、卖出 1013.08 元/克".
    private string GoldBankLine(GoldQuote quote)
    {
        double exchange = GoldBankBase(quote);
        string shut = GoldIndicativeNow() != null ? "（休市折算）" : "";
        return $"招行灵活买卖{shut}：买入 {GoldBankBuy(exchange):0.00}、卖出 {GoldBankSell(exchange):0.00} {quote.Unit}"
            + (GoldBankAligned ? "" : "（按招行公布的点差估算，在设置里和 App 对齐一次更准）");
    }

    // 「和 App 对齐」: the owner typed the buy / sell prices the App shows now. A fresh exchange price is fetched first, and while the
    // exchange is shut the indicative price is used, as the App goes on quoting.
    private async Task<string> AlignGoldBank(double appBuy, double appSell)
    {
        if (!CompanionGoldBank.Applies(preferences.GoldVariety)) return "招行黄金账户只做 Au99.99：先把品种选成 Au99.99 再对齐。";
        if (!(appBuy > 0) && !(appSell > 0)) return "先把招行 App「灵活买卖」里看到的买入价、卖出价填进来（填一个也行）。";
        if (!goldOffline && !goldFetching) await FetchGold(false);
        for (int i = 0; i < 100 && goldFetching; i++) await Task.Delay(100);
        if (goldQuote is not { } quote || quote.Code != CompanionGoldBank.Code) return "还没拿到 Au99.99 的价格，过一会儿再试。";
        bool shut = !CompanionGoldFeed.MarketOpen(DateTime.Now) || GoldStalled;
        if (shut)
        {
            MaybeRefreshGoldIndicative();
            if (goldIndicativeTask is { IsCompleted: false } running) await Task.WhenAny(running, Task.Delay(3000));
        }
        double exchange = GoldBankBase(quote);
        double spread = Math.Max(0, preferences.GoldBankBuyOffset - preferences.GoldBankSellOffset);
        if (CompanionGoldBank.Offsets(appBuy, appSell, exchange, spread) is not { } offsets)
            return $"这两个价格和 Au99.99 现在的 {exchange:0.00} 对不上：买入价不能低于卖出价，和金交所价也不会差 {CompanionGoldBank.MaxOffset:0} 元以上。看看是不是填错了？";
        preferences.GoldBankBuyOffset = offsets.Buy;
        preferences.GoldBankSellOffset = offsets.Sell;
        preferences.GoldBankAligned = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        preferences.GoldSpread = Math.Round(offsets.Buy - offsets.Sell, 2); // the break-even card uses the same spread
        preferences.GoldBankPrice = true;
        goldHighArmed = goldLowArmed = true;
        goldLevelState.Clear();
        SaveCompanion();
        NotifyGoldViews();
        string basis = GoldIndicativeNow() != null ? $"休市，按折算价 {exchange:0.00}" : $"当时 Au99.99 {exchange:0.00}";
        return $"对齐好了：买入 = 金交所价 {CompanionGoldBank.Signed(offsets.Buy)}，卖出 = 金交所价 {CompanionGoldBank.Signed(offsets.Sell)}（{basis}）。"
            + "以后显示和提醒都按招行的买入价 / 卖出价算；招行调整点差时再对一次就好。";
    }
}
