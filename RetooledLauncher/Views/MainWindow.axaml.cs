using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace KSP.Retooled.Launcher.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    public async Task<string?> PromptAsync(string title,
                                           string message,
                                           string accept,
                                           string placeholder)
    {
        TextBox input = new() { PlaceholderText = placeholder };
        return await ShowAsync(title, message, accept, "Cancel", input) ? input.Text : null;
    }

    /// <summary>
    /// A small modal message box, with <paramref name="input"/> under the message: true when <paramref name="accept"/>
    /// is pressed.
    /// </summary>
    private async Task<bool> ShowAsync(string title,
                                       string message,
                                       string accept,
                                       string? decline,
                                       Control? input = null)
    {
        Window dialog = new()
        {
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        StackPanel buttons = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        Button ok = new()
        {
            Content = accept,
            IsDefault = true,
            Classes = { "accent" }
        };

        ok.Click += (_, _) => dialog.Close(true);
        if (decline is not null)
        {
            Button cancel = new() { Content = decline, IsCancel = true };
            cancel.Click += (_, _) => dialog.Close(false);
            buttons.Children.Add(cancel);
        }

        buttons.Children.Add(ok);
        StackPanel content = new()
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new SelectableTextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap
                },
                buttons
            }
        };

        if (input is not null)
        {
            content.Children.Insert(1, input);
        }

        dialog.Content = content;
        return await dialog.ShowDialog<bool>(this);
    }
}
