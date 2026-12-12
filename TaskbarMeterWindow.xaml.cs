using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using SiamNetworkMonitor.Services;

namespace SiamNetworkMonitor;

public partial class TaskbarMeterWindow : Window
{
    private readonly string _settingsPath=System.IO.Path.Combine(AppContext.BaseDirectory,"meter-settings.json");
    private readonly DispatcherTimer _attachTimer;
    private System.Windows.Point _dragStart; private double _startLeft,_startTop,_startWidth; private bool _dragging,_resizing,_resizeFromLeft,_moved,_locked; private string _layout="Wide"; private double _fontSize=16; private int _meterOpacity=100; private bool _showLatency; private bool _latencyBusy; private readonly DispatcherTimer _latencyTimer = new() { Interval = TimeSpan.FromSeconds(5) }; private IntPtr _lastTaskbar; private bool _hiddenForFullscreen;
    public event Action? OpenRequested; public event Action? ExitRequested;

    public TaskbarMeterWindow()
    {
        InitializeComponent();
        Loaded+=(_,_)=>{LoadSettings();ApplyToolWindowStyle();AttachToTaskbarOwner();};
        MouseLeftButtonDown+=OnDown; MouseMove+=OnMove; MouseLeftButtonUp+=OnUp; MouseLeave+=OnMouseLeave;
        BuildMenu();
        _latencyTimer.Tick += async (_,_) => await UpdateLatencyAsync();
        MouseRightButtonUp += (_, e) => { _meterMenu.Show(System.Windows.Forms.Cursor.Position); e.Handled = true; };
        _attachTimer=new(){Interval=TimeSpan.FromMilliseconds(500)}; _attachTimer.Tick+=(_,_)=>{AttachToTaskbarOwner();UpdateFullscreenVisibility();}; _attachTimer.Start(); Closed+=(_,_)=>{_attachTimer.Stop();_latencyTimer.Stop();_meterMenu.Dispose();};
    }

