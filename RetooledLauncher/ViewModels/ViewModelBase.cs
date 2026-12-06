using CommunityToolkit.Mvvm.ComponentModel;
using HanumanInstitute.MvvmDialogs;

namespace KSP.Retooled.Launcher.App.ViewModels;

/// <summary>
/// ViewModel base class
/// </summary>
public abstract class ViewModelBase : ObservableObject;

/// <summary>
/// Dialog ViewModel base class
/// </summary>
public abstract class DialogViewModelBase : ViewModelBase, IModalDialogViewModel, ICloseable
{
    /// <inheritdoc />
    public bool? DialogResult { get; private set; }

    /// <inheritdoc />
    public event EventHandler? RequestClose;

    /// <summary>
    /// Closes the dialog with the given result
    /// </summary>
    /// <param name="dialogResult">Dialog result to set</param>
    protected void CloseDialog(bool? dialogResult)
    {
        this.DialogResult = dialogResult;
        this.RequestClose?.Invoke(this, EventArgs.Empty);
    }
}
