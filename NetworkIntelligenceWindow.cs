using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TextBox = System.Windows.Controls.TextBox;
using Button = System.Windows.Controls.Button;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using Thickness = System.Windows.Thickness;
using System.Windows.Media;
using Microsoft.Win32;

namespace SiamNetworkMonitor;

/// <summary>On-demand network diagnostics. No background probes or data uploads.</summary>
public sealed class NetworkIntelligenceWindow : Window
{
    private readonly TextBox _host = new() { Text = "1.1.1.1", Foreground = Brushes.Black, Background = Brushes.White, Width = 240, Margin = new Thickness(0,0,8,0) };
    private readonly TextBlock _status = new() { Foreground = Brushes.LightSkyBlue, Margin = new Thickness(0,12,0,8), Text = "Ready. Probes run only when requested." };
    private readonly TextBox _output = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = new SolidColorBrush(Color.FromRgb(15,25,39)), Foreground = Brushes.White, Padding = new Thickness(12), FontFamily = new FontFamily("Consolas"), FontSize = 13 };
    private readonly Button _ping = new() { Content = new TextBlock { Text = "Test latency and loss", Foreground = Brushes.Black }, Padding = new Thickness(12,7,12,7), Margin = new Thickness(0,0,8,0) };
    private readonly Button _adapters = new() { Content = new TextBlock { Text = "Adapter details", Foreground = Brushes.Black }, Padding = new Thickness(12,7,12,7), Margin = new Thickness(0,0,8,0) };
    private readonly Button _export = new() { Content = new TextBlock { Text = "Export report", Foreground = Brushes.Black }, Padding = new Thickness(12,7,12,7) };
    private CancellationTokenSource? _cts;
    public NetworkIntelligenceWindow()
    {
        Title = "Network Intelligence | Siam Network Monitor";
        Width = 880; Height = 650; MinWidth = 560; MinHeight = 400;
        Background = new SolidColorBrush(Color.FromRgb(16,25,39)); Foreground = Brushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new DockPanel { Margin = new Thickness(22) };
        var title = new TextBlock { Text = "Network Intelligence", FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) };
        DockPanel.SetDock(title, Dock.Top); layout.Children.Add(title);
        var subtitle = new TextBlock { Text = "On-demand diagnostics and local adapter intelligence", Foreground = Brushes.LightGray, Margin = new Thickness(0,0,0,18) };
        DockPanel.SetDock(subtitle, Dock.Top); layout.Children.Add(subtitle);
        var controls = new WrapPanel { Margin = new Thickness(0,0,0,8) };
        controls.Children.Add(_host); controls.Children.Add(_ping); controls.Children.Add(_adapters); controls.Children.Add(_export);
        DockPanel.SetDock(controls, Dock.Top); layout.Children.Add(controls);
        DockPanel.SetDock(_status, Dock.Top); layout.Children.Add(_status);
        layout.Children.Add(_output); Content = layout;
        _ping.Click += async (_,_) => await ProbeAsync();
        _adapters.Click += (_,_) => ShowAdapters();
        _export.Click += (_,_) => Export();
        Closed += (_,_) => { _cts?.Cancel(); _cts?.Dispose(); };
        ShowAdapters();
    }
    private void ShowAdapters()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("NETWORK ADAPTER INVENTORY").AppendLine(new string('=', 64));
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            var ip = adapter.GetIPProperties();
            sb.AppendLine($"Name: {adapter.Name}\nDescription: {adapter.Description}\nType: {adapter.NetworkInterfaceType}\nStatus: {adapter.OperationalStatus}\nLink speed: {adapter.Speed / 1000000.0:F1} Mbps");
            sb.AppendLine("Addresses: " + string.Join(", ", ip.UnicastAddresses.Select(a => a.Address.ToString())));
            sb.AppendLine("Gateways: " + string.Join(", ", ip.GatewayAddresses.Select(a => a.Address.ToString())));
            sb.AppendLine("DNS: " + string.Join(", ", ip.DnsAddresses.Select(a => a.ToString())));
            sb.AppendLine(new string('-',64));
        }
        _output.Text = sb.ToString(); _status.Text = "Local adapter inventory refreshed.";
    }
    private async Task ProbeAsync()
    {
        var host = _host.Text.Trim();
        if (host.Length is < 1 or > 253 || host.Any(char.IsWhiteSpace)) { _status.Text = "Enter a valid hostname or IP address."; return; }
        _cts?.Cancel(); _cts?.Dispose(); _cts = new CancellationTokenSource();
        var token = _cts.Token; _ping.IsEnabled = false;
        _status.Text = "Running four ICMP probes...";
        var results = new System.Collections.Generic.List<long>(); int lost = 0;
        try
        {
            using var ping = new Ping();
            for (int i = 0; i < 4; i++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var reply = await ping.SendPingAsync(host, 1200);
                    if (reply.Status == IPStatus.Success) results.Add(reply.RoundtripTime); else lost++;
                }
                catch (PingException) { lost++; }
            }
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"NETWORK QUALITY CHECK: {host}");
            sb.AppendLine($"Sent: 4 | Received: {results.Count} | Lost: {lost} ({lost * 25}%)");
            if (results.Count > 0)
            {
                sb.AppendLine($"Latency: min {results.Min()} ms | average {results.Average():F1} ms | max {results.Max()} ms");
                if (results.Count > 1)
                    sb.AppendLine($"Jitter estimate (mean successive latency difference): {results.Zip(results.Skip(1), (a,b) => Math.Abs(b-a)).Average():F1} ms");
            }
            sb.AppendLine("Note: ICMP may be blocked by the destination or network. Results are a short sample, not continuous monitoring.");
            _output.Text = sb.ToString(); _status.Text = "Quality check complete.";
        }
        catch (OperationCanceledException) { _status.Text = "Probe cancelled."; }
        catch (Exception ex) { _status.Text = "Probe failed: " + ex.Message; }
        finally { _ping.IsEnabled = true; }
    }
    private void Export()
    {
        var dialog = new SaveFileDialog { Filter = "Text report (*.txt)|*.txt", FileName = $"Siam-Network-Diagnostics-{DateTime.Now:yyyyMMdd-HHmm}.txt" };
        if (dialog.ShowDialog(this) != true) return;
        try { System.IO.File.WriteAllText(dialog.FileName, $"Siam Network Monitor diagnostics | {DateTime.Now:O}\n\n{_output.Text}"); _status.Text = "Report exported."; }
        catch (Exception ex) { _status.Text = "Export failed: " + ex.Message; }
    }
}
