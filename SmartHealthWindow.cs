using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WButton = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using WTextBox = System.Windows.Controls.TextBox;
using WBrushes = System.Windows.Media.Brushes;
using WColor = System.Windows.Media.Color;

namespace SiamNetworkMonitor;

public sealed class SmartHealthWindow : Window
{
    private sealed class Options
    {
        public string Target { get; set; } = "1.1.1.1";
        public int IntervalSeconds { get; set; } = 10;
        public int LatencyThresholdMs { get; set; } = 150;
        public int ConsecutiveFailures { get; set; } = 3;
        public double LossThresholdPercent { get; set; } = 5;
        public double JitterThresholdMs { get; set; } = 30;
        public bool AlertsEnabled { get; set; } = false;
        public int CooldownMinutes { get; set; } = 5;
    }
    private sealed record Probe(DateTime Time, bool? TargetOk, long? LatencyMs, bool? GatewayOk, bool? DnsOk, string AdapterSignature);
    private sealed record Incident(DateTime Timestamp, string Severity, string Category, string Status, string Description);
    private readonly string _folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SiamNetworkMonitor");
    private string SettingsPath => Path.Combine(_folder, "smart-health-settings.json");
    private string EventsPath => Path.Combine(_folder, "smart-health-events.jsonl");
    private Options _options = new();
    private readonly DispatcherTimer _timer = new();
    private readonly List<Probe> _samples = new();
    private readonly List<Incident> _events = new();
    private readonly Dictionary<string, int> _streaks = new(StringComparer.Ordinal);
    private readonly HashSet<string> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _lastNotice = new(StringComparer.Ordinal);
    private CancellationTokenSource? _cts;
    private bool _running, _busy;
    private string? _previousAdapter;
    private const int SampleLimit = 300;
    private const int EventLimit = 2000;
    private readonly WTextBox _target = Field("1.1.1.1", 125);
    private readonly WTextBox _interval = Field("10", 45);
    private readonly WTextBox _latency = Field("150", 55);
    private readonly WTextBox _loss = Field("5", 45);
    private readonly WTextBox _jitter = Field("30", 45);
    private readonly WTextBox _failures = Field("3", 45);
    private readonly WTextBox _cooldown = Field("5", 45);
    private readonly CheckBox _enableAlerts = new() { Content = "Enable sound alerts", Foreground = WBrushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8,0,10,0) };
    private readonly TextBlock _health = new() { FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = WBrushes.LightBlue, Margin = new Thickness(0,12,0,5), Text = "Health: Insufficient data" };
    private readonly TextBlock _status = new() { Foreground = WBrushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,10), Text = "Monitoring stopped. Alerts are disabled by default." };
    private readonly DataGrid _eventsGrid = new() { AutoGenerateColumns = true, IsReadOnly = true, CanUserSortColumns = true,
        Background = new SolidColorBrush(WColor.FromRgb(22,43,64)), Foreground = WBrushes.White,
        RowBackground = new SolidColorBrush(WColor.FromRgb(22,43,64)), AlternatingRowBackground = new SolidColorBrush(WColor.FromRgb(28,53,77)) };
    private readonly WTextBox _filter = Field("", 150);
    private readonly WButton _start = Button("Start monitoring");
    private static WTextBox Field(string text, double width) => new() { Text = text, Width = width, Foreground = WBrushes.Black, Background = WBrushes.White, Margin = new Thickness(0,0,8,0), VerticalContentAlignment = VerticalAlignment.Center };
    private static WButton Button(string text) => new() { Content = new TextBlock { Text = text, Foreground = WBrushes.Black }, Padding = new Thickness(11,7,11,7), Margin = new Thickness(0,0,8,8) };
    public SmartHealthWindow()
    {
        Title = "Smart Alerts & Network Health | Siam Network Monitor v21.2";
        Width = 1150; Height = 780; MinWidth = 780; MinHeight = 510;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(WColor.FromRgb(16,25,39)); Foreground = WBrushes.White;
        LoadPreferences(); LoadEvents();
        var root = new DockPanel { Margin = new Thickness(20) };
        var heading = new TextBlock { Text = "Smart Alerts & Network Health", FontSize = 27, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) };
        DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        var intro = new TextBlock { Text = "One shared probe cycle for connectivity, gateway, DNS, latency, packet loss and jitter. Monitoring runs while this window is open.", Foreground = WBrushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,12) };
        DockPanel.SetDock(intro, Dock.Top); root.Children.Add(intro);
        var fields = new WrapPanel { Margin = new Thickness(0,0,0,7) };
        void AddField(string caption, UIElement element)
        {
            fields.Children.Add(new TextBlock { Text = caption, Foreground = WBrushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,5,0) });
            fields.Children.Add(element);
        }
        AddField("Target", _target); AddField("Interval (s)", _interval); AddField("Latency (ms)", _latency);
        AddField("Loss (%)", _loss); AddField("Jitter (ms)", _jitter); AddField("Failures", _failures);
        AddField("Cooldown (min)", _cooldown); fields.Children.Add(_enableAlerts);
        DockPanel.SetDock(fields, Dock.Top); root.Children.Add(fields);
        var actions = new WrapPanel();
        _start.Click += async (_,_) => { if (_running) Stop(); else await StartAsync(); };
        actions.Children.Add(_start);
        var save = Button("Save settings"); save.Click += (_,_) => SavePreferences(); actions.Children.Add(save);
        var reset = Button("Defaults"); reset.Click += (_,_) => { _options = new Options(); ApplyPreferences(); SavePreferences(); }; actions.Children.Add(reset);
        var exportCsv = Button("Export CSV"); exportCsv.Click += (_,_) => Export(false); actions.Children.Add(exportCsv);
        var exportHtml = Button("Export HTML"); exportHtml.Click += (_,_) => Export(true); actions.Children.Add(exportHtml);
        DockPanel.SetDock(actions, Dock.Top); root.Children.Add(actions);
        DockPanel.SetDock(_health, Dock.Top); root.Children.Add(_health);
        DockPanel.SetDock(_status, Dock.Top); root.Children.Add(_status);
        var filterRow = new WrapPanel { Margin = new Thickness(0,0,0,8) };
        filterRow.Children.Add(new TextBlock { Text = "Search events", Foreground = WBrushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,8,0) });
        filterRow.Children.Add(_filter);
        var clear = Button("Clear event history"); clear.Click += (_,_) => { _events.Clear(); _active.Clear(); _streaks.Clear(); SaveEvents(); ShowEvents(); }; filterRow.Children.Add(clear);
        DockPanel.SetDock(filterRow, Dock.Top); root.Children.Add(filterRow);
        root.Children.Add(_eventsGrid); Content = root;
        _filter.TextChanged += (_,_) => ShowEvents();
        _timer.Tick += async (_,_) => await SampleAsync();
        Closed += (_,_) => Stop();
        ApplyPreferences(); ShowEvents();
    }
    private void ApplyPreferences()
    {
        _target.Text = _options.Target; _interval.Text = _options.IntervalSeconds.ToString(); _latency.Text = _options.LatencyThresholdMs.ToString();
        _loss.Text = _options.LossThresholdPercent.ToString(); _jitter.Text = _options.JitterThresholdMs.ToString();
        _failures.Text = _options.ConsecutiveFailures.ToString(); _cooldown.Text = _options.CooldownMinutes.ToString(); _enableAlerts.IsChecked = _options.AlertsEnabled;
    }
    private bool ReadPreferences()
    {
        var target = _target.Text.Trim();
        if (target.Length is < 1 or > 253 || target.Any(char.IsWhiteSpace) ||
            !int.TryParse(_interval.Text, out int interval) || interval is < 2 or > 300 ||
            !int.TryParse(_latency.Text, out int latency) || latency is < 1 or > 10000 ||
            !double.TryParse(_loss.Text, out double loss) || loss is < 0 or > 100 ||
            !double.TryParse(_jitter.Text, out double jitter) || jitter is < 0 or > 10000 ||
            !int.TryParse(_failures.Text, out int failures) || failures is < 1 or > 20 ||
            !int.TryParse(_cooldown.Text, out int cooldown) || cooldown is < 1 or > 1440)
        { _status.Text = "Invalid settings. Interval 2-300s, latency 1-10000ms, loss 0-100%, jitter 0-10000ms, failures 1-20, cooldown 1-1440min."; return false; }
        _options = new Options { Target = target, IntervalSeconds = interval, LatencyThresholdMs = latency, LossThresholdPercent = loss,
            JitterThresholdMs = jitter, ConsecutiveFailures = failures, CooldownMinutes = cooldown, AlertsEnabled = _enableAlerts.IsChecked == true };
        return true;
    }
    private void SavePreferences()
    {
        if (!ReadPreferences()) return;
        try { Directory.CreateDirectory(_folder); File.WriteAllText(SettingsPath, JsonSerializer.Serialize(_options, new JsonSerializerOptions { WriteIndented = true })); _status.Text = "Settings saved. Monitoring changes apply on next start."; }
        catch (Exception ex) { _status.Text = "Settings save failed: " + ex.Message; }
    }
    private void LoadPreferences()
    {
        try { if (File.Exists(SettingsPath)) _options = JsonSerializer.Deserialize<Options>(File.ReadAllText(SettingsPath)) ?? new Options(); }
        catch { _options = new Options(); }
    }
    private void LoadEvents()
    {
        try { if (File.Exists(EventsPath)) foreach (var line in File.ReadLines(EventsPath).TakeLast(EventLimit)) { var item = JsonSerializer.Deserialize<Incident>(line); if (item != null) _events.Add(item); } }
        catch { /* Corrupt or inaccessible history must not stop monitoring. */ }
    }
    private void SaveEvents()
    {
        try { Directory.CreateDirectory(_folder); File.WriteAllLines(EventsPath, _events.TakeLast(EventLimit).Select(x => JsonSerializer.Serialize(x)), new UTF8Encoding(false)); }
        catch (Exception ex) { _status.Text = "Event history save failed: " + ex.Message; }
    }
    private async Task StartAsync()
    {
        if (!ReadPreferences()) return;
        SavePreferences();
        _samples.Clear(); _streaks.Clear(); _active.Clear(); _previousAdapter = null;
        _cts = new CancellationTokenSource(); _running = true;
        _timer.Interval = TimeSpan.FromSeconds(_options.IntervalSeconds); _timer.Start();
        _start.Content = new TextBlock { Text = "Stop monitoring", Foreground = WBrushes.Black };
        await SampleAsync();
    }
    private void Stop()
    {
        _running = false; _timer.Stop(); _cts?.Cancel();
        _start.Content = new TextBlock { Text = "Start monitoring", Foreground = WBrushes.Black };
    }
    private static string AdapterSnapshot()
    {
        return string.Join(";", NetworkInterface.GetAllNetworkInterfaces().OrderBy(x => x.Id).Select(x =>
        {
            var p = x.GetIPProperties();
            return x.Id + "|" + x.OperationalStatus + "|" + string.Join(",", p.UnicastAddresses.Select(a => a.Address)) + "|" + string.Join(",", p.GatewayAddresses.Select(a => a.Address)) + "|" + string.Join(",", p.DnsAddresses);
        }));
    }
    private static async Task<(bool? Ok, long? Ms)> PingAsync(string target)
    {
        try { using var ping = new Ping(); var r = await ping.SendPingAsync(target, 1500); return r.Status == IPStatus.Success ? ((bool?)true, (long?)r.RoundtripTime) : ((bool?)false, (long?)null); }
        catch { return (false, null); }
    }
    private async Task SampleAsync()
    {
        if (!_running || _busy || _cts == null) return;
        _busy = true;
        var token = _cts.Token;
        try
        {
            var sample = await Task.Run(async () =>
            {
                var snapshot = AdapterSnapshot();
                var gateways = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address.ToString()).Distinct().ToList();
                var target = await PingAsync(_options.Target);
                bool? gateway = gateways.Count == 0 ? null : (await PingAsync(gateways[0])).Ok;
                bool? dns;
                try { dns = (await Dns.GetHostAddressesAsync("www.microsoft.com").WaitAsync(TimeSpan.FromSeconds(3))).Length > 0; }
                catch { dns = false; }
                return new Probe(DateTime.Now, target.Ok, target.Ms, gateway, dns, snapshot);
            }, token);
            if (!_running || token.IsCancellationRequested) return;
            if (_previousAdapter != null && _previousAdapter != sample.AdapterSignature) AddEvent("Network change", "Information", "Adapter/IP/gateway/DNS configuration changed", "Active");
            _previousAdapter = sample.AdapterSignature;
            _samples.Add(sample); if (_samples.Count > SampleLimit) _samples.RemoveAt(0);
            Evaluate(sample); UpdateHealth(); ShowEvents();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _status.Text = "Network check failed: " + ex.Message; }
        finally { _busy = false; }
    }
    private void Evaluate(Probe sample)
    {
        Check("Target connectivity", sample.TargetOk == false, "Critical", "Target did not respond to ICMP", _options.ConsecutiveFailures);
        Check("Gateway", sample.GatewayOk == false, "Critical", "Default gateway did not respond to ICMP", _options.ConsecutiveFailures);
        Check("DNS", sample.DnsOk == false, "Warning", "DNS lookup failed", _options.ConsecutiveFailures);
        Check("High latency", sample.LatencyMs.HasValue && sample.LatencyMs.Value > _options.LatencyThresholdMs, "Warning", "Latency exceeded configured threshold", _options.ConsecutiveFailures);
        var window = _samples.TakeLast(20).ToList();
        if (window.Count >= 10)
        {
            double loss = 100.0 * window.Count(x => x.TargetOk == false) / window.Count;
            Check("Packet loss", loss > _options.LossThresholdPercent, "Warning", $"Loss exceeded {_options.LossThresholdPercent}% over {window.Count} probes", 2);
            var good = window.Where(x => x.LatencyMs.HasValue).Select(x => x.LatencyMs!.Value).ToList();
            if (good.Count >= 3)
            {
                double jitter = good.Zip(good.Skip(1), (a,b) => Math.Abs(a-b)).Average();
                Check("High jitter", jitter > _options.JitterThresholdMs, "Warning", "Jitter estimate exceeded configured threshold", 2);
            }
        }
    }
    private void Check(string category, bool failing, string severity, string detail, int threshold)
    {
        int count = _streaks.TryGetValue(category, out var value) ? value : 0;
        if (failing)
        {
            _streaks[category] = Math.Min(threshold, count + 1);
            if (_streaks[category] >= threshold && _active.Add(category)) AddEvent(category, severity, detail, "Active");
        }
        else
        {
            _streaks[category] = 0;
            if (_active.Remove(category)) AddEvent(category, "Information", "Condition returned below threshold", "Resolved");
        }
    }
    private void AddEvent(string category, string severity, string detail, string status)
    {
        var now = DateTime.Now;
        _events.Add(new Incident(now, severity, category, status, detail));
        if (_events.Count > EventLimit) _events.RemoveAt(0);
        SaveEvents();
        if (_options.AlertsEnabled && status == "Active" &&
            (!_lastNotice.TryGetValue(category, out var previous) || now - previous >= TimeSpan.FromMinutes(_options.CooldownMinutes)))
        { _lastNotice[category] = now; System.Media.SystemSounds.Exclamation.Play(); }
    }
    private void UpdateHealth()
    {
        var window = _samples.TakeLast(20).ToList();
        if (window.Count < 3) { _health.Text = $"Health: Insufficient data ({window.Count}/3 samples)"; return; }
        double loss = 100.0 * window.Count(x => x.TargetOk == false) / window.Count;
        var good = window.Where(x => x.LatencyMs.HasValue).Select(x => x.LatencyMs!.Value).ToList();
        double? avg = good.Count > 0 ? good.Average() : null;
        double? jitter = good.Count > 1 ? good.Zip(good.Skip(1), (a,b) => Math.Abs(a-b)).Average() : null;
        var last = window[^1];
        int score = 100;
        score -= (int)Math.Min(40, loss * 0.4);
        if (avg.HasValue) score -= (int)Math.Min(20, Math.Max(0, avg.Value - 80) / 15);
        if (jitter.HasValue) score -= (int)Math.Min(15, Math.Max(0, jitter.Value - 20) / 5);
        if (last.DnsOk == false) score -= 15;
        if (last.GatewayOk == false) score -= 10;
        score = Math.Clamp(score, 0, 100);
        string rating = score >= 90 ? "Excellent" : score >= 75 ? "Good" : score >= 50 ? "Fair" : score >= 25 ? "Poor" : "Critical";
        _health.Text = $"Health: {score}/100 ({rating})  |  Loss: {loss:F1}%  |  Latency: {(avg.HasValue ? $"{avg:F0} ms" : "n/a")}  |  Jitter: {(jitter.HasValue ? $"{jitter:F1} ms" : "n/a")}";
        _status.Text = $"Last sample: {last.Time:T} | DNS: {State(last.DnsOk)} | Gateway: {State(last.GatewayOk)} | Active conditions: {_active.Count} | Alerts: {(_options.AlertsEnabled ? "On" : "Off")}. Score is heuristic; blocked ICMP can lower it.";
    }
    private static string State(bool? value) => value == true ? "OK" : value == false ? "Failed" : "Not available";
    private void ShowEvents()
    {
        string query = _filter.Text.Trim();
        _eventsGrid.ItemsSource = _events.Where(x => query.Length == 0 ||
            (x.Category + " " + x.Severity + " " + x.Description + " " + x.Status).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.Timestamp).Take(1000).ToList();
    }
    private void Export(bool html)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = html ? "HTML (*.html)|*.html" : "CSV (*.csv)|*.csv", FileName = $"Siam-Network-Health-{DateTime.Now:yyyyMMdd-HHmm}." + (html ? "html" : "csv") };
        if (dialog.ShowDialog(this) != true) return;
        static string Csv(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
        try
        {
            if (!html)
            {
                var lines = new List<string> { "Timestamp,Severity,Category,Status,Description" };
                lines.AddRange(_events.Select(x => string.Join(",", Csv(x.Timestamp.ToString("O")), Csv(x.Severity), Csv(x.Category), Csv(x.Status), Csv(x.Description))));
                File.WriteAllLines(dialog.FileName, lines, new UTF8Encoding(true));
            }
            else
            {
                var sb = new StringBuilder("<!doctype html><html><head><meta charset='utf-8'><style>body{font:14px Segoe UI;background:#101927;color:white;padding:24px}table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #345;padding:9px;text-align:left}</style></head><body><h1>Siam Network Health</h1><p>");
                sb.Append(WebUtility.HtmlEncode(_health.Text)).Append("</p><table><tr><th>Time</th><th>Severity</th><th>Category</th><th>Status</th><th>Description</th></tr>");
                foreach (var x in _events) sb.Append("<tr><td>").Append(WebUtility.HtmlEncode(x.Timestamp.ToString("O"))).Append("</td><td>").Append(WebUtility.HtmlEncode(x.Severity)).Append("</td><td>").Append(WebUtility.HtmlEncode(x.Category)).Append("</td><td>").Append(WebUtility.HtmlEncode(x.Status)).Append("</td><td>").Append(WebUtility.HtmlEncode(x.Description)).Append("</td></tr>");
                File.WriteAllText(dialog.FileName, sb.Append("</table></body></html>").ToString(), Encoding.UTF8);
            }
            _status.Text = "Report saved: " + dialog.FileName;
        }
        catch (Exception ex) { _status.Text = "Export failed: " + ex.Message; }
    }
}
