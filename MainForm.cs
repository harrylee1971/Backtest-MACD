using System.Drawing.Drawing2D;
using System.Reflection;
using System.Text.RegularExpressions;
using WFLabel       = System.Windows.Forms.Label;
using WFOrientation = System.Windows.Forms.Orientation;

namespace TSMCBacktest;

public class MainForm : Form
{
    private static void Log(string msg) => Program.WriteLog(msg);

    // ── Controls ──────────────────────────────────────────────────────────────
    private TextBox        txtSymbol  = null!;
    private TextBox        txtAmount  = null!;
    private DateTimePicker dtFrom     = null!;
    private DateTimePicker dtTo       = null!;
    private Button         btnLoad    = null!;
    private WFLabel        lblStatus  = null!;
    private WFLabel        lblSummary = null!;
    private DataGridView   dgvTrades  = null!;
    private Panel          pnlPrice   = null!;
    private Panel          pnlMACD    = null!;
    private Panel          pnlEquity  = null!;

    // ── Data ──────────────────────────────────────────────────────────────────
    private List<MACDResult>  _macd   = new();
    private List<TradeRecord> _trades = new();
    private List<(DateTime date, double equity)> _equity = new();

    // ── Crosshair state ───────────────────────────────────────────────────────
    private int   _hoverIdx   = -1;   // index into _macd nearest to mouse
    private Panel _activePanel = null!;

    // ══════════════════════════════════════════════════════════════════════════
    public MainForm()
    {
        Log("=== MainForm() 開始 ===");
        try
        {
            Text            = "股票 MACD 回測系統";
            Size            = new Size(1400, 900);
            MinimumSize     = new Size(1100, 750);
            BackColor       = Color.FromArgb(18, 18, 28);
            ForeColor       = Color.White;
            Font            = new Font("Microsoft JhengHei UI", 9f);
            StartPosition   = FormStartPosition.CenterScreen;
            WindowState     = FormWindowState.Maximized;   // 預設全螢幕
            Log("屬性設定完成");
            BuildUI();
            Log("BuildUI 完成");
        }
        catch (Exception ex)
        {
            Log($"FATAL MainForm(): {ex}");
            MessageBox.Show($"初始化失敗：{ex.Message}\n\n{ex.StackTrace}",
                "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            throw;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  UI Construction
    // ══════════════════════════════════════════════════════════════════════════
    private void BuildUI()
    {
        // ── Toolbar ──────────────────────────────────────────────────────────
        Log("BuildUI [1] toolbar");
        var toolbar = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Color.FromArgb(30, 30, 48) };

        txtSymbol = new TextBox
        {
            Text        = "2330.TW", Width = 90,
            BackColor   = Color.FromArgb(40, 40, 60), ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Font        = new Font("Consolas", 10f, FontStyle.Bold)
        };
        txtSymbol.KeyPress += (s, e) => { if (e.KeyChar == (char)13) btnLoad.PerformClick(); };

        txtAmount = new TextBox
        {
            Text        = "10000", Width = 80,
            BackColor   = Color.FromArgb(40, 40, 60), ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Font        = new Font("Consolas", 10f)
        };

        dtFrom  = new DateTimePicker { Value = DateTime.Today.AddYears(-2), Format = DateTimePickerFormat.Short, Width = 110 };
        dtTo    = new DateTimePicker { Value = DateTime.Today,              Format = DateTimePickerFormat.Short, Width = 110 };

        btnLoad = new Button
        {
            Text      = "載入 & 回測", Width = 120, Height = 32,
            BackColor = Color.FromArgb(0, 160, 120), ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font      = new Font("Microsoft JhengHei UI", 9f, FontStyle.Bold)
        };
        btnLoad.FlatAppearance.BorderSize = 0;
        btnLoad.Click += BtnLoad_Click;

        lblStatus = new WFLabel
        {
            Text      = "請輸入股票代號後按「載入 & 回測」",
            AutoSize  = true, ForeColor = Color.Silver, BackColor = Color.Transparent
        };

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false
        };
        void A(Control c) { c.Margin = new Padding(6, 10, 0, 0); flow.Controls.Add(c); }
        A(Lbl("代號：")); A(txtSymbol);
        A(Lbl("投入：")); A(txtAmount); A(Lbl("元"));
        A(Lbl("起始：")); A(dtFrom);
        A(Lbl("結束：")); A(dtTo);
        A(btnLoad); A(lblStatus);
        toolbar.Controls.Add(flow);
        Log("BuildUI [1] OK");

        // ── Splits ───────────────────────────────────────────────────────────
        Log("BuildUI [2] splits");
        var mainSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = WFOrientation.Vertical,   Panel1MinSize = 100, Panel2MinSize = 100 };
        var cs1       = new SplitContainer { Dock = DockStyle.Fill, Orientation = WFOrientation.Horizontal, Panel1MinSize = 60,  Panel2MinSize = 60  };
        var cs2       = new SplitContainer { Dock = DockStyle.Fill, Orientation = WFOrientation.Horizontal, Panel1MinSize = 60,  Panel2MinSize = 60  };
        Log("BuildUI [2] OK");

        // ── Chart panels ─────────────────────────────────────────────────────
        Log("BuildUI [3] chart panels");
        pnlPrice  = MakeChartPanel();
        pnlMACD   = MakeChartPanel();
        pnlEquity = MakeChartPanel();

        pnlPrice.Paint  += (s, e) => DrawPrice (e.Graphics, pnlPrice.ClientRectangle);
        pnlMACD.Paint   += (s, e) => DrawMACD  (e.Graphics, pnlMACD.ClientRectangle);
        pnlEquity.Paint += (s, e) => DrawEquity(e.Graphics, pnlEquity.ClientRectangle);

        // Mouse events for crosshair
        AttachMouseEvents(pnlPrice);
        AttachMouseEvents(pnlMACD);
        AttachMouseEvents(pnlEquity);

        // SplitterMoved → redraw
        mainSplit.SplitterMoved += (s, e) => InvalidateAll();
        cs1.SplitterMoved       += (s, e) => InvalidateAll();
        cs2.SplitterMoved       += (s, e) => InvalidateAll();

        cs1.Panel1.Controls.Add(pnlPrice);
        cs2.Panel1.Controls.Add(pnlMACD);
        cs2.Panel2.Controls.Add(pnlEquity);
        cs1.Panel2.Controls.Add(cs2);
        mainSplit.Panel1.Controls.Add(cs1);
        Log("BuildUI [3] OK");

        // ── Right panel ───────────────────────────────────────────────────────
        Log("BuildUI [4] right");
        var right = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(22, 22, 35) };

