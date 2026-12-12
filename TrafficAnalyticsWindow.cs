using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SiamNetworkMonitor.Services;
using WBrushes = System.Windows.Media.Brushes;
using WColor = System.Windows.Media.Color;
using WButton = System.Windows.Controls.Button;

namespace SiamNetworkMonitor;

/// <summary>Read-only analytics over existing hourly usage buckets. Never changes traffic attribution.</summary>
public sealed class TrafficAnalyticsWindow : Window
{
    private readonly HistoricalChartControl _chart = new() { MinHeight = 220 };
    private readonly DataGrid _apps = new() { AutoGenerateColumns = true, IsReadOnly = true, CanUserSortColumns = true,
        Background = new SolidColorBrush(WColor.FromRgb(22,43,64)), Foreground = WBrushes.White,
        RowBackground = new SolidColorBrush(WColor.FromRgb(22,43,64)),
        AlternatingRowBackground = new SolidColorBrush(WColor.FromRgb(28,53,77)) };
    private readonly TextBlock _summary = new() { Foreground = WBrushes.White, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,10,0,10) };
    private readonly TextBlock _status = new() { Foreground = WBrushes.LightBlue, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,5,0,8) };
    private readonly List<AppRow> _rankings = new();
    private List<UsageBucket> _buckets = new();
    private int _days = 7;
    public TrafficAnalyticsWindow()
    {
        Title = "Traffic Analytics | Siam Network Monitor v21.1";
        Width = 1060; Height = 760; MinWidth = 720; MinHeight = 510;
        Background = new SolidColorBrush(WColor.FromRgb(16,25,39)); Foreground = WBrushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(20) };
        var title = new TextBlock { Text = "Advanced Traffic Analytics", FontSize = 27, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,7) };
        DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        var subtitle = new TextBlock { Text = "Recorded application usage, historical trends and estimates", Foreground = WBrushes.LightGray, Margin = new Thickness(0,0,0,15) };
        DockPanel.SetDock(subtitle, Dock.Top); root.Children.Add(subtitle);
        var controls = new WrapPanel { Margin = new Thickness(0,0,0,5) };
        WButton Add(string label, Action action)
        {
            var button = new WButton { Content = new TextBlock { Text = label, Foreground = WBrushes.Black }, Padding = new Thickness(12,7,12,7), Margin = new Thickness(0,0,8,8) };
            button.Click += (_,_) => action(); controls.Children.Add(button); return button;
        }
        Add("Today", () => Load(1)); Add("7 days", () => Load(7)); Add("30 days", () => Load(30));
        Add("90 days", () => Load(90)); Add("Refresh", () => Load(_days));
        Add("Export CSV", ExportCsv); Add("Export HTML", ExportHtml);
        DockPanel.SetDock(controls, Dock.Top); root.Children.Add(controls);
        DockPanel.SetDock(_summary, Dock.Top); root.Children.Add(_summary);
        DockPanel.SetDock(_status, Dock.Top); root.Children.Add(_status);
        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.2, GridUnitType.Star) });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var chartBorder = new Border { Background = new SolidColorBrush(WColor.FromRgb(22,43,64)), BorderBrush = new SolidColorBrush(WColor.FromRgb(53,83,110)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = _chart, Margin = new Thickness(0,0,0,12) };
        Grid.SetRow(chartBorder, 0); content.Children.Add(chartBorder);
        Grid.SetRow(_apps, 1); content.Children.Add(_apps);
        root.Children.Add(content); Content = root;
        Loaded += (_,_) => Load(7);
    }
    private void Load(int days)
    {
        _days = days;
        try
        {
            using var history = new UsageHistoryService();
            var since = days == 1 ? DateTime.Today : DateTime.Now.AddDays(-days);
            _buckets = history.QueryBuckets(since).ToList();
            _rankings.Clear();
            _rankings.AddRange(_buckets.GroupBy(x => x.Application, StringComparer.OrdinalIgnoreCase)
                .Select(g => new AppRow(g.Key, g.Sum(x => x.DownloadKB), g.Sum(x => x.UploadKB)))
                .OrderByDescending(x => x.TotalKB).Take(100));
            _apps.ItemsSource = null;
            _apps.ItemsSource = _rankings.ToList();
            var points = (days == 1
                ? _buckets.GroupBy(x => x.Hour)
                : _buckets.GroupBy(x => x.Hour.Date))
                .Select(g => (Time:g.Key, Down:g.Sum(x => x.DownloadKB), Up:g.Sum(x => x.UploadKB)))
                .OrderBy(x => x.Time).ToList();
            _chart.SetPoints(points);
            double down = _buckets.Sum(x => x.DownloadKB), up = _buckets.Sum(x => x.UploadKB);
            int observedDays = _buckets.Select(x => x.Hour.Date).Distinct().Count();
            string forecast = "Insufficient history";
            if (observedDays >= 2)
            {
                var first = _buckets.Min(x => x.Hour.Date);
                var elapsed = Math.Max(1, (DateTime.Today - first).TotalDays + 1);
                double estimate = (down + up) / elapsed * 30;
                forecast = DisplayFormatter.Data(estimate) + " / 30 days (simple observed-rate estimate)";
            }
            _summary.Text = $"Download: {DisplayFormatter.Data(down)}  |  Upload: {DisplayFormatter.Data(up)}  |  Total: {DisplayFormatter.Data(down+up)}  |  30-day projection: {forecast}";
            _status.Text = $"{(days == 1 ? "Today" : $"Last {days} days")} | {_buckets.Count} hourly application records | {_rankings.Count} applications | {points.Count} chart points";
        }
        catch (Exception ex) { _status.Text = "Unable to load analytics: " + ex.Message; }
    }
    private void ExportCsv()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"Siam-Traffic-Analytics-{DateTime.Now:yyyyMMdd-HHmm}.csv" };
        if (dialog.ShowDialog(this) != true) return;
        static string Q(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
        try
        {
            var lines = new List<string> { "Application,DownloadKB,UploadKB,TotalKB" };
            lines.AddRange(_rankings.Select(x => string.Join(",", Q(x.Application), x.DownloadKB.ToString("F2",CultureInfo.InvariantCulture), x.UploadKB.ToString("F2",CultureInfo.InvariantCulture), x.TotalKB.ToString("F2",CultureInfo.InvariantCulture))));
            File.WriteAllLines(dialog.FileName, lines, new UTF8Encoding(true));
            _status.Text = "CSV report saved.";
        }
        catch (Exception ex) { _status.Text = "Export failed: " + ex.Message; }
    }
    private void ExportHtml()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "HTML (*.html)|*.html", FileName = $"Siam-Traffic-Analytics-{DateTime.Now:yyyyMMdd-HHmm}.html" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var sb = new StringBuilder("<!doctype html><html><head><meta charset='utf-8'><title>Siam Traffic Analytics</title><style>body{font:14px Segoe UI,Arial;background:#101927;color:#fff;padding:25px}table{border-collapse:collapse;width:100%}td,th{padding:10px;border-bottom:1px solid #35536e;text-align:left}th{background:#17344d}</style></head><body>");
            sb.Append("<h1>Siam Network Monitor - Traffic Analytics</h1><p>").Append(WebUtility.HtmlEncode(_summary.Text)).Append("</p><p>").Append(WebUtility.HtmlEncode(_status.Text)).Append("</p>");
            sb.Append("<table><tr><th>Application</th><th>Download</th><th>Upload</th><th>Total</th></tr>");
            foreach (var row in _rankings) sb.Append("<tr><td>").Append(WebUtility.HtmlEncode(row.Application)).Append("</td><td>").Append(row.Download).Append("</td><td>").Append(row.Upload).Append("</td><td>").Append(row.Total).Append("</td></tr>");
            sb.Append("</table><p>Forecasts are estimates, not guarantees. Data reflects existing recorded application history.</p></body></html>");
            File.WriteAllText(dialog.FileName, sb.ToString(), Encoding.UTF8);
            _status.Text = "HTML report saved.";
        }
        catch (Exception ex) { _status.Text = "Export failed: " + ex.Message; }
    }
    private sealed record AppRow(string Application, double DownloadKB, double UploadKB)
    {
        public double TotalKB => DownloadKB + UploadKB;
        public string Download => DisplayFormatter.Data(DownloadKB);
        public string Upload => DisplayFormatter.Data(UploadKB);
        public string Total => DisplayFormatter.Data(TotalKB);
    }
}
