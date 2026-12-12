using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using SiamNetworkMonitor.Services;
using SiamNetworkMonitor.ViewModels;

namespace SiamNetworkMonitor;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly TaskbarMeterWindow _meter;
    private bool _reallyExit;
    private readonly System.Windows.Threading.DispatcherTimer _summaryTimer = new() { Interval = TimeSpan.FromSeconds(10) };

    public MainWindow()
    {
        InitializeComponent();
        InitializeNativeProcessMenu();
        _vm = new MainViewModel();
        DataContext = _vm;
        _meter = new TaskbarMeterWindow();
        _vm.TrafficUpdated += (down, up) =>
        {
            _meter.Update(down, up);
            Title = $"Down {DisplayFormatter.Rate(down)} | Up {DisplayFormatter.Rate(up)} | Siam Network Monitor";
        };
        _meter.OpenRequested += ShowDashboard;
        _meter.ExitRequested += () => { _reallyExit = true; Close(); };
        Loaded += (_, _) =>
        {
            var view = CollectionViewSource.GetDefaultView(ProcessGrid.ItemsSource);
            view.SortDescriptions.Clear();
            view.SortDescriptions.Add(new SortDescription("TotalKBps", ListSortDirection.Descending));
            // Keep the dashboard within the usable desktop so the taskbar never obscures the final rows.
          MaxHeight = SystemParameters.WorkArea.Height;
          MaxWidth = SystemParameters.WorkArea.Width;
          if (Height > MaxHeight) Height = MaxHeight;
          if (Width > MaxWidth) Width = MaxWidth;
          _meter.Show();
            var startup = Environment.GetCommandLineArgs().Any(x => x.Equals("--startup", StringComparison.OrdinalIgnoreCase));
            var settings = new SiamNetworkMonitor.Services.AppSettingsService().Load();
            if (startup && settings.StartMinimized) Dispatcher.BeginInvoke(Hide);
        };
        Closing += OnClosing;
        _summaryTimer.Tick += (_, _) => RefreshDashboardSummary();
        _summaryTimer.Start();
        Loaded += (_, _) => RefreshDashboardSummary();
    }

    private void ShowDashboard() => Dispatcher.Invoke(() => { Show(); WindowState = WindowState.Normal; Activate(); });

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_reallyExit) { e.Cancel = true; Hide(); return; }
        _summaryTimer.Stop(); _meter.Close(); _vm.Dispose();
    }
    private void PeriodButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button b && int.TryParse(b.Tag?.ToString(), out var days))
            _vm.SetPeriod(days, b.Content?.ToString() ?? "History");
    }

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export application usage history",
            Filter = "CSV file (*.csv)|*.csv",
            FileName = $"SiamNetworkMonitor-{_vm.PeriodText.Replace(" ", "-")}-{DateTime.Now:yyyyMMdd}.csv"
        };
        if (dialog.ShowDialog(this) == true)
        {
            _vm.Export(dialog.FileName);
            System.Windows.MessageBox.Show(this, $"Usage history exported to:\n{dialog.FileName}", "Export complete", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }
    }

    // Native menu uses the same proven dark rendering path as the taskbar meter.
    private readonly System.Windows.Forms.ContextMenuStrip _processMenu = new();
    private void InitializeNativeProcessMenu()
    {
        _processMenu.ShowImageMargin = false;
        _processMenu.ShowCheckMargin = false;
        _processMenu.BackColor = System.Drawing.Color.FromArgb(16, 25, 39);
        _processMenu.ForeColor = System.Drawing.Color.White;
        _processMenu.Renderer = new System.Windows.Forms.ToolStripProfessionalRenderer(new ProcessMenuColors());
        void Add(string label, Action action, bool danger = false)
        {
            var item = new System.Windows.Forms.ToolStripMenuItem(label)
            {
                ForeColor = danger ? System.Drawing.Color.FromArgb(255, 138, 128) : System.Drawing.Color.White,
                BackColor = System.Drawing.Color.FromArgb(16, 25, 39)
            };
            item.Click += (_, _) => Dispatcher.Invoke(action);
            _processMenu.Items.Add(item);
        }
        Add("Live connections and history", () => new ConnectionHistoryWindow { Owner = this }.Show());
        Add("Unified Workspace v22", () => new V22WorkspaceWindow(this).Show());
        Add("Smart Alerts & Network Health v21.2", () => new SmartHealthWindow { Owner = this }.Show());
        Add("Traffic Analytics v21.1", () => new TrafficAnalyticsWindow { Owner = this }.Show());
        Add("Intelligence Center v21", () => new V21IntelligenceWindow { Owner = this }.Show());
        Add("Network Quality Monitoring", () => new NetworkQualityWindow { Owner = this }.Show());
        Add("Network Intelligence", () => new NetworkIntelligenceWindow { Owner = this }.Show());
        Add("Copy selected process summary", CopyProcessSummary);
        Add("Export visible processes (CSV)", ExportVisibleProcessesCsv);
        Add("Reset session counters", ResetSessionCounters);
        Add("Reset table sorting (highest traffic)", ResetProcessSorting);
        Add("Show all columns", ShowAllProcessColumns);
        _processMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        Add("Process details", ShowProcessDetails);
        Add("Export visible processes (HTML)", ExportVisibleProcessesHtml);
        var columns = new System.Windows.Forms.ToolStripMenuItem("Visible columns") { ForeColor = System.Drawing.Color.White, BackColor = System.Drawing.Color.FromArgb(16,25,39) };
        columns.DropDown.BackColor = System.Drawing.Color.FromArgb(16,25,39);
        foreach (var column in ProcessGrid.Columns)
        {
            var col = column;
            var option = new System.Windows.Forms.ToolStripMenuItem(col.Header?.ToString() ?? "Column")
            {
                Checked = col.Visibility == Visibility.Visible, CheckOnClick = true,
                ForeColor = System.Drawing.Color.White, BackColor = System.Drawing.Color.FromArgb(16,25,39)
            };
            option.CheckedChanged += (_, _) => Dispatcher.Invoke(() =>
            {
                col.Visibility = option.Checked ? Visibility.Visible : Visibility.Collapsed;
                SaveVisibleColumns();
            });
            columns.DropDownItems.Add(option);
        }
        _processMenu.Items.Add(columns);
        RestoreVisibleColumns();
        _processMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        Add("View bandwidth chart", () => ViewChart_Click(this, new RoutedEventArgs()));
        _processMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        Add("End task", () => EndTask_Click(this, new RoutedEventArgs()), true);
        _processMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        Add("Open file location", () => OpenFileLocation_Click(this, new RoutedEventArgs()));
        Add("Properties", () => Properties_Click(this, new RoutedEventArgs()));
        Add("Copy executable path", () => CopyPath_Click(this, new RoutedEventArgs()));
        ProcessGrid.PreviewMouseRightButtonDown += (_, e) =>
        {
            var node = e.OriginalSource as System.Windows.DependencyObject;
            while (node != null && node is not System.Windows.Controls.DataGridRow)
                node = System.Windows.Media.VisualTreeHelper.GetParent(node);
            if (node is System.Windows.Controls.DataGridRow row)
                ProcessGrid.SelectedItem = row.Item;
        };
        ProcessGrid.PreviewMouseRightButtonUp += (_, e) =>
        {
            if (SelectedProcess == null) return;
            _processMenu.Show(System.Windows.Forms.Cursor.Position);
            e.Handled = true;
        };
        Closed += (_, _) => _processMenu.Dispose();
    }
    private void CopyProcessSummary()
    {
        var row = SelectedProcess;
        if (row == null) return;
        System.Windows.Clipboard.SetText($"{row.Description} | {row.ProcessName} | PID {row.ProcessId} | Down {row.DownloadText} | Up {row.UploadText} | {row.Path}");
    }
    internal void ResetSessionCountersWithoutConfirmation() => _vm.ResetSessionCounters();
    internal void ResetSessionCounters()
    {
        if (System.Windows.MessageBox.Show(this,
            "Reset the current session download/upload counters for the dashboard and applications?\n\nHistorical usage and saved reports will NOT be deleted.",
            "Reset session counters", System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No)
            != System.Windows.MessageBoxResult.Yes) return;
        _vm.ResetSessionCounters();
    }
    private void ResetProcessSorting()
    {
        var view = CollectionViewSource.GetDefaultView(ProcessGrid.ItemsSource);
        if (view == null) return;
        view.SortDescriptions.Clear();
        view.SortDescriptions.Add(new SortDescription("TotalKBps", ListSortDirection.Descending));
        foreach (var column in ProcessGrid.Columns) column.SortDirection = null;
    }
    private void ShowAllProcessColumns()
    {
        foreach (var column in ProcessGrid.Columns) column.Visibility = Visibility.Visible;
        SaveVisibleColumns();
        var submenu = _processMenu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().FirstOrDefault(x => x.Text == "Visible columns");
        if (submenu != null)
            foreach (System.Windows.Forms.ToolStripMenuItem item in submenu.DropDownItems) item.Checked = true;
    }
    private void ExportVisibleProcessesCsv()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV file (*.csv)|*.csv", FileName = $"SiamNetworkMonitor-Processes-{DateTime.Now:yyyyMMdd-HHmm}.csv"
        };
        if (dialog.ShowDialog(this) != true) return;
        static string Csv(object? value) => "\"" + (value?.ToString() ?? "").Replace("\"", "\"\"") + "\"";
        try
        {
            var view = CollectionViewSource.GetDefaultView(ProcessGrid.ItemsSource);
            var rows = view.Cast<ProcessRowViewModel>().ToList();
            var lines = new List<string> { "Application,Process,PID,Publisher,Signature,Download KBps,Upload KBps,History download,History upload,Executable" };
            foreach (var row in rows)
                lines.Add(string.Join(",", new[] { Csv(row.Description), Csv(row.ProcessName), Csv(row.ProcessId), Csv(row.Publisher), Csv(row.SignedText), Csv(row.DownloadKBps), Csv(row.UploadKBps), Csv(row.HistoryDownloadText), Csv(row.HistoryUploadText), Csv(row.Path) }));
            System.IO.File.WriteAllLines(dialog.FileName, lines, new System.Text.UTF8Encoding(true));
            System.Windows.MessageBox.Show(this, $"Exported {rows.Count} visible processes.", "CSV export complete");
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(this, ex.Message, "CSV export failed"); }
    }
    private string ColumnPreferencesPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SiamNetworkMonitor", "visible-columns.txt");
    private void SaveVisibleColumns()
    {
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ColumnPreferencesPath)!);
            System.IO.File.WriteAllLines(ColumnPreferencesPath, ProcessGrid.Columns
                .Where(c => c.Visibility != Visibility.Visible).Select(c => c.Header?.ToString() ?? ""));
        }
        catch { /* Display preferences must never interrupt monitoring. */ }
    }
    private void RestoreVisibleColumns()
    {
        try
        {
            if (!System.IO.File.Exists(ColumnPreferencesPath)) return;
            var hidden = System.IO.File.ReadAllLines(ColumnPreferencesPath).ToHashSet(StringComparer.Ordinal);
            foreach (var c in ProcessGrid.Columns)
                c.Visibility = hidden.Contains(c.Header?.ToString() ?? "") ? Visibility.Collapsed : Visibility.Visible;
            var submenu = _processMenu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>()
                .FirstOrDefault(x => x.Text == "Visible columns");
            if (submenu != null)
                foreach (System.Windows.Forms.ToolStripMenuItem option in submenu.DropDownItems)
                    option.Checked = !hidden.Contains(option.Text ?? "");
        }
        catch { }
    }
    private void ShowProcessDetails()
    {
        var row = SelectedProcess;
        if (row == null) return;
        var text = $"Application: {row.Description}\nProcess: {row.ProcessName}\nPID: {row.ProcessId}\nPublisher: {row.Publisher}\nSignature: {row.SignedText}\nExecutable: {row.Path}\nDownload: {row.DownloadText}\nUpload: {row.UploadText}\nHistory download: {row.HistoryDownloadText}\nHistory upload: {row.HistoryUploadText}";
        System.Windows.MessageBox.Show(this, text, "Process details", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
    }
    private void ExportVisibleProcessesHtml()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "HTML report (*.html)|*.html", FileName = $"SiamNetworkMonitor-Processes-{DateTime.Now:yyyyMMdd-HHmm}.html"
        };
        if (dialog.ShowDialog(this) != true) return;
        static string Esc(object? value) => System.Net.WebUtility.HtmlEncode(value?.ToString() ?? "");
        var rows = CollectionViewSource.GetDefaultView(ProcessGrid.ItemsSource).Cast<ProcessRowViewModel>().ToList();
        var html = new System.Text.StringBuilder();
        html.Append("<!doctype html><html><head><meta charset='utf-8'><title>Siam Network Monitor</title><style>body{font:14px Segoe UI,Arial;background:#101927;color:white;padding:24px}table{border-collapse:collapse;width:100%}td,th{padding:10px;border-bottom:1px solid #345;text-align:left}th{background:#19334d}tr:nth-child(even){background:#18334b}</style></head><body>");
        html.Append($"<h1>Siam Network Monitor</h1><p>Generated {Esc(DateTime.Now)} | {rows.Count} visible processes</p><table><tr><th>Application</th><th>Process</th><th>PID</th><th>Publisher</th><th>Signature</th><th>Download</th><th>Upload</th><th>History total</th></tr>");
        foreach (var row in rows)
            html.Append($"<tr><td>{Esc(row.Description)}</td><td>{Esc(row.ProcessName)}</td><td>{row.ProcessId}</td><td>{Esc(row.Publisher)}</td><td>{Esc(row.SignedText)}</td><td>{Esc(row.DownloadText)}</td><td>{Esc(row.UploadText)}</td><td>{Esc(row.HistoryTotalText)}</td></tr>");
        html.Append("</table></body></html>");
        System.IO.File.WriteAllText(dialog.FileName, html.ToString(), System.Text.Encoding.UTF8);
        System.Windows.MessageBox.Show(this, "HTML report exported successfully.", "Export complete");
    }

    private sealed class ProcessMenuColors : System.Windows.Forms.ProfessionalColorTable
    {
        private static readonly System.Drawing.Color Base = System.Drawing.Color.FromArgb(16,25,39);
        private static readonly System.Drawing.Color Hover = System.Drawing.Color.FromArgb(35,67,101);
        public override System.Drawing.Color ToolStripDropDownBackground => Base;
        public override System.Drawing.Color ImageMarginGradientBegin => Base;
        public override System.Drawing.Color ImageMarginGradientMiddle => Base;
        public override System.Drawing.Color ImageMarginGradientEnd => Base;
        public override System.Drawing.Color MenuItemSelected => Hover;
        public override System.Drawing.Color MenuItemSelectedGradientBegin => Hover;
        public override System.Drawing.Color MenuItemSelectedGradientEnd => Hover;
        public override System.Drawing.Color MenuItemBorder => Hover;
        public override System.Drawing.Color MenuBorder => System.Drawing.Color.FromArgb(70,95,120);
        public override System.Drawing.Color SeparatorDark => System.Drawing.Color.FromArgb(70,95,120);
        public override System.Drawing.Color SeparatorLight => Base;
    }

    private SiamNetworkMonitor.ViewModels.ProcessRowViewModel? SelectedProcess => ProcessGrid.SelectedItem as SiamNetworkMonitor.ViewModels.ProcessRowViewModel;
    private void OpenFileLocation_Click(object sender, RoutedEventArgs e)
    {
        var row=SelectedProcess;if(row is null||!row.HasPath)return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{row.Path}\""){UseShellExecute=true});
    }
    private void Properties_Click(object sender, RoutedEventArgs e)
    {
        var row=SelectedProcess;if(row is null||!row.HasPath)return;
        var info=new System.Diagnostics.ProcessStartInfo("rundll32.exe", $"shell32.dll,ShellExec_RunDLL properties \"{row.Path}\""){UseShellExecute=true};
        System.Diagnostics.Process.Start(info);
    }
    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        var row=SelectedProcess;if(row is null||!row.HasPath)return;System.Windows.Clipboard.SetText(row.Path);
    }

    private SiamNetworkMonitor.ViewModels.AlertRowViewModel? SelectedAlert => AlertsGrid.SelectedItem as SiamNetworkMonitor.ViewModels.AlertRowViewModel;
    private void AcknowledgeAlert_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedAlert is not null) _vm.Acknowledge(SelectedAlert.Id);
    }
    private void ResolveAlert_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedAlert is not null) _vm.Resolve(SelectedAlert.Id);
    }
    private void ClearAlerts_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show(this,"Clear all alert history?","Siam Network Monitor",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question)==System.Windows.MessageBoxResult.Yes)
            _vm.ClearAlertHistory();
    }

    private void EditRules_Click(object sender, RoutedEventArgs e)
    {
        var store = new SiamNetworkMonitor.Services.AlertRuleStore();
        var dialog = new AlertRuleEditorWindow(store, _vm.GetRules()) { Owner = this };
        if (dialog.ShowDialog() == true) _vm.ReplaceRules(dialog.Rules);
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dialog=new SettingsWindow(new SiamNetworkMonitor.Services.AppSettingsService()){Owner=this};
        dialog.ShowDialog();
    }

    private void ApplicationSearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => RefreshProcessFilter();
    private void ActiveOnlyBox_Changed(object sender, RoutedEventArgs e) => RefreshProcessFilter();
    private void RefreshProcessFilter()
    {
        if (ProcessGrid.ItemsSource is null) return;
        var view=CollectionViewSource.GetDefaultView(ProcessGrid.ItemsSource);
        var query=ApplicationSearchBox?.Text?.Trim() ?? "";
        var activeOnly=ActiveOnlyBox?.IsChecked==true;
        view.Filter=item =>
        {
            if(item is not SiamNetworkMonitor.ViewModels.ProcessRowViewModel row)return false;
            if(activeOnly && row.DownloadKBps<=0 && row.UploadKBps<=0)return false;
            if(query.Length==0)return true;
            return row.Description.Contains(query,StringComparison.OrdinalIgnoreCase)
                || row.ProcessName.Contains(query,StringComparison.OrdinalIgnoreCase)
                || row.Publisher.Contains(query,StringComparison.OrdinalIgnoreCase)
                || row.Path.Contains(query,StringComparison.OrdinalIgnoreCase);
        };
        view.Refresh();
    }
    private void PauseButton_Click(object sender, RoutedEventArgs e) => _vm.TogglePause();

    private void ViewChart_Click(object sender, RoutedEventArgs e) => OpenSelectedChart();
    private void ProcessGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenSelectedChart();
    private void OpenSelectedChart()
    {
        if (SelectedProcess is null) return;
        new ApplicationChartWindow(SelectedProcess) { Owner = this }.Show();
    }

    private void Tools_Click(object sender, RoutedEventArgs e)
    {
        new V18CenterWindow { Owner = this }.Show();
    }

    private void EndTask_Click(object sender, RoutedEventArgs e)
    {
        var row=SelectedProcess;if(row is null)return;
        if(row.ProcessId is 0 or 4 || row.ProcessId==Environment.ProcessId){System.Windows.MessageBox.Show(this,"This protected or current application process cannot be ended here.","End task blocked",System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Warning);return;}
        try
        {
            using var process=System.Diagnostics.Process.GetProcessById(row.ProcessId);string currentName=process.ProcessName+".exe";
            if(!currentName.Equals(row.ProcessName,StringComparison.OrdinalIgnoreCase)){System.Windows.MessageBox.Show(this,"The PID is now owned by another process. Refresh and try again.","PID changed",System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Warning);return;}
            string path="";try{path=process.MainModule?.FileName??"";}catch{}
            string text=$"End process tree for {row.Description}?\nPID: {row.ProcessId}\nPath: {path}\n\nUnsaved work may be lost.";
            if(System.Windows.MessageBox.Show(this,text,"End task",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Warning,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return;
            process.Kill(true);
        }
        catch(Exception ex){System.Windows.MessageBox.Show(this,ex.Message,"End task failed",System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Error);}
    }

    private void RefreshDashboardSummary()
    {
        try
        {
            using var history=new SiamNetworkMonitor.Services.UsageHistoryService();
            var today=history.Query(DateTime.Today);
            var top=today.OrderByDescending(x=>x.Value.Down+x.Value.Up).FirstOrDefault();
            SummaryTopAppText.Text=string.IsNullOrWhiteSpace(top.Key)?"No usage yet":$"{top.Key} • {SiamNetworkMonitor.Services.DisplayFormatter.Data(top.Value.Down+top.Value.Up)}";
            var limit=new SiamNetworkMonitor.Services.DataLimitService().Load();var cycle=SiamNetworkMonitor.Services.DataLimitService.GetCycle(limit.CycleStartDay);var totals=history.QueryTotals(cycle.Start,cycle.End);double total=totals.Down+totals.Up;
            SummaryCycleText.Text=limit.Enabled?$"{SiamNetworkMonitor.Services.DisplayFormatter.Data(total)} / {limit.AllowanceGB:0.##} GB":$"{SiamNetworkMonitor.Services.DisplayFormatter.Data(total)} • no limit";
            SummaryActiveText.Text=_vm.Processes.Count(x=>x.DownloadKBps>0||x.UploadKBps>0).ToString();
            SummaryAlertsText.Text=$"{_vm.Alerts.Count(x=>x.Status=="Active")} active";
        }
        catch{SummaryCycleText.Text="Unavailable";}
    }

}
