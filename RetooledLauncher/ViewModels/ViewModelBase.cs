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
    public abstract bool? DialogResult { get; protected set; }

    /// <inheritdoc />
    public event EventHandler? RequestClose;

    protected virtual void CloseDialog()
    {
        this.RequestClose?.Invoke(this, EventArgs.Empty);
    }
}
