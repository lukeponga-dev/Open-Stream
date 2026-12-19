// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Windows.Input;

namespace Open_Stream.Commands;

/// <summary>Runs asynchronous commands without allowing overlapping executions.</summary>
internal sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Action<Exception> _onError;
    private bool _running;
    /// <summary>Accepts an async operation and an explicit exception-reporting callback.</summary>
    public AsyncRelayCommand(Func<Task> execute, Action<Exception> onError)
    {
        _execute = execute;
        _onError = onError;
    }
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => !_running;
    /// <summary>Runs from the XAML command boundary; exceptions are passed to the supplied handler.</summary>
    public async void Execute(object? parameter)
    {
        // Recheck the execution guard because callers can invoke ICommand directly.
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
            // Restore availability regardless of success or failure.
            _running = false;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
