using System.Windows.Input;

namespace Open_Stream.Commands;

/// <summary>Runs asynchronous commands without allowing overlapping executions.</summary>
internal sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Action<Exception> _onError;
    private bool _running;
    public AsyncRelayCommand(Func<Task> execute, Action<Exception> onError)
    {
        _execute = execute;
        _onError = onError;
    }
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => !_running;
    public async void Execute(object? parameter)
    {
        if (_running) return;
        _running = true;
        try
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            await _execute();
        }
        catch (Exception error) { _onError(error); }
        finally
        {
            _running = false;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
