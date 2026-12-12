using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SiamNetworkMonitor.Services;
using WBrushes = System.Windows.Media.Brushes;
using WColor = System.Windows.Media.Color;
using WButton = System.Windows.Controls.Button;
using WTextBox = System.Windows.Controls.TextBox;

namespace SiamNetworkMonitor;

/// <summary>Integrated, bounded, local-only network intelligence and event recording.</summary>
public sealed class V21IntelligenceWindow : Window
{
    private readonly ConnectionInspectorService _inspector = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly string _folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SiamNetworkMonitor");
    private readonly TextBlock _status = new() { Foreground = WBrushes.LightBlue, Margin = new Thickness(0,10,0,8), TextWrapping = TextWrapping.Wrap };
    private readonly WTextBox _search = new() { Width = 230, Foreground = WBrushes.Black, Background = WBrushes.White, Margin = new Thickness(0,0,8,0) };
    private readonly DataGrid _grid = new() { IsReadOnly = true, AutoGenerateColumns = true, CanUserSortColumns = true, Background = new SolidColorBrush(WColor.FromRgb(22,43,64)), Foreground = WBrushes.White, RowBackground = new SolidColorBrush(WColor.FromRgb(22,43,64)), AlternatingRowBackground = new SolidColorBrush(WColor.FromRgb(28,53,77)) };
    private readonly List<HistoryRow> _history = new();
    private readonly HashSet<string> _known = new(StringComparer.Ordinal);
    private readonly List<string> _events = new();
    private string _snapshot = "";
    private bool _busy, _alerts;
    private int _failures;
    private const int HistoryLimit = 5000;
    private const int EventLimit = 500;
    private string HistoryPath => Path.Combine(_folder, "connections-v21.tsv");
    private string EventsPath => Path.Combine(_folder, "network-events-v21.log");
    private string AlertPath => Path.Combine(_folder, "alerts-v21.enabled");
    public V21IntelligenceWindow()
    {
        Title = "Siam Network Monitor v21 | Intelligence Center";
        Width = 1080; Height = 720; MinWidth = 720; MinHeight = 470;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(WColor.FromRgb(16,25,39)); Foreground = WBrushes.White;
        var root = new DockPanel { Margin = new Thickness(20) };
        var title = new TextBlock { Text = "Network Intelligence Center", FontSize = 27, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) };
        DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        var info = new TextBlock { Text = "Persistent connection observations, network events, diagnostics and reports", Foreground = WBrushes.LightGray, Margin = new Thickness(0,0,0,14) };
        DockPanel.SetDock(info, Dock.Top); root.Children.Add(info);
        var bar = new WrapPanel { Margin = new Thickness(0,0,0,8) };
        bar.Children.Add(_search);
        WButton Add(string label, Action action)
        {
            var b = new WButton { Content = new TextBlock { Text = label, Foreground = WBrushes.Black }, Padding = new Thickness(11,7,11,7), Margin = new Thickness(0,0,8,8) };
            b.Click += (_,_) => action(); bar.Children.Add(b); return b;
        }
        Add("Refresh", () => { _ = RefreshAsync(); });
        Add("Connection history", ShowHistory);
        Add("Network events", ShowEvents);
        Add("Top applications", ShowTopApplications);
        Add("Export CSV", ExportCsv);
        var alerts = Add("Alerts: Off", () => { _alerts = !_alerts; SaveAlertPreference(); });
        void SetAlertLabel() => alerts.Content = new TextBlock { Text = _alerts ? "Alerts: On" : "Alerts: Off", Foreground = WBrushes.Black };
        alerts.Click += (_,_) => SetAlertLabel();
        DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
        DockPanel.SetDock(_status, Dock.Top); root.Children.Add(_status);
        _grid.HeadersVisibility = DataGridHeadersVisibility.Column;
        root.Children.Add(_grid); Content = root;
        _search.TextChanged += (_,_) => ShowHistory();
        Loaded += async (_,_) => { Load(); SetAlertLabel(); _timer.Start(); await RefreshAsync(); };
        _timer.Tick += async (_,_) => await RefreshAsync();
        Closed += (_,_) => { _timer.Stop(); PersistSnapshot(); };
    }
    private void Load()
    {
        try
        {
            Directory.CreateDirectory(_folder);
            _alerts = File.Exists(AlertPath);
            if (File.Exists(HistoryPath))
                foreach (var line in File.ReadLines(HistoryPath).TakeLast(HistoryLimit))
                {
                    var p = line.Split('\t');
                    if (p.Length != 8 || !DateTime.TryParse(p[0], out var first) || !DateTime.TryParse(p[1], out var last) || !int.TryParse(p[6], out var pid)) continue;
                    var row = new HistoryRow(first,last,p[2],p[3],p[4],p[5],pid,p[7]);
                    _history.Add(row); _known.Add(Key(row));
                }
            if (File.Exists(EventsPath)) _events.AddRange(File.ReadLines(EventsPath).TakeLast(EventLimit));
        }
        catch (Exception ex) { _status.Text = "History load warning: " + ex.Message; }
    }
    private void SaveAlertPreference()
    {
        try { Directory.CreateDirectory(_folder); if (_alerts) File.WriteAllText(AlertPath, "enabled"); else if (File.Exists(AlertPath)) File.Delete(AlertPath); }
        catch (Exception ex) { _status.Text = "Could not save alert preference: " + ex.Message; }
    }
    private static string Key(HistoryRow r) => string.Join("|",r.Protocol,r.Local,r.Remote,r.Pid);
    private async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var result = await Task.Run(() =>
            {
                var rows = _inspector.GetConnections();
                var adapters = NetworkInterface.GetAllNetworkInterfaces();
                var snapshot = string.Join(";", adapters.OrderBy(x => x.Id).Select(x =>
                {
                    var p = x.GetIPProperties();
                    return x.Id + "|" + x.OperationalStatus + "|" + string.Join(",",p.UnicastAddresses.Select(a => a.Address)) + "|" + string.Join(",",p.GatewayAddresses.Select(a => a.Address)) + "|" + string.Join(",",p.DnsAddresses);
                }));
                return (rows,snapshot);
            });
            var now = DateTime.Now;
            if (_snapshot.Length > 0 && _snapshot != result.snapshot) AddEvent("Adapter, IP, gateway or DNS configuration changed", now);
            _snapshot = result.snapshot;
            var fresh = new List<HistoryRow>();
            foreach (var c in result.rows)
            {
                var row = new HistoryRow(now,now,c.Protocol,c.LocalEndpoint,c.RemoteEndpoint,c.State,c.ProcessId,c.ProcessName);
                var key = Key(row);
                if (_known.Add(key)) { _history.Add(row); fresh.Add(row); }
                else
                {
                    var old = _history.FindLastIndex(x => Key(x) == key);
                    if (old >= 0) _history[old] = _history[old] with { LastSeen = now, State = c.State };
                }
            }
            if (_history.Count > HistoryLimit)
            {
                _history.RemoveRange(0,_history.Count-HistoryLimit);
                _known.Clear(); foreach (var row in _history) _known.Add(Key(row));
            }
            PersistSnapshot();
            _failures = 0;
            ShowHistory();
            _status.Text = $"{result.rows.Count} current endpoints | {_history.Count} retained observations | {fresh.Count} new | {now:T} | 10-second polling";
        }
        catch (Exception ex)
        {
            _failures++;
            _status.Text = "Monitoring refresh failed: " + ex.Message;
            if (_failures == 3) AddEvent("Three consecutive connection inspection failures",DateTime.Now);
        }
        finally { _busy = false; }
    }
    private void PersistSnapshot()
    {
        try
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllLines(HistoryPath, _history.Select(ToLine), new UTF8Encoding(false));
        }
        catch (Exception ex) { _status.Text = "History save warning: " + ex.Message; }
    }
    private static string ToLine(HistoryRow r) => string.Join("\t",new[] { r.FirstSeen.ToString("O"),r.LastSeen.ToString("O"),r.Protocol,Safe(r.Local),Safe(r.Remote),Safe(r.State),r.Pid.ToString(),Safe(r.Process) });
    private static string Safe(string s) => s.Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
    private void AddEvent(string message, DateTime when)
    {
        var line = when.ToString("O") + " | " + message;
        _events.Add(line); if (_events.Count > EventLimit) _events.RemoveAt(0);
        try { Directory.CreateDirectory(_folder); File.AppendAllLines(EventsPath,new[] { line }); if (new FileInfo(EventsPath).Length > 100000) File.WriteAllLines(EventsPath,_events); }
        catch { }
        if (_alerts) System.Media.SystemSounds.Exclamation.Play();
    }
    private void ShowHistory()
    {
        var q = _search.Text.Trim();
        _grid.ItemsSource = _history.Where(x => q.Length == 0 || (x.Process + " " + x.Protocol + " " + x.Local + " " + x.Remote).Contains(q,StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.LastSeen).Take(1000).ToList();
    }
    private void ShowEvents() { _grid.ItemsSource = _events.AsEnumerable().Reverse().Select(x => new EventRow(x)).ToList(); _status.Text = $"{_events.Count} retained network events."; }
    private void ShowTopApplications()
    {
        _grid.ItemsSource = _history.GroupBy(x => x.Process).Select(g => new TopRow(g.Key,g.Count(),g.Max(x => x.LastSeen))).OrderByDescending(x => x.ObservedEndpoints).Take(100).ToList();
        _status.Text = "Ranked by distinct observed endpoints, not bandwidth. This is not a traffic-usage ranking.";
    }
    private void ExportCsv()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"Siam-v21-Connections-{DateTime.Now:yyyyMMdd-HHmm}.csv" };
        if (dialog.ShowDialog(this) != true) return;
        static string Q(object? v) => "\"" + (v?.ToString() ?? "").Replace("\"","\"\"") + "\"";
        try
        {
            var lines = new List<string> { "FirstSeen,LastSeen,Protocol,Local,Remote,State,PID,Process" };
            lines.AddRange(_history.Select(x => string.Join(",",new[] { Q(x.FirstSeen.ToString("O")),Q(x.LastSeen.ToString("O")),Q(x.Protocol),Q(x.Local),Q(x.Remote),Q(x.State),Q(x.Pid),Q(x.Process) })));
            File.WriteAllLines(dialog.FileName,lines,new UTF8Encoding(true));
            _status.Text = $"Exported {_history.Count} observed connections.";
        }
        catch (Exception ex) { _status.Text = "Export failed: " + ex.Message; }
    }
    private sealed record HistoryRow(DateTime FirstSeen,DateTime LastSeen,string Protocol,string Local,string Remote,string State,int Pid,string Process);
    private sealed record EventRow(string Event);
    private sealed record TopRow(string Process,int ObservedEndpoints,DateTime LastSeen);
}
