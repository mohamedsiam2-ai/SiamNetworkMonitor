using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WButton = System.Windows.Controls.Button;
using WTextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;
using WBrushes = System.Windows.Media.Brushes;
using WColor = System.Windows.Media.Color;

namespace SiamNetworkMonitor;

public sealed class NetworkQualityWindow : Window
{
    private readonly WTextBox _host = new() { Text = "1.1.1.1", Foreground = WBrushes.Black, Background = WBrushes.White, Width = 170, Margin = new Thickness(0,0,8,0) };
    private readonly ComboBox _interval = new() { Foreground = WBrushes.Black, Background = WBrushes.White, Width = 95, Margin = new Thickness(0,0,8,0) };
    private readonly WButton _toggle = new() { Content = new TextBlock { Text = "Start monitoring", Foreground = WBrushes.Black }, Padding = new Thickness(12,6,12,6), Margin = new Thickness(0,0,8,0) };
    private readonly WButton _export = new() { Content = new TextBlock { Text = "Export CSV", Foreground = WBrushes.Black }, Padding = new Thickness(12,6,12,6), Margin = new Thickness(0,0,8,0) };
    private readonly WButton _clear = new() { Content = new TextBlock { Text = "Clear history", Foreground = WBrushes.Black }, Padding = new Thickness(12,6,12,6) };
    private readonly TextBlock _summary = new() { Foreground = WBrushes.White, FontSize = 15, Margin = new Thickness(0,14,0,10), TextWrapping = TextWrapping.Wrap };
    private readonly DataGrid _grid = new() { IsReadOnly = true, AutoGenerateColumns = true, CanUserSortColumns = true, Background = new SolidColorBrush(WColor.FromRgb(22,43,64)), Foreground = WBrushes.White };
    private readonly DispatcherTimer _timer = new();
    private readonly List<Sample> _samples = new();
    private CancellationTokenSource? _cancel;
    private bool _running, _busy;
    private const int Limit = 1440;
    public NetworkQualityWindow()
    {
        Title = "Network Quality Monitoring | Siam Network Monitor";
        Width = 950; Height = 650; MinWidth = 650; MinHeight = 440;
        Background = new SolidColorBrush(WColor.FromRgb(16,25,39)); Foreground = WBrushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(20) };
        var title = new TextBlock { Text = "Network Quality Monitoring", FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) };
        DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        var info = new TextBlock { Text = "Continuous ICMP sampling while this window is open. Results stay local.", Foreground = WBrushes.LightGray, Margin = new Thickness(0,0,0,16) };
        DockPanel.SetDock(info, Dock.Top); root.Children.Add(info);
        var controls = new WrapPanel();
        controls.Children.Add(_host);
        foreach (int seconds in new[] { 2, 5, 10, 30, 60 }) _interval.Items.Add(seconds);
        // The global ComboBox template can inherit white foreground from dark windows.
        // Explicit item content keeps both the selected value and popup choices legible.
        _interval.ItemTemplate = new DataTemplate
        {
            VisualTree = new FrameworkElementFactory(typeof(TextBlock))
        };
        _interval.ItemTemplate.VisualTree.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("."));
        _interval.ItemTemplate.VisualTree.SetValue(TextBlock.ForegroundProperty, WBrushes.Black);
        _interval.ItemTemplate.VisualTree.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        _interval.SelectedItem = 5;
        _grid.RowBackground = new SolidColorBrush(WColor.FromRgb(22,43,64));
        _grid.AlternatingRowBackground = new SolidColorBrush(WColor.FromRgb(28,53,77));
        controls.Children.Add(_interval); controls.Children.Add(_toggle); controls.Children.Add(_export); controls.Children.Add(_clear);
        DockPanel.SetDock(controls, Dock.Top); root.Children.Add(controls);
        DockPanel.SetDock(_summary, Dock.Top); root.Children.Add(_summary);
        root.Children.Add(_grid); Content = root;
        _toggle.Click += async (_,_) => { if (_running) Stop(); else await StartAsync(); };
        _timer.Tick += async (_,_) => await SampleAsync();
        _export.Click += (_,_) => Export();
        _clear.Click += (_,_) => { _samples.Clear(); UpdateDisplay(); };
        Closed += (_,_) => Stop();
        UpdateDisplay();
    }
    private async Task StartAsync()
    {
        var target = _host.Text.Trim();
        if (target.Length is < 1 or > 253 || target.Any(char.IsWhiteSpace))
        {
            _summary.Text = "Enter a valid hostname or IP address."; return;
        }
        _cancel = new CancellationTokenSource();
        _running = true; _host.IsEnabled = false; _interval.IsEnabled = false;
        _toggle.Content = new TextBlock { Text = "Stop monitoring", Foreground = WBrushes.Black };
        _timer.Interval = TimeSpan.FromSeconds((int)_interval.SelectedItem);
        _timer.Start();
        await SampleAsync();
    }
    private void Stop()
    {
        _running = false; _timer.Stop(); _cancel?.Cancel();
        _toggle.Content = new TextBlock { Text = "Start monitoring", Foreground = WBrushes.Black }; _host.IsEnabled = true; _interval.IsEnabled = true;
    }
    private async Task SampleAsync()
    {
        if (!_running || _busy || _cancel == null) return;
        _busy = true;
        var token = _cancel.Token;
        var target = _host.Text.Trim();
        try
        {
            var result = await Task.Run(async () =>
            {
                using var ping = new Ping();
                try
                {
                    var reply = await ping.SendPingAsync(target, 1200);
                    return (Success: reply.Status == IPStatus.Success, Latency: reply.RoundtripTime, Status: reply.Status.ToString());
                }
                catch (PingException ex) { return (Success: false, Latency: 0L, Status: ex.Message); }
            }, token);
            if (!_running || token.IsCancellationRequested) return;
            _samples.Add(new Sample(DateTime.Now, target, result.Success ? result.Latency : null, result.Status));
            if (_samples.Count > Limit) _samples.RemoveRange(0, _samples.Count - Limit);
            UpdateDisplay();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (_running) _summary.Text = "Probe failed: " + ex.Message; }
        finally { _busy = false; }
    }
    private void UpdateDisplay()
    {
        var received = _samples.Where(x => x.LatencyMs.HasValue).Select(x => x.LatencyMs!.Value).ToList();
        int lost = _samples.Count - received.Count;
        string latency = received.Count == 0 ? "n/a" : $"{received.Average():F1} ms (min {received.Min()}, max {received.Max()})";
        string jitter = received.Count < 2 ? "n/a" : $"{received.Zip(received.Skip(1), (a,b) => Math.Abs(b-a)).Average():F1} ms";
        _summary.Text = $"Samples: {_samples.Count} | Loss: {(_samples.Count == 0 ? 0 : 100.0 * lost / _samples.Count):F1}% | Average latency: {latency} | Jitter estimate: {jitter} | {(_running ? "Monitoring" : "Stopped")}";
        _grid.ItemsSource = _samples.AsEnumerable().Reverse().ToList();
    }
    private void Export()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"Siam-Network-Quality-{DateTime.Now:yyyyMMdd-HHmm}.csv" };
        if (dialog.ShowDialog(this) != true) return;
        static string Q(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
        var lines = new List<string> { "Timestamp,Host,LatencyMs,Status" };
        lines.AddRange(_samples.Select(x => $"{Q(x.Timestamp.ToString("O"))},{Q(x.Host)},{x.LatencyMs?.ToString() ?? ""},{Q(x.Status)}"));
        try { System.IO.File.WriteAllLines(dialog.FileName, lines, new System.Text.UTF8Encoding(true)); }
        catch (Exception ex) { System.Windows.MessageBox.Show(this, ex.Message, "Export failed"); }
    }
    private sealed record Sample(DateTime Timestamp, string Host, long? LatencyMs, string Status);
}