    // Native WinForms menus avoid the WPF submenu's unthemed white popup gutter.
    private readonly System.Windows.Forms.ContextMenuStrip _meterMenu = new();
    private System.Windows.Forms.ToolStripMenuItem? _lockMenu;
    private System.Windows.Forms.ToolStripMenuItem? _wideMenu;
    private System.Windows.Forms.ToolStripMenuItem? _compactMenu;
    private void BuildMenu()
    {
        _meterMenu.ShowImageMargin = false;
        _meterMenu.ShowCheckMargin = true;
        _meterMenu.BackColor = System.Drawing.Color.FromArgb(16, 25, 39);
        _meterMenu.ForeColor = System.Drawing.Color.White;
        _meterMenu.Renderer = new System.Windows.Forms.ToolStripProfessionalRenderer(new DarkMenuColors());
        System.Windows.Forms.ToolStripMenuItem Item(string text, Action action)
        {
            var item = new System.Windows.Forms.ToolStripMenuItem(text);
            item.ForeColor = System.Drawing.Color.White;
            item.BackColor = System.Drawing.Color.FromArgb(16, 25, 39);
            item.Click += (_, _) => Dispatcher.Invoke(action);
            return item;
        }
        _meterMenu.Items.Add(Item("Open dashboard", () => OpenRequested?.Invoke()));
        var layout = new System.Windows.Forms.ToolStripMenuItem("Meter layout");
        _wideMenu = Item("Wide", () => SetLayout("Wide"));
        _compactMenu = Item("Compact", () => SetLayout("Compact"));
        layout.ForeColor = System.Drawing.Color.White;
        layout.DropDown.BackColor = System.Drawing.Color.FromArgb(16, 25, 39);
        layout.DropDown.ForeColor = System.Drawing.Color.White;
        layout.DropDownItems.Add(_wideMenu);
        layout.DropDownItems.Add(_compactMenu);
        _meterMenu.Items.Add(layout);
        var font = new System.Windows.Forms.ToolStripMenuItem("Text size");
        font.ForeColor = System.Drawing.Color.White;
        font.DropDown.BackColor = System.Drawing.Color.FromArgb(16, 25, 39);
        font.DropDown.ForeColor = System.Drawing.Color.White;
        foreach (var n in new[] { 14d, 16d, 18d, 20d })
        {
            var size = n;
            font.DropDownItems.Add(Item($"{n:0} pt", () => SetFont(size)));
        }
        _meterMenu.Items.Add(font);
        var transparency = new System.Windows.Forms.ToolStripMenuItem("Meter transparency")
        {
            ForeColor = System.Drawing.Color.White,
            BackColor = System.Drawing.Color.FromArgb(16,25,39)
        };
        transparency.DropDown.BackColor = System.Drawing.Color.FromArgb(16,25,39);
        transparency.DropDown.ForeColor = System.Drawing.Color.White;
        foreach (var percent in new[] { 100, 90, 75, 60, 40, 20 })
        {
            var level = percent;
            var option = Item(percent == 100 ? "Opaque (100%)" : $"{percent}% opacity", () => SetMeterOpacity(level));
            transparency.DropDownItems.Add(option);
        }
        transparency.DropDownOpening += (_, _) =>
        {
            ApplyDarkSubmenu(transparency);
            foreach (System.Windows.Forms.ToolStripMenuItem option in transparency.DropDownItems)
            {
                var text = option.Text;
                option.Checked = text == (_meterOpacity == 100 ? "Opaque (100%)" : $"{_meterOpacity}% opacity");
            }
        };
        _meterMenu.Items.Add(transparency);
        var latency = Item("Show latency (1.1.1.1)", () => SetLatencyVisible(!_showLatency));
        latency.CheckOnClick = false;
        _meterMenu.Items.Add(latency);
        _meterMenu.Opening += (_,_) => latency.Checked = _showLatency;
        _lockMenu = Item("Lock position", () => { _locked = !_locked; SaveSettings(); });
        _meterMenu.Items.Add(_lockMenu);
        _meterMenu.Items.Add(Item("Reset meter", () => { Width = 258; PositionNearTaskbar(); SaveSettings(); }));
        _meterMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        _meterMenu.Items.Add(Item("Exit Siam Network Monitor", () => ExitRequested?.Invoke()));
        // WinForms dropdowns can inherit the OS default black text independently of the parent menu.
        layout.DropDownOpening += (_, _) => ApplyDarkSubmenu(layout);
        font.DropDownOpening += (_, _) => ApplyDarkSubmenu(font);
        _meterMenu.Opening += (_, _) =>
        {
            if (_lockMenu != null) _lockMenu.Checked = _locked;
            if (_wideMenu != null) _wideMenu.Checked = _layout == "Wide";
            if (_compactMenu != null) _compactMenu.Checked = _layout == "Compact";
        };
    }
    private static void ApplyDarkSubmenu(System.Windows.Forms.ToolStripMenuItem parent)
    {
        var bg = System.Drawing.Color.FromArgb(16, 25, 39);
        parent.DropDown.BackColor = bg;
        parent.DropDown.ForeColor = System.Drawing.Color.White;
        foreach (System.Windows.Forms.ToolStripItem child in parent.DropDownItems)
        {
            child.ForeColor = System.Drawing.Color.White;
            child.BackColor = bg;
        }
    }
    private sealed class DarkMenuColors : System.Windows.Forms.ProfessionalColorTable
    {
        private static readonly System.Drawing.Color Base = System.Drawing.Color.FromArgb(16, 25, 39);
        private static readonly System.Drawing.Color Hover = System.Drawing.Color.FromArgb(35, 67, 101);
        public override System.Drawing.Color ToolStripDropDownBackground => Base;
        public override System.Drawing.Color ImageMarginGradientBegin => Base;
        public override System.Drawing.Color ImageMarginGradientMiddle => Base;
        public override System.Drawing.Color ImageMarginGradientEnd => Base;
        public override System.Drawing.Color MenuItemSelected => Hover;
        public override System.Drawing.Color MenuItemSelectedGradientBegin => Hover;
        public override System.Drawing.Color MenuItemSelectedGradientEnd => Hover;
        public override System.Drawing.Color MenuItemBorder => Hover;
        public override System.Drawing.Color MenuBorder => System.Drawing.Color.FromArgb(70, 95, 120);
        public override System.Drawing.Color SeparatorDark => System.Drawing.Color.FromArgb(70, 95, 120);
        public override System.Drawing.Color SeparatorLight => Base;
    }
    public void Update(double down,double up){DownText.Text=DisplayFormatter.Rate(down);UpText.Text=DisplayFormatter.Rate(up);}
    private void SetLayout(string value){_layout=value;bool compact=value=="Compact";Width=compact?190:Math.Max(258,Width);DownLabel.Visibility=UpLabel.Visibility=compact?Visibility.Collapsed:Visibility.Visible;DownArrow.FontSize=UpArrow.FontSize=compact?18:22;SaveSettings();}
    private void SetLatencyVisible(bool enabled)
    {
        _showLatency = enabled;
        LatencyText.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        if (enabled)
        {
            Height = Math.Max(65, Height);
            _latencyTimer.Start();
            _ = UpdateLatencyAsync();
        }
        else
        {
            _latencyTimer.Stop();
            Height = Math.Max(48, _fontSize + 36);
        }
        SaveSettings();
    }
    private async System.Threading.Tasks.Task UpdateLatencyAsync()
    {
        if (!_showLatency || _latencyBusy) return;
        _latencyBusy = true;
        try
        {
            var value = await System.Threading.Tasks.Task.Run(async () =>
            {
                using var ping = new System.Net.NetworkInformation.Ping();
                try
                {
                    var result = await ping.SendPingAsync("1.1.1.1", 1200);
                    return result.Status == System.Net.NetworkInformation.IPStatus.Success ? $"Latency: {result.RoundtripTime} ms" : "Latency: unavailable";
                }
                catch { return "Latency: unavailable"; }
            });
            if (_showLatency) LatencyText.Text = value;
        }
        finally { _latencyBusy = false; }
    }
    private void SetMeterOpacity(int percent)
    {
        _meterOpacity = Math.Clamp(percent, 20, 100);
        // Only the meter panel fades; speed text remains fully legible.
        Shell.Background = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb((byte)Math.Round(242 * _meterOpacity / 100.0), 13, 24, 40));
        Shell.BorderBrush = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb((byte)Math.Round(255 * _meterOpacity / 100.0), 66, 89, 120));
        SaveSettings();
    }
    private void SetFont(double value){_fontSize=value;DownText.FontSize=UpText.FontSize=value;Height=Math.Max(_showLatency?65:48,value+(_showLatency?48:36));SaveSettings();}
    private bool IsResizeEdge(System.Windows.Point point,out bool fromLeft){const double edge=10;fromLeft=point.X<=edge;return fromLeft||point.X>=ActualWidth-edge;}
    private void UpdateResizeCursor(System.Windows.Point point){Cursor=!_locked&&IsResizeEdge(point,out _)?System.Windows.Input.Cursors.SizeWE:System.Windows.Input.Cursors.SizeAll;}
    private void OnDown(object s,MouseButtonEventArgs e)
    {
        if(e.ClickCount==2){OpenRequested?.Invoke();return;}
        if(_locked)return;
        var local=e.GetPosition(this);_dragStart=PointToScreen(local);_startLeft=Left;_startTop=Top;_startWidth=Width;_moved=false;
        _resizing=IsResizeEdge(local,out _resizeFromLeft);_dragging=!_resizing;CaptureMouse();e.Handled=true;
    }
    private void OnMove(object s,System.Windows.Input.MouseEventArgs e)
    {
        var local=e.GetPosition(this);
        if(!_dragging&&!_resizing){UpdateResizeCursor(local);return;}
        if(e.LeftButton!=MouseButtonState.Pressed)return;
        var p=PointToScreen(local);var dx=p.X-_dragStart.X;var dy=p.Y-_dragStart.Y;
        if(Math.Abs(dx)>2||Math.Abs(dy)>2)_moved=true;
        if(_resizing)
        {
            double requested=_resizeFromLeft?_startWidth-dx:_startWidth+dx;
            double next=Math.Clamp(requested,190,600);
            if(_resizeFromLeft)Left=_startLeft+(_startWidth-next);
            Width=next;
        }
        else{Left=_startLeft+dx;Top=_startTop+dy;}
    }
    private void OnUp(object s,MouseButtonEventArgs e)
    {
        if(!_dragging&&!_resizing){if(!_locked)OpenRequested?.Invoke();return;}
        bool wasResize=_resizing;_dragging=false;_resizing=false;ReleaseMouseCapture();Clamp();SaveSettings();UpdateResizeCursor(e.GetPosition(this));
        if(!_moved&&!wasResize)OpenRequested?.Invoke();e.Handled=true;
    }
    private void OnMouseLeave(object s,System.Windows.Input.MouseEventArgs e){if(!_dragging&&!_resizing)Cursor=System.Windows.Input.Cursors.SizeAll;}
    private void PositionNearTaskbar(){var a=SystemParameters.WorkArea;Left=Math.Max(a.Left+8,a.Right-Width-12);Top=Math.Max(a.Top+8,a.Bottom-Height-8);}
    private void Clamp(){var l=SystemParameters.VirtualScreenLeft;var t=SystemParameters.VirtualScreenTop;var r=l+SystemParameters.VirtualScreenWidth;var b=t+SystemParameters.VirtualScreenHeight;const double grip=40;Left=Math.Clamp(Left,l-Width+grip,r-grip);Top=Math.Clamp(Top,t-Height+grip,b-grip);}
    private void SaveSettings(){try{System.IO.File.WriteAllText(_settingsPath,JsonSerializer.Serialize(new MeterSettings(Left,Top,_locked,_layout,_fontSize,Width,_meterOpacity,_showLatency)));}catch{}}
    private void LoadSettings(){try{if(System.IO.File.Exists(_settingsPath)){var p=JsonSerializer.Deserialize<MeterSettings>(System.IO.File.ReadAllText(_settingsPath));if(p!=null){SetMeterOpacity(p.Opacity <= 0 ? 100 : p.Opacity);SetLatencyVisible(p.ShowLatency);Left=p.Left;Top=p.Top;_locked=p.Locked;SetLayout(p.Layout??"Wide");SetFont(Math.Clamp(p.FontSize,14,20));Width=Math.Clamp(p.Width<=0?(p.Layout=="Compact"?190:258):p.Width,190,600);Clamp();return;}}}catch{}PositionNearTaskbar();}
    private void UpdateFullscreenVisibility()
    {
        if (!new AppSettingsService().Load().HideMeterInFullscreen)
        {
            RestoreAfterFullscreen();
            return;
        }

        bool shouldHide = IsForegroundWindowFullscreen();
        if (shouldHide && !_hiddenForFullscreen)
        {
            _hiddenForFullscreen = true;
            Hide();
        }
        else if (!shouldHide)
        {
            RestoreAfterFullscreen();
            EnsureVisibleAfterShowDesktop();
        }
    }

    private void RestoreAfterFullscreen()
    {
        if (!_hiddenForFullscreen) return;
        _hiddenForFullscreen = false;
        Show();
        EnsureVisibleAfterShowDesktop();
    }

    private void EnsureVisibleAfterShowDesktop()
    {
        if (_hiddenForFullscreen) return;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        // Win+D may minimize or hide taskbar-owned tool windows even though the
        // fullscreen detector correctly identifies the desktop. Restore without
        // activation so the desktop remains focused.
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        if (!IsVisible) Show();
        ShowWindow(hwnd, SwShowNoActivate);
        ApplyToolWindowStyle();
        _lastTaskbar = IntPtr.Zero;
        AttachToTaskbarOwner();
        SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    private bool IsForegroundWindowFullscreen()
    {
        IntPtr foreground = GetForegroundWindow();
        IntPtr meter = new WindowInteropHelper(this).Handle;
        if (foreground == IntPtr.Zero || foreground == meter || IsIconic(foreground)) return false;

        // Win+D / Show Desktop is a shell action, not a full-screen application.
        // Depending on the Windows 11 build, the foreground HWND can be the shell
        // window itself or one of several Explorer desktop host classes.
        if (foreground == GetShellWindow()) return false;

        var className = new System.Text.StringBuilder(256);
        GetClassName(foreground, className, className.Capacity);
        string windowClass = className.ToString();
        if (windowClass is "Shell_TrayWnd"
            or "Shell_SecondaryTrayWnd"
            or "Progman"
            or "WorkerW"
            or "SHELLDLL_DefView"
            or "FolderView"
            or "XamlExplorerHostIslandWindow"
            or "Windows.UI.Core.CoreWindow") return false;

        // Explorer owns the desktop surface used by Show Desktop. Exclude only
        // desktop-sized Explorer windows, while allowing ordinary File Explorer
        // windows to be evaluated normally.
        GetWindowThreadProcessId(foreground, out uint processId);
        if (processId != 0)
        {
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById((int)processId);
                if (process.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)
                    && IsDesktopSizedWindow(foreground)) return false;
            }
            catch { }
        }

        if (!GetWindowRect(foreground, out RECT windowRect)) return false;
        IntPtr monitor = MonitorFromWindow(foreground, MonitorDefaultToNearest);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;

        const int tolerance = 3;
        return windowRect.Left <= info.rcMonitor.Left + tolerance
            && windowRect.Top <= info.rcMonitor.Top + tolerance
            && windowRect.Right >= info.rcMonitor.Right - tolerance
            && windowRect.Bottom >= info.rcMonitor.Bottom - tolerance;
    }

    private static bool IsDesktopSizedWindow(IntPtr window)
    {
        if (!GetWindowRect(window, out RECT rect)) return false;
        IntPtr monitor = MonitorFromWindow(window, MonitorDefaultToNearest);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;
        const int tolerance = 3;
        return rect.Left <= info.rcMonitor.Left + tolerance
            && rect.Top <= info.rcMonitor.Top + tolerance
            && rect.Right >= info.rcMonitor.Right - tolerance
            && rect.Bottom >= info.rcMonitor.Bottom - tolerance;
    }

    private void AttachToTaskbarOwner(){var hwnd=new WindowInteropHelper(this).Handle;if(hwnd==IntPtr.Zero)return;var taskbar=FindWindow("Shell_TrayWnd",null);if(taskbar==IntPtr.Zero||taskbar==_lastTaskbar)return;SetWindowLongPtr(hwnd,-8,taskbar);_lastTaskbar=taskbar;SetWindowPos(hwnd,HwndTopmost,0,0,0,0,SwpNoSize|SwpNoMove|SwpNoActivate|SwpShowWindow);}
    private void ApplyToolWindowStyle(){const int idx=-20,tool=0x80,app=0x40000;var h=new WindowInteropHelper(this).Handle;var style=GetWindowLongPtr(h,idx).ToInt64();SetWindowLongPtr(h,idx,new IntPtr((style|tool)&~app));}
    private sealed record MeterSettings(double Left,double Top,bool Locked,string? Layout,double FontSize,double Width=258,int Opacity=100,bool ShowLatency=false);
    private const uint MonitorDefaultToNearest = 2;
    private const int SwShowNoActivate = 4;
    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder className, int maxCount);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern IntPtr FindWindow(string name,string? title);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]private static extern IntPtr GetWindowLongPtr(IntPtr h,int i);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]private static extern IntPtr SetWindowLongPtr(IntPtr h,int i,IntPtr v);
    [DllImport("user32.dll")]private static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
}
