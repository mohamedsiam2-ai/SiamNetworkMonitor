using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WButton = System.Windows.Controls.Button;
using WBrushes = System.Windows.Media.Brushes;
using WColor = System.Windows.Media.Color;

namespace SiamNetworkMonitor;

/// <summary>One entry point for existing tested monitoring tools. No duplicate monitoring engine.</summary>
public sealed class V22WorkspaceWindow : Window
{
    private readonly Window _owner;
    private readonly TextBlock _status = new() { Foreground = WBrushes.LightBlue, Margin = new Thickness(0,12,0,0), TextWrapping = TextWrapping.Wrap };
    public V22WorkspaceWindow(Window owner)
    {
        _owner = owner;
        Owner = owner;
        Title = "Siam Network Monitor v22 | Unified Workspace";
        Width = 930; Height = 670; MinWidth = 660; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(WColor.FromRgb(16,25,39)); Foreground = WBrushes.White;
        var root = new DockPanel { Margin = new Thickness(22) };
        var title = new TextBlock { Text = "Network Workspace", FontSize = 30, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) };
        DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        var subtitle = new TextBlock { Text = "All monitoring and troubleshooting tools in one place", Foreground = WBrushes.LightGray, Margin = new Thickness(0,0,0,20) };
        DockPanel.SetDock(subtitle, Dock.Top); root.Children.Add(subtitle);
        DockPanel.SetDock(_status, Dock.Bottom); root.Children.Add(_status);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var cards = new WrapPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        Add(cards,"Network Health","Connectivity, gateway, DNS, packet loss, alerts and incident history", () => new SmartHealthWindow());
        Add(cards,"Traffic Analytics","Recorded application usage, trends, forecasts and reports", () => new TrafficAnalyticsWindow());
        Add(cards,"Connections & History","Current TCP/UDP endpoints and session observations", () => new ConnectionHistoryWindow());
        Add(cards,"Intelligence Center","Persistent connection observations, network changes and rankings", () => new V21IntelligenceWindow());
        Add(cards,"Quality Monitoring","Live latency, loss, jitter and quality samples", () => new NetworkQualityWindow());
        Add(cards,"Network Diagnostics","Adapter information and on-demand network tests", () => new NetworkIntelligenceWindow());
        Add(cards,"Existing Tools","Open the established tools and diagnostics center", () => new V18CenterWindow());
        scroll.Content = cards; root.Children.Add(scroll);
        Content = root;
        _status.Text = "Optional probes and alerts retain their existing settings. No new background monitoring is started by opening this workspace.";
    }
    private void Add(WrapPanel panel, string name, string description, Func<Window> create)
    {
        var button = new WButton { Width = 270, Height = 115, Margin = new Thickness(0,0,14,14), Padding = new Thickness(16),
            Background = new SolidColorBrush(WColor.FromRgb(28,53,77)), BorderBrush = new SolidColorBrush(WColor.FromRgb(58,98,132)), BorderThickness = new Thickness(1) };
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = name, Foreground = WBrushes.White, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,7) });
        content.Children.Add(new TextBlock { Text = description, Foreground = WBrushes.LightGray, TextWrapping = TextWrapping.Wrap, FontSize = 12 });
        button.Content = content;
        button.Click += (_,_) =>
        {
            try { var window = create(); window.Owner = _owner; window.Show(); _status.Text = name + " opened."; }
            catch (Exception ex) { _status.Text = "Unable to open " + name + ": " + ex.Message; }
        };
        panel.Children.Add(button);
    }
}
