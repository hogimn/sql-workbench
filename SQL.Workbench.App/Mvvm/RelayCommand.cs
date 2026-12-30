using System.Windows.Input;

namespace SqlWorkbench.Mvvm;

internal sealed class RelayCommand(Action execute, Func<bool>? canExecute = null)
    : RelayCommand<object?>(_ => execute(), _ => canExecute?.Invoke() ?? true)
{
}

internal class RelayCommand<T>(Action<T?> execute, Predicate<T?>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canExecute?.Invoke((T?)parameter) ?? true;

    public void Execute(object? parameter) => execute((T?)parameter);

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

internal sealed class AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
    : AsyncRelayCommand<object?>(_ => execute(), _ => canExecute?.Invoke() ?? true)
{
    public Task ExecuteAsync() => base.ExecuteAsync(null);
}

internal class AsyncRelayCommand<T>(Func<T?, Task> execute, Predicate<T?>? canExecute = null) : ICommand
{
    private bool isRunning;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !isRunning && (canExecute?.Invoke((T?)parameter) ?? true);

    public async void Execute(object? parameter) => await ExecuteAsync((T?)parameter);

    public Task ExecuteAsync(T? parameter) => CanExecute(parameter) ? RunAsync(parameter) : Task.CompletedTask;

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    private async Task RunAsync(T? parameter)
    {
        isRunning = true;
        NotifyCanExecuteChanged();
        try
        {
            await execute(parameter);
        }
        finally
        {
            isRunning = false;
            NotifyCanExecuteChanged();
        }
    }
}
