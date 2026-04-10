using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.IO;
using System.Text.Json;

namespace PresbaEngineer.Overlay;

public partial class MainWindow : Window
{
    private static readonly string LayoutStatePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PresbaEngineer",
        "overlay-layout.json");

    private FrameworkElement? _dragElement;
    private Point _dragStartMouse;
    private double _dragStartLeft;
    private double _dragStartTop;

    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;

    public MainWindow()
    {
        InitializeComponent();
        SetFullscreenBounds();
        Loaded += OnLoaded;
        Closing += OnClosing;
        var viewModel = new MainViewModel();
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        DataContext = viewModel;
        ApplyClickThrough(viewModel.IsClickThroughEnabled);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        RestoreLayoutState();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsClickThroughEnabled) && sender is MainViewModel vm)
        {
            ApplyClickThrough(vm.IsClickThroughEnabled);
            SaveLayoutState();
            return;
        }

        if (e.PropertyName == nameof(MainViewModel.ShowMainWidget)
            || e.PropertyName == nameof(MainViewModel.ShowEngineerWidget))
        {
            SaveLayoutState();
        }
    }

    private void SetFullscreenBounds()
    {
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
    }

    private void ApplyClickThrough(bool enabled)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var style = GetWindowLong(hwnd, GwlExStyle);
        if (enabled)
        {
            style |= WsExTransparent;
        }
        else
        {
            style &= ~WsExTransparent;
        }

        SetWindowLong(hwnd, GwlExStyle, style);
    }

    private void Widget_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.IsClickThroughEnabled)
        {
            return;
        }

        if (sender is not FrameworkElement element)
        {
            return;
        }

        _dragElement = element;
        _dragStartMouse = e.GetPosition(OverlayCanvas);
        _dragStartLeft = Canvas.GetLeft(element);
        _dragStartTop = Canvas.GetTop(element);
        if (double.IsNaN(_dragStartLeft))
        {
            _dragStartLeft = 0;
        }

        if (double.IsNaN(_dragStartTop))
        {
            _dragStartTop = 0;
        }

        element.CaptureMouse();
        e.Handled = true;
    }

    private void OverlayCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragElement is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(OverlayCanvas);
        var delta = current - _dragStartMouse;
        Canvas.SetLeft(_dragElement, _dragStartLeft + delta.X);
        Canvas.SetTop(_dragElement, _dragStartTop + delta.Y);
    }

    private void OverlayCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragElement is null)
        {
            return;
        }

        _dragElement.ReleaseMouseCapture();
        _dragElement = null;
        SaveLayoutState();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        SaveLayoutState();
    }

    private void ToggleLogButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ToggleLogView();
        }
    }

    private void ToggleSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ToggleSettingsView();
            SaveLayoutState();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void SaveLayoutState()
    {
        try
        {
            var vm = DataContext as MainViewModel;
            var state = new OverlayLayoutState(
                ReadWidgetPosition(MainWidget),
                ReadWidgetPosition(EngineerWidget),
                ReadWidgetPosition(SettingsWidget),
                vm?.ShowMainWidget ?? true,
                vm?.ShowEngineerWidget ?? true,
                vm?.IsClickThroughEnabled ?? false);

            var directory = Path.GetDirectoryName(LayoutStatePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(LayoutStatePath, JsonSerializer.Serialize(state));
        }
        catch
        {
            // Best-effort persistence only.
        }
    }

    private void RestoreLayoutState()
    {
        try
        {
            if (!File.Exists(LayoutStatePath))
            {
                return;
            }

            var json = File.ReadAllText(LayoutStatePath);
            var state = JsonSerializer.Deserialize<OverlayLayoutState>(json);
            if (state is null)
            {
                return;
            }

            ApplyWidgetPosition(MainWidget, state.MainWidget);
            ApplyWidgetPosition(EngineerWidget, state.EngineerWidget);
            ApplyWidgetPosition(SettingsWidget, state.SettingsWidget);

            if (DataContext is MainViewModel vm)
            {
                vm.ShowMainWidget = state.ShowMainWidget;
                vm.ShowEngineerWidget = state.ShowEngineerWidget;
                vm.IsClickThroughEnabled = state.IsClickThroughEnabled;
            }
        }
        catch
        {
            // Fallback to default in-XAML positions.
        }
    }

    private static WidgetPosition ReadWidgetPosition(FrameworkElement element)
    {
        var left = Canvas.GetLeft(element);
        var top = Canvas.GetTop(element);
        if (double.IsNaN(left))
        {
            left = 0;
        }

        if (double.IsNaN(top))
        {
            top = 0;
        }

        return new WidgetPosition(left, top);
    }

    private static void ApplyWidgetPosition(FrameworkElement element, WidgetPosition position)
    {
        Canvas.SetLeft(element, position.Left);
        Canvas.SetTop(element, position.Top);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private sealed record WidgetPosition(double Left, double Top);

    private sealed record OverlayLayoutState(
        WidgetPosition MainWidget,
        WidgetPosition EngineerWidget,
        WidgetPosition SettingsWidget,
        bool ShowMainWidget,
        bool ShowEngineerWidget,
        bool IsClickThroughEnabled);
}
