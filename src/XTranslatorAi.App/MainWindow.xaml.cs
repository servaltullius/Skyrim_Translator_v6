using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Threading.Tasks;
using XTranslatorAi.App.Services;
using XTranslatorAi.App.ViewModels;

namespace XTranslatorAi.App;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;
    private bool _closeRequested;
    private bool _closeCompleted;
    private readonly WindowPlacementStore? _placements;

    public MainWindow() : this(null) { }

    /// <param name="placements">Where the window's place is kept between starts; without one (tests, snapshots) it is not.</param>
    public MainWindow(MainViewModel? viewModel, WindowPlacementStore? placements = null)
    {
        InitializeComponent();
        _placements = placements;
        var build = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(App).Assembly)?.InformationalVersion;
        Title = $"Tullius Translator · {build?.Split('+')[0] ?? "개발 빌드"}";
        if (viewModel != null)
        {
            DataContext = viewModel;
        }

        HookViewModel(DataContext as MainViewModel);
        DataContextChanged += (_, _) => HookViewModel(DataContext as MainViewModel);

        // Preview (tunneling) events: text boxes would otherwise take a dragged file and refuse it.
        PreviewDragOver += OnWindowDragOver;
        PreviewDrop += OnWindowDrop;
        DragLeave += OnWindowDragLeave;
    }

    // A plugin over the previous-translation row is left to that row when it can be linked there.
    private bool LeaveToDropZone(DragEventArgs e, string? path)
        => FileDrop.IsInsideDropZone(e.OriginalSource as DependencyObject) && _vm?.CanLinkDroppedPreviousTranslation(path) == true;

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        var path = FileDrop.SingleFile(e.Data);
        if (_vm == null || !FileDrop.HasFiles(e.Data) || LeaveToDropZone(e, path))
        {
            DropOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        var canOpen = _vm.CanOpenDroppedFile(path);
        e.Effects = canOpen ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        if (canOpen)
        {
            ShowDropOverlay("놓으면 엽니다", Path.GetFileName(path!));
        }
        else if (path == null)
        {
            ShowDropOverlay("파일을 하나만 끌어다 놓으세요", "ESP·ESM·ESL 플러그인이나 xTranslator XML을 열 수 있습니다.");
        }
        else if (!MainViewModel.IsPluginFile(path) && !MainViewModel.IsXmlFile(path))
        {
            ShowDropOverlay("열 수 없는 파일입니다", "ESP·ESM·ESL 플러그인이나 xTranslator XML을 끌어다 놓으세요.");
        }
        else
        {
            ShowDropOverlay("지금은 열 수 없습니다", "번역이나 다른 작업이 끝난 뒤 다시 끌어다 놓으세요.");
        }
    }

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        var path = FileDrop.SingleFile(e.Data);
        if (_vm == null || !FileDrop.HasFiles(e.Data) || LeaveToDropZone(e, path))
        {
            return;
        }

        e.Handled = true;
        if (!_vm.CanOpenDroppedFile(path))
        {
            return;
        }

        Activate();
        try
        {
            await _vm.OpenDroppedFileAsync(path!);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "파일 열기 오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnWindowDragLeave(object sender, DragEventArgs e)
    {
        // DragLeave also fires when the pointer moves between controls; hide only when it leaves the window.
        var point = e.GetPosition(this);
        if (point.X <= 0 || point.Y <= 0 || point.X >= ActualWidth || point.Y >= ActualHeight)
        {
            DropOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowDropOverlay(string title, string detail)
    {
        DropOverlayTitle.Text = title;
        DropOverlayDetail.Text = detail;
        DropOverlay.Visibility = Visibility.Visible;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= Vm_OnPropertyChanged;
        }

        base.OnClosed(e);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Before the first showing: the size of the screen it opens on decides, not the XAML's 1400×900.
        WindowPlacer.Place(this, _placements?.Load());
        PaintTitleBar();
    }

    /// <summary>The title bar in the rail's colour. Windows 10 has no such setting and a high-contrast theme picks its own.</summary>
    private void PaintTitleBar()
    {
        if (SystemParameters.HighContrast || TryFindResource("XT.RailColor") is not System.Windows.Media.Color rail) return;
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var face = rail.R | rail.G << 8 | rail.B << 16;
        var words = 0xFFFFFF;
        _ = DwmSetWindowAttribute(handle, DwmCaptionColor, ref face, sizeof(int));
        _ = DwmSetWindowAttribute(handle, DwmBorderColor, ref face, sizeof(int));
        _ = DwmSetWindowAttribute(handle, DwmTextColor, ref words, sizeof(int));
    }

    private const int DwmBorderColor = 34;
    private const int DwmCaptionColor = 35;
    private const int DwmTextColor = 36;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(System.IntPtr window, int attribute, ref int value, int size);

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_closeCompleted || _vm == null)
        {
            _placements?.Save(WindowPlacer.Read(this));
            base.OnClosing(e);
            return;
        }

        // Keep the dispatcher alive while HTTP cancellation and DB cleanup finish.
        e.Cancel = true;
        base.OnClosing(e);
        if (_closeRequested) return;
        _closeRequested = true;
        IsEnabled = false;
        _ = CompleteCloseAsync();
    }

    private async Task CompleteCloseAsync()
    {
        // Never call Close recursively inside the initial Closing event.
        await Task.Yield();
        try
        {
            if (_vm != null && !await _vm.TryCloseWorkspaceAsync())
            {
                _closeRequested = false;
                IsEnabled = true;
                return;
            }
            _closeCompleted = true;
            Close();
        }
        catch (Exception ex)
        {
            _closeRequested = false;
            IsEnabled = true;
            MessageBox.Show(this, ex.Message, "프로젝트 종료 오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void HookViewModel(MainViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= Vm_OnPropertyChanged;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += Vm_OnPropertyChanged;
        }

        // Workspace controls disable themselves while I/O runs; the status-bar Cancel stays usable.
        IsEnabled = !_closeRequested;
    }

    private void Vm_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(MainViewModel.IsTranslating), System.StringComparison.Ordinal))
        {
            FlashTaskbarWhenRunEnds();
        }
    }

    /// <summary>A long run ended without any sign outside the window; the taskbar button now flashes until it is clicked.</summary>
    private void FlashTaskbarWhenRunEnds()
    {
        if (_vm == null || _vm.IsTranslating || IsActive)
        {
            return;
        }

        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (handle == System.IntPtr.Zero)
        {
            return;
        }

        var info = new FlashWindowInfo
        {
            Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<FlashWindowInfo>(),
            Window = handle,
            Flags = FlashTray | FlashUntilForeground,
        };
        FlashWindowEx(ref info);
    }

    private const uint FlashTray = 0x2;
    private const uint FlashUntilForeground = 0xC;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct FlashWindowInfo
    {
        public uint Size;
        public System.IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashWindowInfo info);
}
