using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace GameVault.ViewModels;

/// <summary>Base class for all ViewModels providing common infrastructure.</summary>
public abstract class BaseViewModel : ObservableObject
{
    private bool _isBusy;
    private string? _errorMessage;

    public bool IsBusy
    {
        get => _isBusy;
        protected set => SetProperty(ref _isBusy, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        protected set => SetProperty(ref _errorMessage, value);
    }

    /// <summary>Executes an async operation with IsBusy guard and error capture.</summary>
    protected async Task RunSafeAsync(Func<Task> operation)
    {
        IsBusy       = true;
        ErrorMessage = null;
        try
        {
            await operation();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}

public enum ViewType
{
    Library,
    Statistics,
    Settings
}