        lblSummary = new WFLabel
        {
            Dock      = DockStyle.Top, Height = 155,
            Font      = new Font("Consolas", 9f), ForeColor = Color.White,
            BackColor = Color.FromArgb(28, 28, 44), Padding = new Padding(10),
            Text      = "回測摘要將顯示於此"
        };

        var hdr = new WFLabel
        {
            Text = "  交易明細", Dock = DockStyle.Top, Height = 24,
            ForeColor = Color.LightCyan, BackColor = Color.FromArgb(38, 38, 58)
        };

        dgvTrades = new DataGridView
        {
            Dock = DockStyle.Fill, BackgroundColor = Color.FromArgb(22, 22, 35),
            GridColor = Color.FromArgb(45, 45, 65), RowHeadersVisible = false,
            AllowUserToAddRows = false, ReadOnly = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BorderStyle = BorderStyle.None, EnableHeadersVisualStyles = false
        };
        dgvTrades.DefaultCellStyle.BackColor           = Color.FromArgb(22, 22, 35);
        dgvTrades.DefaultCellStyle.ForeColor           = Color.White;
        dgvTrades.DefaultCellStyle.SelectionBackColor  = Color.FromArgb(0, 100, 80);
        dgvTrades.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(38, 38, 58);
        dgvTrades.ColumnHeadersDefaultCellStyle.ForeColor = Color.LightCyan;
        dgvTrades.ColumnHeadersDefaultCellStyle.Font =
            new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold);
        dgvTrades.Columns.Add("BuyDate",   "買入日期");
        dgvTrades.Columns.Add("BuyPrice",  "買入價");
        dgvTrades.Columns.Add("Shares",    "股數");
        dgvTrades.Columns.Add("SellDate",  "賣出日期");
        dgvTrades.Columns.Add("SellPrice", "賣出價");
        dgvTrades.Columns.Add("PnL",       "損益(元)");

        right.Controls.Add(dgvTrades);
        right.Controls.Add(hdr);
        right.Controls.Add(lblSummary);
        mainSplit.Panel2.Controls.Add(right);
        Log("BuildUI [4] OK");

        Log("BuildUI [5] 加入 Form.Controls");
        Controls.Add(mainSplit);
        Controls.Add(toolbar);
        Log("BuildUI [5] 完成");
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Mouse crosshair
    // ══════════════════════════════════════════════════════════════════════════
    private void AttachMouseEvents(Panel pnl)
    {
        pnl.MouseMove  += Panel_MouseMove;
        pnl.MouseLeave += Panel_MouseLeave;
        pnl.MouseClick += Panel_MouseClick;
    }

    private void Panel_MouseMove(object? sender, MouseEventArgs e)
    {
        if (_macd.Count < 2) return;
        _activePanel = (Panel)sender!;
        var area = GetChartArea(_activePanel.ClientRectangle);

        // 只要在 panel 內就計算最近的 X 索引（不限定必須在 area 內）
        int n   = _macd.Count;
        int idx = (int)Math.Round((e.X - area.Left) / (double)area.Width * (n - 1));
        idx = Math.Clamp(idx, 0, n - 1);
        if (idx != _hoverIdx) { _hoverIdx = idx; InvalidateAll(); }
    }

    private void Panel_MouseLeave(object? sender, EventArgs e)
    {
        _hoverIdx = -1;
        InvalidateAll();
    }

    private void Panel_MouseClick(object? sender, MouseEventArgs e)
    {
        // Click → highlight corresponding trade row in grid
        if (_hoverIdx < 0 || _hoverIdx >= _macd.Count) return;
        var date = _macd[_hoverIdx].Date;
        for (int r = 0; r < dgvTrades.Rows.Count; r++)
        {
            var buyCell  = dgvTrades.Rows[r].Cells["BuyDate"].Value?.ToString() ?? "";
            var sellCell = dgvTrades.Rows[r].Cells["SellDate"].Value?.ToString() ?? "";
            if (buyCell == date.ToString("yyyy/MM/dd") || sellCell == date.ToString("yyyy/MM/dd"))
            {
                dgvTrades.ClearSelection();
                dgvTrades.Rows[r].Selected = true;
                dgvTrades.FirstDisplayedScrollingRowIndex = r;
                break;
            }
        }
    }

    private void InvalidateAll()
    {
        pnlPrice?.Invalidate();
        pnlMACD?.Invalidate();
        pnlEquity?.Invalidate();
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Load & Backtest
    // ══════════════════════════════════════════════════════════════════════════
    private async void BtnLoad_Click(object? sender, EventArgs e)
    {
        btnLoad.Enabled = false;
        SetStatus("下載中...", Color.Yellow);
        Log("BtnLoad 開始");
        try
        {
            var from = dtFrom.Value.Date;
            var to   = dtTo.Value.Date;
            if (from >= to) { ShowError("起始日期需早於結束日期"); return; }

            string symbol = txtSymbol.Text.Trim().ToUpper();
            if (string.IsNullOrEmpty(symbol)) { ShowError("請輸入股票代號"); return; }
            if (!double.TryParse(txtAmount.Text.Trim(), out double initAmount) || initAmount <= 0)
                { ShowError("請輸入有效的投入金額"); return; }

            // 台股純數字自動補 .TW
            if (Regex.IsMatch(symbol, @"^\d{4,5}$")) symbol += ".TW";

            SetStatus($"下載 {symbol} 資料中...", Color.Yellow);
            var bars = await YahooFinance.FetchAsync(symbol, from.AddDays(-60), to);
            Log($"下載 {bars.Count} 筆");
            if (bars.Count < 40)
                { ShowError($"資料不足（{symbol} 共 {bars.Count} 筆），請確認代號或延長時間範圍"); return; }

            SetStatus("計算 MACD...", Color.Yellow);
            var allMacd = MACDCalculator.Calculate(bars);
            _macd = allMacd.Where(m => m.Date >= from && m.Date <= to).ToList();

            SetStatus("回測中...", Color.Yellow);
            var (trades, equityCurve) = BacktestEngine.Run(allMacd, initAmount);
            _trades = trades.Where(t => t.BuyDate >= from).ToList();
            _equity = equityCurve.Where(ec => ec.date >= from).ToList();
            Log($"回測完成 {_trades.Count} 筆");

            Text = $"股票 MACD 回測系統 — {symbol}";
            SetStatus(
                $"完成！{symbol}  {bars.Count} 個交易日，{_trades.Count} 筆交易  投入：{initAmount:N0} 元",
                Color.LimeGreen);

            _hoverIdx = -1;
            InvalidateAll();
            ShowTrades();
            ShowSummary();
        }
        catch (Exception ex) { Log($"BtnLoad EXCEPTION: {ex}"); ShowError(ex.Message); }
        finally { btnLoad.Enabled = true; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Chart Drawing
    // ══════════════════════════════════════════════════════════════════════════
    private static Rectangle GetChartArea(Rectangle r)
        => new Rectangle(r.X + 60, r.Y + 28, r.Width - 75, r.Height - 50);

    private void DrawPrice(Graphics g, Rectangle r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(18, 18, 28));
        if (_macd.Count < 2) { DrawPlaceholder(g, r, "收盤價"); return; }

        var area = GetChartArea(r);
        int n    = _macd.Count;
        double minV = _macd.Min(m => m.Close) * 0.99;
        double maxV = _macd.Max(m => m.Close) * 1.01;

        string title = Text.Replace("股票 MACD 回測系統 — ", "").Replace("股票 MACD 回測系統", "TSMC") + " 收盤價";
        DrawGrid(g, area, title, minV, maxV, _macd.Select(m => m.Date).ToList());

        // Price line
        var pts = Enumerable.Range(0, n).Select(i => ToPoint(area, i, n, _macd[i].Close, minV, maxV)).ToArray();
        using var pen = new Pen(Color.FromArgb(0, 220, 170), 1.5f);
        g.DrawLines(pen, pts);

        // Buy / Sell markers
        foreach (var t in _trades)
        {
            int bi = _macd.FindIndex(m => m.Date == t.BuyDate);
            if (bi >= 0) DrawTriangle(g, ToPoint(area, bi, n, t.BuyPrice, minV, maxV), true, Color.LimeGreen);
            if (t.SellDate.HasValue)
            {
                int si = _macd.FindIndex(m => m.Date == t.SellDate.Value);
                if (si >= 0) DrawTriangle(g, ToPoint(area, si, n, t.SellPrice!.Value, minV, maxV), false, Color.OrangeRed);
            }
        }

        // Crosshair
        if (_hoverIdx >= 0 && _hoverIdx < n)
        {
            DrawCrosshair(g, area, _hoverIdx, n, _macd[_hoverIdx].Close, minV, maxV);
            var m = _macd[_hoverIdx];
            string tip = $"{m.Date:yyyy/MM/dd}  收盤：{m.Close:F2}";
            DrawTooltip(g, area, _hoverIdx, n, tip);
        }
    }

    private void DrawMACD(Graphics g, Rectangle r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(18, 18, 28));
        if (_macd.Count < 2) { DrawPlaceholder(g, r, "MACD (12,26,9)"); return; }

        var area = GetChartArea(r);
        int n    = _macd.Count;
        double minV = Math.Min(_macd.Min(m => m.Histogram), _macd.Min(m => m.MACDLine));
        double maxV = Math.Max(_macd.Max(m => m.Histogram), _macd.Max(m => m.MACDLine));
        double pad = (maxV - minV) * 0.1; minV -= pad; maxV += pad;

        DrawGrid(g, area, "MACD (12,26,9)", minV, maxV, _macd.Select(m => m.Date).ToList());

        // Zero line
        float zy = (float)MapY(area, 0, minV, maxV);
        using var zeroPen = new Pen(Color.FromArgb(80, 80, 100), 1f) { DashStyle = DashStyle.Dash };
        g.DrawLine(zeroPen, area.Left, zy, area.Right, zy);

        // Histogram
        float barW = Math.Max(1f, (float)area.Width / n - 1f);
        for (int i = 0; i < n; i++)
        {
            float x   = (float)MapX(area, i, n);
            float y1  = (float)MapY(area, _macd[i].Histogram, minV, maxV);
            float top = Math.Min(zy, y1);
            float h   = Math.Max(1f, Math.Abs(y1 - zy));
            var col = _macd[i].Histogram >= 0 ? Color.FromArgb(0, 180, 100) : Color.FromArgb(220, 60, 80);
            using var br = new SolidBrush(col);
            g.FillRectangle(br, x - barW / 2, top, barW, h);
        }

        // MACD & Signal lines
        var macdPts = Enumerable.Range(0, n).Select(i => ToPoint(area, i, n, _macd[i].MACDLine, minV, maxV)).ToArray();
        using var mp = new Pen(Color.FromArgb(56, 190, 255), 1.5f); g.DrawLines(mp, macdPts);
        var sigPts = Enumerable.Range(0, n).Select(i => ToPoint(area, i, n, _macd[i].Signal, minV, maxV)).ToArray();
        using var sp = new Pen(Color.FromArgb(255, 159, 56), 1.2f); g.DrawLines(sp, sigPts);

        // Legend
        using var lf = new Font("Consolas", 7.5f);
        using var lb = new SolidBrush(Color.FromArgb(56, 190, 255));
        using var ls = new SolidBrush(Color.FromArgb(255, 159, 56));
        g.FillRectangle(lb, area.Right - 120, area.Top + 4, 14, 3);
        g.DrawString("MACD",   lf, lb, area.Right - 103, area.Top - 1);
        g.FillRectangle(ls, area.Right - 55, area.Top + 4, 14, 3);
        g.DrawString("Signal", lf, ls, area.Right - 38,  area.Top - 1);

        // Crosshair + tooltip
        if (_hoverIdx >= 0 && _hoverIdx < n)
        {
            var m = _macd[_hoverIdx];
            DrawCrosshair(g, area, _hoverIdx, n, m.MACDLine, minV, maxV);
            string tip = string.Join("\n", new[]
            {
                $"{m.Date:yyyy/MM/dd}",
                $"MACD  : {m.MACDLine:+0.0000;-0.0000}",
                $"Signal: {m.Signal:+0.0000;-0.0000}",
                $"柱狀圖: {m.Histogram:+0.0000;-0.0000}  ({(m.Histogram >= 0 ? "正" : "負")})"
            });
            DrawTooltip(g, area, _hoverIdx, n, tip);
        }
    }

    private void DrawEquity(Graphics g, Rectangle r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(18, 18, 28));
        if (_equity.Count < 2) { DrawPlaceholder(g, r, "策略損益曲線"); return; }

        var area = GetChartArea(r);
        int n    = _equity.Count;
        double minV = _equity.Min(e => e.equity);
        double maxV = _equity.Max(e => e.equity);
        double pad = (maxV - minV) * 0.1 + 1; minV -= pad; maxV += pad;

        DrawGrid(g, area, "策略損益曲線 (元)", minV, maxV, _equity.Select(e => e.date).ToList());

        float zy = (float)MapY(area, 0, minV, maxV);
        using var zeroPen = new Pen(Color.FromArgb(80, 80, 100), 1f) { DashStyle = DashStyle.Dash };
        g.DrawLine(zeroPen, area.Left, zy, area.Right, zy);

        var pts = Enumerable.Range(0, n).Select(i => ToPoint(area, i, n, _equity[i].equity, minV, maxV)).ToArray();
        using var pen = new Pen(Color.Gold, 1.5f);
        g.DrawLines(pen, pts);

        // Crosshair (align with _macd index → find matching equity)
        if (_hoverIdx >= 0 && _hoverIdx < _macd.Count)
        {
            var hDate  = _macd[_hoverIdx].Date;
            int ei     = _equity.FindIndex(e => e.date == hDate);
            if (ei >= 0)
            {
                DrawCrosshair(g, area, ei, n, _equity[ei].equity, minV, maxV);
                string tip = $"{hDate:yyyy/MM/dd}" + "\n" +
                             $"淨值：{_equity[ei].equity:+#,##0;-#,##0} 元";
                DrawTooltip(g, area, ei, n, tip);
            }
        }
    }

    // ── Crosshair & Tooltip ───────────────────────────────────────────────────
    private static void DrawCrosshair(Graphics g, Rectangle area, int idx, int n, double val, double minV, double maxV)
    {
        float x = (float)MapX(area, idx, n);
        float y = (float)MapY(area, val, minV, maxV);

        using var pen = new Pen(Color.FromArgb(180, 255, 255, 255), 1f) { DashStyle = DashStyle.Dot };
        g.DrawLine(pen, x, area.Top, x, area.Bottom);
        g.DrawLine(pen, area.Left, y, area.Right, y);

        // Dot on line
        using var br = new SolidBrush(Color.White);
        g.FillEllipse(br, x - 3.5f, y - 3.5f, 7f, 7f);
    }

    private static void DrawTooltip(Graphics g, Rectangle area, int idx, int n, string text)
    {
        using var font = new Font("Consolas", 8f);
        var lines = text.Split('\n');
        var sizes = lines.Select(l => g.MeasureString(l, font)).ToArray();
        float tw  = sizes.Max(s => s.Width) + 12;
        float th  = sizes.Sum(s => s.Height) + 8;

        float x = (float)MapX(area, idx, n) + 10;
        float y = area.Top + 10;
        if (x + tw > area.Right)  x = (float)MapX(area, idx, n) - tw - 10;
        if (y + th > area.Bottom) y = area.Bottom - th - 4;

        using var bgBr  = new SolidBrush(Color.FromArgb(200, 20, 20, 40));
        using var bdr   = new Pen(Color.FromArgb(100, 100, 140), 1f);
        g.FillRectangle(bgBr, x, y, tw, th);
        g.DrawRectangle(bdr, x, y, tw, th);

        float cy = y + 4;
        using var txtBr = new SolidBrush(Color.White);
        foreach (var (line, sz) in lines.Zip(sizes))
        {
            g.DrawString(line, font, txtBr, x + 6, cy);
            cy += sz.Height;
        }
    }

    // ── Grid & helpers ────────────────────────────────────────────────────────
    private static void DrawGrid(Graphics g, Rectangle area, string title,
        double minV, double maxV, List<DateTime> dates)
    {
        using var gridPen   = new Pen(Color.FromArgb(42, 42, 68), 1f);
        using var tickBrush = new SolidBrush(Color.FromArgb(140, 140, 180));
        using var titleFont = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold);
        using var tickFont  = new Font("Consolas", 7f);
        using var titleBr   = new SolidBrush(Color.LightCyan);

        g.DrawRectangle(new Pen(Color.FromArgb(50, 50, 70)), area);
        g.DrawString(title, titleFont, titleBr, area.Left, area.Top - 22);

        for (int i = 0; i <= 4; i++)
        {
            float  y   = area.Top + area.Height * i / 4f;
            double val = maxV - (maxV - minV) * i / 4.0;
            g.DrawLine(gridPen, area.Left, y, area.Right, y);
            string lbl = Math.Abs(val) >= 10000 ? $"{val / 1000:F0}K"
                       : Math.Abs(val) >= 100   ? $"{val:F0}"
                       : $"{val:F2}";
            g.DrawString(lbl, tickFont, tickBrush, area.Left - 55, y - 6);
        }

        int nd = dates.Count;
        for (int i = 0; i <= 4; i++)
        {
            int   idx = Math.Min((int)(nd * i / 4.0), nd - 1);
            float x   = area.Left + area.Width * i / 4f;
            g.DrawLine(gridPen, x, area.Top, x, area.Bottom);
            g.DrawString(dates[idx].ToString("yy/MM"), tickFont, tickBrush, x - 14, area.Bottom + 3);
        }
    }

    private static void DrawPlaceholder(Graphics g, Rectangle r, string title)
    {
        using var f  = new Font("Microsoft JhengHei UI", 9f);
        using var br = new SolidBrush(Color.FromArgb(80, 80, 100));
        g.DrawString($"{title}\n（載入資料後顯示）", f, br, r.X + 10, r.Y + 10);
    }

    private static void DrawTriangle(Graphics g, PointF c, bool up, Color col)
    {
        float s = 7f;
        PointF[] pts = up
            ? new[] { new PointF(c.X, c.Y - s), new PointF(c.X - s, c.Y + s), new PointF(c.X + s, c.Y + s) }
            : new[] { new PointF(c.X, c.Y + s), new PointF(c.X - s, c.Y - s), new PointF(c.X + s, c.Y - s) };
        using var br = new SolidBrush(col);
        g.FillPolygon(br, pts);
    }

    private static PointF ToPoint(Rectangle area, int i, int n, double val, double minV, double maxV)
        => new((float)MapX(area, i, n), (float)MapY(area, val, minV, maxV));

    private static double MapX(Rectangle area, int i, int n)
        => area.Left + (double)i / Math.Max(n - 1, 1) * area.Width;

    private static double MapY(Rectangle area, double val, double minV, double maxV)
        => maxV == minV ? area.Top + area.Height / 2.0
           : area.Bottom - (val - minV) / (maxV - minV) * area.Height;

    private static Panel MakeChartPanel()
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(18, 18, 28) };
        typeof(Panel).GetProperty("DoubleBuffered",  BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(p, true);
        typeof(Panel).GetProperty("ResizeRedraw",   BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(p, true);
        return p;
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Results
    // ══════════════════════════════════════════════════════════════════════════
    private void ShowTrades()
    {
        dgvTrades.Rows.Clear();
        foreach (var t in _trades)
        {
            int idx = dgvTrades.Rows.Add(
                t.BuyDate.ToString("yyyy/MM/dd"),
                t.BuyPrice.ToString("F2"),
                t.Shares.ToString("N0"),
                t.SellDate?.ToString("yyyy/MM/dd") ?? "持有中",
                t.SellPrice?.ToString("F2") ?? "-",
                t.IsOpen ? "-" : t.PnL.ToString("+#,##0;-#,##0"));
            if (!t.IsOpen)
            {
                var cell = dgvTrades.Rows[idx].Cells["PnL"];
                cell.Style.ForeColor = t.PnL >= 0 ? Color.LimeGreen : Color.OrangeRed;
                cell.Style.Font = new Font("Consolas", 8.5f, FontStyle.Bold);
            }
        }
    }

    private void ShowSummary()
    {
        var    closed  = _trades.Where(t => !t.IsOpen).ToList();
        int    wins    = closed.Count(t => t.PnL > 0);
        double total   = closed.Sum(t => t.PnL);
        double wr      = closed.Count > 0 ? (double)wins / closed.Count * 100 : 0;
        double maxDD   = CalcMaxDrawdown(_equity.Select(e => e.equity).ToList());
        double avg     = closed.Count > 0 ? closed.Average(t => t.PnL) : 0;
        double finalEq = _equity.Count > 0 ? _equity.Last().equity  : 0;
        double firstEq = _equity.Count > 0 ? _equity.First().equity : 1;
        double retRate = firstEq != 0 ? (finalEq - firstEq) / Math.Abs(firstEq) * 100 : 0;

        lblSummary.Text = string.Join("\n", new[]
        {
            "======= 回測摘要 =======",
            $"  總損益  : {total:+#,##0;-#,##0} 元  {(total >= 0 ? "獲利 ✓" : "虧損 ✗")}",
            $"  期間報酬: {retRate:+0.00;-0.00}%",
            $"  交易次數: {closed.Count} 筆（未平倉 {_trades.Count(t => t.IsOpen)} 筆）",
            $"  勝率    : {wr:F1}%  ({wins}勝/{closed.Count - wins}負)",
            $"  最大回撤: {maxDD:+#,##0;-#,##0} 元",
            $"  平均損益: {avg:+#,##0;-#,##0} 元/筆"
        });
    }

    private static double CalcMaxDrawdown(List<double> eq)
    {
        double peak = 0, maxDD = 0;
        foreach (var v in eq) { if (v > peak) peak = v; var dd = peak - v; if (dd > maxDD) maxDD = dd; }
        return maxDD;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private static WFLabel Lbl(string t) => new()
        { Text = t, AutoSize = true, ForeColor = Color.LightCyan, BackColor = Color.Transparent };

    private void SetStatus(string msg, Color c)
        { lblStatus.ForeColor = c; lblStatus.Text = msg; }

    private void ShowError(string msg)
    {
        SetStatus("錯誤：" + msg, Color.OrangeRed);
        MessageBox.Show(msg, "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
