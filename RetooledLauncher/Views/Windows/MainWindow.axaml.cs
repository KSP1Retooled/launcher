using Avalonia.Controls;
using KSP.Retooled.Launcher.Common;

namespace KSP.Retooled.Launcher.App.Views.Windows;

public sealed partial class MainWindow : Window
{
    private const double BOTTOM_TOLERANCE = 2.0d;

    private bool isAtBottom = true;

    public MainWindow() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        this.LogScrollViewer.ScrollChanged += OnScrollChanged;
    }

    /// <inheritdoc />
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        this.LogScrollViewer.ScrollChanged -= OnScrollChanged;
        base.OnClosing(e);
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;

        // If the user has scrolled
        if (!MathUtils.Approximately(e.OffsetDelta.Y, 0d))
        {
            // Check if within a small pixel threshold of the bottom
            double maxOffset = sv.Extent.Height - sv.Viewport.Height;
            this.isAtBottom = MathUtils.Approximately(maxOffset, sv.Offset.Y, BOTTOM_TOLERANCE);
        }
        // If content was added or resized and we were previously at the bottom
        else if (this.isAtBottom
              && (!MathUtils.Approximately(e.ExtentDelta.Y, 0d)
               || !MathUtils.Approximately(e.ViewportDelta.Y, 0d)))
        {
            sv.ScrollToEnd();
        }
    }
}
