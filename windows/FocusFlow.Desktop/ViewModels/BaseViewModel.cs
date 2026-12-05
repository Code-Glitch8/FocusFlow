namespace FocusFlow.Desktop.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusFlow.Desktop.Services;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;

public abstract partial class BaseViewModel : ObservableObject, IDisposable
{
    protected readonly ILogger Logger;

    protected BaseViewModel(ILogger logger)
    {
        Logger = logger;
    }

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _busyMessage;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string? _successMessage;

    protected async Task ExecuteAsync(Func<Task> action, string? busyMessage = null)
    {
        if (IsBusy) return;

        try
        {
            IsBusy = true;
            BusyMessage = busyMessage;
            ErrorMessage = null;
            HasError = false;
            await action();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error in {ViewModel}", GetType().Name);
            ErrorMessage = ex.Message;
            HasError = true;
        }
        finally
        {
            IsBusy = false;
            BusyMessage = null;
        }
    }

    protected async Task<T?> ExecuteAsync<T>(Func<Task<T>> action, string? busyMessage = null)
    {
        if (IsBusy) return default;

        try
        {
            IsBusy = true;
            BusyMessage = busyMessage;
            ErrorMessage = null;
            HasError = false;
            return await action();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error in {ViewModel}", GetType().Name);
            ErrorMessage = ex.Message;
            HasError = true;
            return default;
        }
        finally
        {
            IsBusy = false;
            BusyMessage = null;
        }
    }

    protected void ClearError()
    {
        ErrorMessage = null;
        HasError = false;
    }

    public virtual void Dispose()
    {
        // Override in derived classes for cleanup
    }
}