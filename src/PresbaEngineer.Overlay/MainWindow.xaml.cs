using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace PresbaEngineer.Overlay;

public partial class MainWindow : Window
{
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
        var viewModel = new MainViewModel();
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        DataContext = viewModel;
        ApplyClickThrough(viewModel.IsClickThroughEnabled);
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsClickThroughEnabled) && sender is MainViewModel vm)
        {
            ApplyClickThrough(vm.IsClickThroughEnabled);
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
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
