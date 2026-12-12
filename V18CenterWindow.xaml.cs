using System.Diagnostics;using System.Windows;using System.Windows.Data;using SiamNetworkMonitor.Services;
namespace SiamNetworkMonitor;
public partial class V18CenterWindow:Window
{
 readonly V18UiSettingsService _uiStore=new();readonly DiagnosticsExportService _diagnosticsExport=new();V18UiSettings _ui=new();readonly DataLimitService _limits=new();readonly ConnectionInspectorService _connections=new();readonly DiagnosticsService _diagnostics=new();readonly DataLimitNotificationService _limitNotifier=new();readonly System.Windows.Threading.DispatcherTimer _refreshTimer=new();System.Threading.CancellationTokenSource? _connectionCts;IReadOnlyList<ConnectionRow> _connectionRows=[];DateTime _scanStarted;int _historyDays=7;
 public V18CenterWindow(){InitializeComponent();InitializeConnectionMenu();InstalledVersionText.Text=$"Installed version: {GetType().Assembly.GetName().Version}";_refreshTimer.Tick+=async(_,_)=>await RefreshConnectionsAsync();Loaded+=V18CenterWindow_Loaded;Closing+=(_,_)=>SaveUiState();Closed+=(_,_)=>{_refreshTimer.Stop();_connectionCts?.Cancel();_connectionCts?.Dispose();_limitNotifier.Dispose();_connectionMenu.Dispose();};}
 private void ResetCounters_Click(object sender,RoutedEventArgs e)
 {
  var answer=System.Windows.MessageBox.Show(this,
   "Reset the displayed billing-cycle usage (Used, Remaining, Forecast, Down and Up) to zero?\n\nHistorical usage and saved reports will NOT be deleted. The reset is saved and new usage will accumulate from zero.",
   "Reset data-limit cycle counters",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No);
  if(answer!=MessageBoxResult.Yes)return;
  try
  {
   var settings=_limits.Load();
   var cycle=DataLimitService.GetCycle(settings.CycleStartDay);
   using var history=new UsageHistoryService();
   var totals=history.QueryTotals(cycle.Start,cycle.End);
   _limits.ResetDisplayedCycle(settings,totals.Down,totals.Up);
   if(Owner is MainWindow dashboard)dashboard.ResetSessionCountersWithoutConfirmation();
   LoadLimit();
  }
  catch(Exception ex){System.Windows.MessageBox.Show(this,ex.Message,"Reset failed",MessageBoxButton.OK,MessageBoxImage.Error);}
 }
 private readonly System.Windows.Forms.ContextMenuStrip _connectionMenu = new();
 private void InitializeConnectionMenu()
 {
  var dark = System.Drawing.Color.FromArgb(16,25,39);
  _connectionMenu.ShowImageMargin=false;
  _connectionMenu.ShowCheckMargin=false;
  _connectionMenu.BackColor=dark;
  _connectionMenu.ForeColor=System.Drawing.Color.White;
  _connectionMenu.Renderer=new System.Windows.Forms.ToolStripProfessionalRenderer(new ConnectionMenuColors());
  void Add(string label,Action action,bool danger=false)
  {
   var item=new System.Windows.Forms.ToolStripMenuItem(label)
   {
    BackColor=dark,
    ForeColor=danger?System.Drawing.Color.FromArgb(255,138,128):System.Drawing.Color.White
   };
   item.Click+=(_,_)=>Dispatcher.Invoke(action);
   _connectionMenu.Items.Add(item);
  }
  Add("Copy remote endpoint",()=>CopyRemote_Click(this,new RoutedEventArgs()));
  Add("Open file location",()=>ConnectionOpenLocation_Click(this,new RoutedEventArgs()));
  _connectionMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
  Add("End task",()=>ConnectionEndTask_Click(this,new RoutedEventArgs()),true);
  ConnectionsGrid.PreviewMouseRightButtonDown+=(_,e)=>
  {
   var node=e.OriginalSource as DependencyObject;
   while(node!=null && node is not System.Windows.Controls.DataGridRow)
   {
    if(node is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D)
     node=System.Windows.Media.VisualTreeHelper.GetParent(node);
    else break;
   }
   if(node is System.Windows.Controls.DataGridRow row) ConnectionsGrid.SelectedItem=row.Item;
  };
  ConnectionsGrid.PreviewMouseRightButtonUp+=(_,e)=>
  {
   if(SelectedConnection==null)return;
   _connectionMenu.Show(System.Windows.Forms.Cursor.Position);
   e.Handled=true;
  };
 }
 private sealed class ConnectionMenuColors:System.Windows.Forms.ProfessionalColorTable
 {
  private static readonly System.Drawing.Color Base=System.Drawing.Color.FromArgb(16,25,39);
  private static readonly System.Drawing.Color Hover=System.Drawing.Color.FromArgb(35,67,101);
  public override System.Drawing.Color ToolStripDropDownBackground=>Base;
  public override System.Drawing.Color ImageMarginGradientBegin=>Base;
  public override System.Drawing.Color ImageMarginGradientMiddle=>Base;
  public override System.Drawing.Color ImageMarginGradientEnd=>Base;
  public override System.Drawing.Color MenuItemSelected=>Hover;
  public override System.Drawing.Color MenuItemSelectedGradientBegin=>Hover;
  public override System.Drawing.Color MenuItemSelectedGradientEnd=>Hover;
  public override System.Drawing.Color MenuItemBorder=>Hover;
  public override System.Drawing.Color MenuBorder=>System.Drawing.Color.FromArgb(70,95,120);
  public override System.Drawing.Color SeparatorDark=>System.Drawing.Color.FromArgb(70,95,120);
  public override System.Drawing.Color SeparatorLight=>Base;
 }
 async void V18CenterWindow_Loaded(object sender,RoutedEventArgs e)
 {
  // Show the window immediately. Load only the lightweight summary synchronously.
  RestoreUiState();LoadLimit();RefreshDiagnostics();LoadHistory(_historyDays);ConnectionStatusText.Text="Loading connections in background...";await RefreshConnectionsAsync();
 }
 static string Data(double kb)=>DisplayFormatter.Data(kb);
 void RestoreUiState(){_ui=_uiStore.Load();Width=_ui.Width;Height=_ui.Height;if(!double.IsNaN(_ui.Left)&&!double.IsNaN(_ui.Top)){Left=_ui.Left;Top=_ui.Top;}CenterTabs.SelectedIndex=Math.Clamp(_ui.SelectedTab,0,CenterTabs.Items.Count-1);ConnectionSearchBox.Text=_ui.ConnectionSearch;_historyDays=_ui.HistoryDays is 1 or 7 or 30?_ui.HistoryDays:7;int[] seconds={0,2,5,10};int index=Array.IndexOf(seconds,_ui.RefreshSeconds);RefreshIntervalBox.SelectedIndex=index<0?0:index;}
 void SaveUiState(){_ui.SelectedTab=CenterTabs.SelectedIndex;_ui.Left=Left;_ui.Top=Top;_ui.Width=ActualWidth;_ui.Height=ActualHeight;_ui.ConnectionSearch=ConnectionSearchBox.Text;_ui.RefreshSeconds=RefreshIntervalBox.SelectedItem is System.Windows.Controls.ComboBoxItem i&&int.TryParse(i.Tag?.ToString(),out int sec)?sec:0;_ui.HistoryDays=_historyDays;_uiStore.Save(_ui);}
 void CenterTabs_SelectionChanged(object s,System.Windows.Controls.SelectionChangedEventArgs e){if(IsLoaded)SaveUiState();}
 void LoadLimit(){var settings=_limits.Load();AllowanceBox.Text=settings.AllowanceGB.ToString("0.##");CycleDayBox.Text=settings.CycleStartDay.ToString();LimitEnabledBox.IsChecked=settings.Enabled;LimitNotificationsBox.IsChecked=settings.NotificationsEnabled;var cycle=DataLimitService.GetCycle(settings.CycleStartDay);using var history=new UsageHistoryService();var totals=history.QueryTotals(cycle.Start,cycle.End);var shown=DataLimitService.DisplayedTotals(settings,cycle.Start,totals.Down,totals.Up);var snap=new DataLimitSnapshot(cycle.Start,cycle.End,shown.Down,shown.Up,settings.AllowanceGB*1024*1024);UsedText.Text=Data(snap.TotalKB);RemainingText.Text=Data(snap.RemainingKB);ForecastText.Text=(settings.ResetCycleStart==cycle.Start && (DateTime.Now-settings.ResetAt).TotalDays<2)||snap.ElapsedDays<2?"Collecting data":Data(snap.ForecastKB);UsageProgress.Value=Math.Min(100,snap.Percent);string forecast=snap.ElapsedDays<2?"Collecting data":snap.ForecastKB>snap.AllowanceKB?"Projected over limit":snap.ForecastKB>snap.AllowanceKB*.85?"Near limit":"On track";PercentText.Text=$"{snap.Percent:F1}% used • {forecast}";CycleText.Text=$"Cycle: {cycle.Start:dd MMM yyyy} to {cycle.End.AddDays(-1):dd MMM yyyy} • Down {Data(snap.DownloadKB)} • Up {Data(snap.UploadKB)}"+(settings.ResetCycleStart==cycle.Start?" • Reset baseline active":"");EvaluateLimitNotification(settings,snap,cycle.Start);}
 void EvaluateLimitNotification(DataLimitSettings settings,DataLimitSnapshot snap,DateTime cycleStart){if(!settings.Enabled||!settings.NotificationsEnabled)return;string key=cycleStart.ToString("yyyy-MM-dd");if(settings.LastNotifiedCycle!=key){settings.LastNotifiedCycle=key;settings.HighestNotifiedThreshold=0;}int crossed=settings.NotificationThresholds.Where(x=>x<=snap.Percent).DefaultIfEmpty(0).Max();if(crossed>settings.HighestNotifiedThreshold){settings.HighestNotifiedThreshold=crossed;_limits.Save(settings);_limitNotifier.Show($"Data limit: {crossed}% used",$"Current cycle usage is {Data(snap.TotalKB)} of {settings.AllowanceGB:0.##} GB. Remaining: {Data(snap.RemainingKB)}.");}}
 void SaveLimit_Click(object s,RoutedEventArgs e){if(!double.TryParse(AllowanceBox.Text,out var a)||a<=0||!int.TryParse(CycleDayBox.Text,out var d)||d<1||d>28){System.Windows.MessageBox.Show(this,"Use an allowance above 0 GB and a cycle day from 1 to 28.","Data limit",System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Warning);return;}var current=_limits.Load();current.Enabled=LimitEnabledBox.IsChecked==true;current.NotificationsEnabled=LimitNotificationsBox.IsChecked==true;current.AllowanceGB=a;current.CycleStartDay=d;_limits.Save(current);LoadLimit();}
 async void RefreshConnections_Click(object s,RoutedEventArgs e)=>await RefreshConnectionsAsync();
 async Task RefreshConnectionsAsync()
 {
  _connectionCts?.Cancel();_connectionCts?.Dispose();_connectionCts=new();var token=_connectionCts.Token;_scanStarted=DateTime.UtcNow;
  try
  {
   ConnectionStatusText.Text="Loading connections in background...";
   var rows=await Task.Run(()=>{token.ThrowIfCancellationRequested();return _connections.GetConnections();},token);
   token.ThrowIfCancellationRequested();var selected=(ConnectionsGrid.SelectedItem as ConnectionRow)?.RemoteEndpoint;_connectionRows=rows;ConnectionsGrid.ItemsSource=_connectionRows;ApplyConnectionFilter();if(selected is not null)ConnectionsGrid.SelectedItem=_connectionRows.FirstOrDefault(x=>x.RemoteEndpoint==selected);ConnectionStatusText.Text=$"{_connectionRows.Count} endpoints • refreshed in {(DateTime.UtcNow-_scanStarted).TotalMilliseconds:F0} ms";
  }
  catch(OperationCanceledException){}
  catch(Exception ex){ConnectionStatusText.Text="Unable to read connections: "+ex.Message;}
 }
 void ConnectionSearchBox_TextChanged(object s,System.Windows.Controls.TextChangedEventArgs e)=>ApplyConnectionFilter();void ApplyConnectionFilter(){if(ConnectionsGrid.ItemsSource is null)return;string q=ConnectionSearchBox?.Text?.Trim()??"";var view=CollectionViewSource.GetDefaultView(ConnectionsGrid.ItemsSource);view.Filter=o=>o is ConnectionRow r&&(q.Length==0||r.ProcessName.Contains(q,StringComparison.OrdinalIgnoreCase)||r.Description.Contains(q,StringComparison.OrdinalIgnoreCase)||r.Publisher.Contains(q,StringComparison.OrdinalIgnoreCase)||r.LocalEndpoint.Contains(q,StringComparison.OrdinalIgnoreCase)||r.RemoteEndpoint.Contains(q,StringComparison.OrdinalIgnoreCase)||r.PidText.Contains(q,StringComparison.OrdinalIgnoreCase));view.Refresh();}
 ConnectionRow? SelectedConnection=>ConnectionsGrid.SelectedItem as ConnectionRow;void CopyRemote_Click(object s,RoutedEventArgs e){if(SelectedConnection is { } r)System.Windows.Clipboard.SetText(r.RemoteEndpoint);}void ConnectionOpenLocation_Click(object s,RoutedEventArgs e){if(SelectedConnection is { ExecutablePath.Length:>0 } r)Process.Start(new ProcessStartInfo("explorer.exe",$"/select,\"{r.ExecutablePath}\""){UseShellExecute=true});}void ConnectionsGrid_MouseDoubleClick(object s,System.Windows.Input.MouseButtonEventArgs e)=>ConnectionOpenLocation_Click(s,e);void ConnectionEndTask_Click(object s,RoutedEventArgs e)
 {
  var r=SelectedConnection;if(r is null)return;int ownPid=Environment.ProcessId;
  if(r.ProcessId is 0 or 4||r.ProcessId==ownPid){System.Windows.MessageBox.Show(this,"This protected or current application process cannot be ended here.","End task blocked",System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Warning);return;}
  try
  {
   using var process=Process.GetProcessById(r.ProcessId);string currentName=process.ProcessName+".exe";
   if(!currentName.Equals(r.ProcessName,StringComparison.OrdinalIgnoreCase)){System.Windows.MessageBox.Show(this,"The PID is now owned by a different process. Refresh the list and try again.","PID changed",System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Warning);return;}
   string path="";try{path=process.MainModule?.FileName??"";}catch{}
   string confirmation = $"End process tree for {r.Description}?\nPID: {r.ProcessId}\nPath: {path}\n\nUnsaved work may be lost.";
   if(System.Windows.MessageBox.Show(this,confirmation,"End task",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Warning,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return;
   process.Kill(true);_ = RefreshConnectionsAsync();
  }
  catch(Exception ex){System.Windows.MessageBox.Show(this,ex.Message,"End task failed",System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Error);}
 }
 void OpenReleases_Click(object s,RoutedEventArgs e)=>Process.Start(new ProcessStartInfo("https://github.com/mohamedsiam2-ai/SiamNetworkMonitor/releases"){UseShellExecute=true});
 void RefreshIntervalBox_SelectionChanged(object s,System.Windows.Controls.SelectionChangedEventArgs e){if(RefreshIntervalBox.SelectedItem is not System.Windows.Controls.ComboBoxItem item||!int.TryParse(item.Tag?.ToString(),out int seconds))return;_refreshTimer.Stop();if(seconds>0){_refreshTimer.Interval=TimeSpan.FromSeconds(seconds);_refreshTimer.Start();}}
 void TestLimitNotification_Click(object s,RoutedEventArgs e)=>_limitNotifier.Show("Siam Network Monitor test","Data-limit notifications are working. Real thresholds remain disabled until enabled in Data Limit settings.");
 void RefreshDiagnostics_Click(object s,RoutedEventArgs e)=>RefreshDiagnostics();void RefreshDiagnostics()=>DiagnosticsBox.Text=_diagnostics.BuildReport();void CopyDiagnostics_Click(object s,RoutedEventArgs e)=>System.Windows.Clipboard.SetText(DiagnosticsBox.Text);void ExportDiagnostics_Click(object s,RoutedEventArgs e){var dialog=new Microsoft.Win32.SaveFileDialog{Title="Export sanitized diagnostics",Filter="ZIP archive (*.zip)|*.zip",FileName=$"SiamNetworkMonitor-Diagnostics-{DateTime.Now:yyyyMMdd-HHmm}.zip"};if(dialog.ShowDialog(this)==true){_diagnosticsExport.Export(dialog.FileName,DiagnosticsBox.Text);System.Windows.MessageBox.Show(this,"Sanitized diagnostics were exported successfully.","Diagnostics",System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Information);}}
 void HistoryPeriod_Click(object s,RoutedEventArgs e){if(s is System.Windows.Controls.Button b&&int.TryParse(b.Tag?.ToString(),out var days)){_historyDays=days;LoadHistory(days);SaveUiState();}}void LoadHistory(int days){using var h=new UsageHistoryService();DateTime since=days==1?DateTime.Today:DateTime.Now.AddDays(-days);var b=h.QueryBuckets(since);var g=(days==1?b.GroupBy(x=>x.Hour):b.GroupBy(x=>x.Hour.Date)).Select(x=>(Time:x.Key,Down:x.Sum(y=>y.DownloadKB),Up:x.Sum(y=>y.UploadKB))).OrderBy(x=>x.Time).ToList();HistoryChart.SetPoints(g);var top=b.GroupBy(x=>x.Application,StringComparer.OrdinalIgnoreCase).Select(x=>new HistoryAppRow(x.Key,x.Sum(y=>y.DownloadKB),x.Sum(y=>y.UploadKB))).OrderByDescending(x=>x.TotalKB).Take(10).ToList();TopAppsGrid.ItemsSource=top;HistoryStatusText.Text=$"{(days==1?"Today":$"Last {days} days")} • {g.Count} points • Top {top.Count} apps";}sealed record HistoryAppRow(string Application,double DownloadKB,double UploadKB){public double TotalKB=>DownloadKB+UploadKB;public string Download=>DisplayFormatter.Data(DownloadKB);public string Upload=>DisplayFormatter.Data(UploadKB);public string Total=>DisplayFormatter.Data(TotalKB);}
}
