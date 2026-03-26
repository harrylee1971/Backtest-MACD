using Newtonsoft.Json.Linq;

namespace TSMCBacktest;

public class StockBar
{
    public DateTime Date { get; set; }
    public double Open { get; set; }
    public double High { get; set; }
    public double Low { get; set; }
    public double Close { get; set; }
    public long Volume { get; set; }
}

public class MACDResult
{
    public DateTime Date { get; set; }
    public double Close { get; set; }
    public double EMA12 { get; set; }
    public double EMA26 { get; set; }
    public double MACDLine { get; set; }
    public double Signal { get; set; }
    public double Histogram { get; set; }
}

public class TradeRecord
{
    public DateTime BuyDate  { get; set; }
    public double   BuyPrice { get; set; }
    public int      Shares   { get; set; }   // 買入股數
    public DateTime? SellDate  { get; set; }
    public double?   SellPrice { get; set; }
    // 損益 = (賣出價 - 買入價) × 股數
    public double PnL => SellPrice.HasValue ? (SellPrice.Value - BuyPrice) * Shares : 0;
    public bool IsOpen => !SellDate.HasValue;
}

public static class YahooFinance
{
    private static readonly HttpClient _http = new HttpClient();

    static YahooFinance()
    {
        _http.DefaultRequestHeaders.Add("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
    }

    public static async Task<List<StockBar>> FetchAsync(string symbol, DateTime from, DateTime to)
    {
        long period1 = new DateTimeOffset(from).ToUnixTimeSeconds();
        long period2 = new DateTimeOffset(to).ToUnixTimeSeconds();
        string url = $"https://query1.finance.yahoo.com/v8/finance/chart/{symbol}" +
                     $"?period1={period1}&period2={period2}&interval=1d&events=history";

        var resp = await _http.GetStringAsync(url);
        var json = JObject.Parse(resp);
        var result = json["chart"]!["result"]![0]!;

        var timestamps = result["timestamp"]!.ToObject<long[]>()!;
        var quote = result["indicators"]!["quote"]![0]!;
        var opens   = quote["open"]!.ToObject<double?[]>()!;
        var highs   = quote["high"]!.ToObject<double?[]>()!;
        var lows    = quote["low"]!.ToObject<double?[]>()!;
        var closes  = quote["close"]!.ToObject<double?[]>()!;
        var volumes = quote["volume"]!.ToObject<long?[]>()!;

        var bars = new List<StockBar>();
        for (int i = 0; i < timestamps.Length; i++)
        {
            if (closes[i] == null) continue;
            bars.Add(new StockBar
            {
                Date   = DateTimeOffset.FromUnixTimeSeconds(timestamps[i]).UtcDateTime.Date,
                Open   = opens[i]   ?? 0,
                High   = highs[i]   ?? 0,
                Low    = lows[i]    ?? 0,
                Close  = closes[i]  ?? 0,
                Volume = volumes[i] ?? 0
            });
        }
        return bars.OrderBy(b => b.Date).ToList();
    }
}

public static class MACDCalculator
{
    public static List<MACDResult> Calculate(List<StockBar> bars,
        int fast = 12, int slow = 26, int signal = 9)
    {
        if (bars.Count < slow + signal) return new List<MACDResult>();

        double[] closes = bars.Select(b => b.Close).ToArray();
        double[] ema12  = CalcEMA(closes, fast);
        double[] ema26  = CalcEMA(closes, slow);

        double[] macdLine = new double[closes.Length];
        for (int i = 0; i < closes.Length; i++)
            macdLine[i] = ema12[i] - ema26[i];

        // Signal EMA starts from index (slow-1) where EMA26 is valid
        double[] signalLine = CalcEMAFrom(macdLine, signal, slow - 1);

        var results = new List<MACDResult>();
        for (int i = 0; i < closes.Length; i++)
        {
            results.Add(new MACDResult
            {
                Date      = bars[i].Date,
                Close     = closes[i],
                EMA12     = ema12[i],
                EMA26     = ema26[i],
                MACDLine  = macdLine[i],
                Signal    = signalLine[i],
                Histogram = macdLine[i] - signalLine[i]
            });
        }
        return results;
    }

    private static double[] CalcEMA(double[] data, int period)
    {
        double k = 2.0 / (period + 1);
        double[] ema = new double[data.Length];
        // Seed with SMA
        double sum = 0;
        for (int i = 0; i < period; i++) sum += data[i];
        ema[period - 1] = sum / period;
        for (int i = period; i < data.Length; i++)
            ema[i] = data[i] * k + ema[i - 1] * (1 - k);
        return ema;
    }

    private static double[] CalcEMAFrom(double[] data, int period, int startIdx)
    {
        double k = 2.0 / (period + 1);
        double[] ema = new double[data.Length];
        int seed = startIdx + period - 1;
        if (seed >= data.Length) return ema;

        double sum = 0;
        for (int i = startIdx; i <= seed; i++) sum += data[i];
        ema[seed] = sum / period;

        for (int i = seed + 1; i < data.Length; i++)
            ema[i] = data[i] * k + ema[i - 1] * (1 - k);
        return ema;
    }
}

public static class BacktestEngine
{
    /// <summary>
    /// 策略：
    ///   買入：MACD 上穿 Signal（昨日 MACD &lt;= Signal，今日 MACD &gt; Signal）→ 用資金全買
    ///   賣出：MACD 下穿 Signal（昨日 MACD &gt;= Signal，今日 MACD &lt; Signal）→ 全部賣出
    /// initAmount: 初始投入資金（元）
    /// </summary>
    public static (List<TradeRecord> trades, List<(DateTime date, double equity)> equityCurve)
        Run(List<MACDResult> macd, double initAmount = 10000)
    {
        var    trades    = new List<TradeRecord>();
        var    equity    = new List<(DateTime, double)>();
        double cash      = initAmount;
        int    shares    = 0;
        TradeRecord? openTrade = null;

        // 從 Signal 有效的第一筆開始
        int start = 0;
        for (int i = 0; i < macd.Count; i++)
            if (macd[i].Signal != 0) { start = i + 1; break; }

        for (int i = start; i < macd.Count; i++)
        {
            double macdToday   = macd[i].MACDLine;
            double signalToday = macd[i].Signal;
            double macdYest    = macd[i - 1].MACDLine;
            double signalYest  = macd[i - 1].Signal;

            // 黃金交叉：MACD 從下往上穿越 Signal → 買入
            bool goldenCross = macdYest <= signalYest && macdToday > signalToday;
            // 死亡交叉：MACD 從上往下穿越 Signal → 賣出
            bool deathCross  = macdYest >= signalYest && macdToday < signalToday;

            if (goldenCross && openTrade == null && cash >= macd[i].Close)
            {
                int buyShares = (int)(cash / macd[i].Close);
                if (buyShares < 1) goto RecordEquity;

                openTrade = new TradeRecord
                {
                    BuyDate  = macd[i].Date,
                    BuyPrice = macd[i].Close,
                    Shares   = buyShares
                };
                cash   -= macd[i].Close * buyShares;
                shares += buyShares;
                trades.Add(openTrade);
            }
            else if (deathCross && openTrade != null)
            {
                openTrade.SellDate  = macd[i].Date;
                openTrade.SellPrice = macd[i].Close;
                cash   += macd[i].Close * shares;
                shares  = 0;
                openTrade = null;
            }

            RecordEquity:
            double portfolioValue = cash + shares * macd[i].Close;
            equity.Add((macd[i].Date, portfolioValue));
        }

        return (trades, equity);
    }
}
