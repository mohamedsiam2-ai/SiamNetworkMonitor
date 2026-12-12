using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SiamNetworkMonitor.Services;
using WButton = System.Windows.Controls.Button;
using WTextBox = System.Windows.Controls.TextBox;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;

namespace SiamNetworkMonitor;

public sealed class ConnectionHistoryWindow : Window
{
    private readonly ConnectionInspectorService _inspector = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly Dictionary<string, SeenConnection> _seen = new(StringComparer.Ordinal);
    private readonly DataGrid _grid = new() { AutoGenerateColumns = true, IsReadOnly = true, CanUserSortColumns = true, Background = new SolidColorBrush(Color.FromRgb(22,43,64)), Foreground = Brushes.White };
    private readonly WTextBox _search = new() { Foreground = Brushes.Black, Background = Brushes.White, Width = 240, Margin = new Thickness(0,0,10,0) };
    private readonly TextBlock _status = new() { Foreground = Brushes.LightBlue, Margin = new Thickness(0,10,0,10) };
    private bool _busy;
    private const int MaxEntries = 3000;
    public ConnectionHistoryWindow()
    {
        Title = "Live Connections and History | Siam Network Monitor";
        Width = 1080; Height = 680; MinWidth = 700; MinHeight = 450;
        Background = new SolidColorBrush(Color.FromRgb(16,25,39)); Foreground = Brushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(18) };
        var title = new TextBlock { Text = "Live Connections and History", FontSize = 25, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,14) };
        DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        var bar = new WrapPanel();
        bar.Children.Add(_search);
        var refresh = new WButton { Content = new TextBlock { Text = "Refresh now", Foreground = Brushes.Black }, Padding = new Thickness(12,6,12,6), Margin = new Thickness(0,0,8,0) };
        refresh.Click += async (_,_) => await RefreshAsync(); bar.Children.Add(refresh);
        var export = new WButton { Content = new TextBlock { Text = "Export CSV", Foreground = Brushes.Black }, Padding = new Thickness(12,6,12,6) };
        export.Click += (_,_) => Export(); bar.Children.Add(export);
        DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
        DockPanel.SetDock(_status, Dock.Top); root.Children.Add(_status);
        _grid.RowBackground = new SolidColorBrush(Color.FromRgb(22,43,64));
        _grid.AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(28,53,77));
        root.Children.Add(_grid); Content = root;
        _search.TextChanged += (_,_) => ApplyFilter();
        _timer.Tick += async (_,_) => await RefreshAsync();
        Loaded += async (_,_) => { _timer.Start(); await RefreshAsync(); };
        Closed += (_,_) => _timer.Stop();
    }
    private async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var connections = await Task.Run(() => _inspector.GetConnections());
            var now = DateTime.Now;
            foreach (var c in connections)
            {
                string key = string.Join("|", c.Protocol, c.LocalEndpoint, c.RemoteEndpoint, c.ProcessId);
                if (_seen.TryGetValue(key, out var previous))
                    _seen[key] = previous with { LastSeen = now, State = c.State };
                else _seen[key] = new SeenConnection(now, now, c.Protocol, c.LocalEndpoint, c.RemoteEndpoint, c.State, c.ProcessId, c.ProcessName);
            }
            if (_seen.Count > MaxEntries)
                foreach (var key in _seen.OrderBy(x => x.Value.LastSeen).Take(_seen.Count - MaxEntries).Select(x => x.Key).ToList()) _seen.Remove(key);
            ApplyFilter();
            _status.Text = $"{connections.Count} current endpoints | {_seen.Count} observed connections (session only) | refreshed {now:T} | every 10 seconds";
        }
        catch (Exception ex) { _status.Text = "Connection refresh failed: " + ex.Message; }
        finally { _busy = false; }
    }
    private void ApplyFilter()
    {
        string q = _search.Text.Trim();
        _grid.ItemsSource = _seen.Values.Where(x => q.Length == 0 ||
            x.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            x.RemoteEndpoint.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            x.LocalEndpoint.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            x.Protocol.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.LastSeen).Take(1000).ToList();
    }
    private void Export()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"Siam-Connections-{DateTime.Now:yyyyMMdd-HHmm}.csv" };
        if (dialog.ShowDialog(this) != true) return;
        static string Q(object? v) => "\"" + (v?.ToString() ?? "").Replace("\"", "\"\"") + "\"";
        var lines = new List<string> { "First seen,Last seen,Protocol,Local,Remote,State,PID,Process" };
        foreach (var x in _seen.Values.OrderByDescending(x => x.LastSeen))
            lines.Add(string.Join(",", new[] { Q(x.FirstSeen), Q(x.LastSeen), Q(x.Protocol), Q(x.LocalEndpoint), Q(x.RemoteEndpoint), Q(x.State), Q(x.ProcessId), Q(x.ProcessName) }));
        System.IO.File.WriteAllLines(dialog.FileName, lines, new System.Text.UTF8Encoding(true));
        _status.Text = "Exported " + _seen.Count + " session connections.";
    }
    private sealed record SeenConnection(DateTime FirstSeen, DateTime LastSeen, string Protocol, string LocalEndpoint, string RemoteEndpoint, string State, int ProcessId, string ProcessName);
}
