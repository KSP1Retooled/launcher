using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace KSP.Retooled.Launcher.App.ViewModels.Dialogs;

public sealed partial class PromptViewModel : DialogViewModelBase
{
    [ObservableProperty]
    public partial string Title { get; private set; } = "Title";

    [ObservableProperty]
    public partial string Message { get; private set; } = "Message";

    [ObservableProperty]
    public partial string Placeholder { get; private set; } = "Placeholder";

    [ObservableProperty]
    public partial string TextInput { get; set; } = string.Empty;

    public void SetData(string title, string message, string placeholder)
    {
        this.Title = title;
        this.Message = message;
        this.Placeholder = placeholder;
    }

    [RelayCommand]
    private void Confirm() => CloseDialog(true);

    [RelayCommand]
    private void Cancel() => CloseDialog(false);
}
