using System.Windows;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.IO;
using System.Text.Json;

namespace PresbaEngineer.Overlay;

public partial class MainWindow : Window
{
    private static readonly string WindowStatePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PresbaEngineer",
        "overlay-window.json");

    public MainWindow()
    {
        InitializeComponent();
        RestoreWindowPosition();
        Closing += OnClosing;
        LocationChanged += OnWindowStateChanged;
        SizeChanged += OnWindowStateChanged;
        var viewModel = new MainViewModel();
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        DataContext = viewModel;
        IsHitTestVisible = viewModel.IsOverlayVisible;
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsOverlayVisible) && sender is MainViewModel vm)
        {
            IsHitTestVisible = vm.IsOverlayVisible;
        }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && !IsResizeThumbHit(e.OriginalSource as DependencyObject))
        {
            DragMove();
        }
    }

    private static bool IsResizeThumbHit(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is Thumb)
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is not FrameworkElement thumb || thumb.Tag is not string direction)
        {
            return;
        }

        var minWidth = Math.Max(MinWidth, 100d);
        var minHeight = Math.Max(MinHeight, 100d);

        switch (direction)
        {
            case "L":
                ResizeLeft(e.HorizontalChange, minWidth);
                break;
            case "R":
                Width = Math.Max(minWidth, Width + e.HorizontalChange);
                break;
            case "T":
                ResizeTop(e.VerticalChange, minHeight);
                break;
            case "B":
                Height = Math.Max(minHeight, Height + e.VerticalChange);
                break;
            case "TL":
                ResizeLeft(e.HorizontalChange, minWidth);
                ResizeTop(e.VerticalChange, minHeight);
                break;
            case "TR":
                Width = Math.Max(minWidth, Width + e.HorizontalChange);
                ResizeTop(e.VerticalChange, minHeight);
                break;
            case "BL":
                ResizeLeft(e.HorizontalChange, minWidth);
                Height = Math.Max(minHeight, Height + e.VerticalChange);
                break;
            case "BR":
                Width = Math.Max(minWidth, Width + e.HorizontalChange);
                Height = Math.Max(minHeight, Height + e.VerticalChange);
                break;
        }
    }

    private void ResizeLeft(double horizontalChange, double minWidth)
    {
        var targetWidth = Math.Max(minWidth, Width - horizontalChange);
        var appliedChange = Width - targetWidth;
        Left += appliedChange;
        Width = targetWidth;
    }

    private void ResizeTop(double verticalChange, double minHeight)
    {
        var targetHeight = Math.Max(minHeight, Height - verticalChange);
        var appliedChange = Height - targetHeight;
        Top += appliedChange;
        Height = targetHeight;
    }

    private void ToggleLogButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ToggleLogView();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        SaveWindowState();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        SaveWindowState();
    }

    private void SaveWindowState()
    {
        try
        {
            var directory = Path.GetDirectoryName(WindowStatePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var state = new OverlayWindowState(Left, Top, Width, Height);
            File.WriteAllText(WindowStatePath, JsonSerializer.Serialize(state));
        }
        catch
        {
            // Best effort only.
        }
    }

    private void RestoreWindowPosition()
    {
        try
        {
            if (File.Exists(WindowStatePath))
            {
                var json = File.ReadAllText(WindowStatePath);
                var state = JsonSerializer.Deserialize<OverlayWindowState>(json);
                if (state is not null && IsWithinVirtualScreen(state.Left, state.Top, state.Width, state.Height))
                {
                    Left = state.Left;
                    Top = state.Top;
                    Width = Math.Max(MinWidth, state.Width);
                    Height = Math.Max(MinHeight, state.Height);
                    return;
                }
            }
        }
        catch
        {
            // Fall through to center fallback.
        }

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + ((workArea.Width - Width) / 2);
        Top = workArea.Top + ((workArea.Height - Height) / 2);
    }

    private static bool IsWithinVirtualScreen(double left, double top, double width, double height)
    {
        var screenLeft = SystemParameters.VirtualScreenLeft;
        var screenTop = SystemParameters.VirtualScreenTop;
        var screenRight = screenLeft + SystemParameters.VirtualScreenWidth;
        var screenBottom = screenTop + SystemParameters.VirtualScreenHeight;

        return left >= (screenLeft - width)
            && top >= (screenTop - height)
            && left <= screenRight
            && top <= screenBottom;
    }

    private sealed record OverlayWindowState(double Left, double Top, double Width, double Height);
}
