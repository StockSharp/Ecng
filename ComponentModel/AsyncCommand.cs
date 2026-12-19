namespace Ecng.ComponentModel;

/// <summary>
/// Async delegate command capable of taking argument.
/// </summary>
/// <typeparam name="T">The argument type.</typeparam>
public class AsyncCommand<T> : NotifiableObject, IRevalidatableCommand, IDisposable
{
	private readonly Func<T, CancellationToken, Task> _execute;
	private readonly Func<T, bool> _canExecute;
	private readonly bool _allowMultipleExecution;
	private readonly Lock _syncRoot = new();
	private readonly List<Execution> _active = [];
	private bool _isDisposed;

	private sealed class Execution
	{
		public readonly CancellationTokenSource Source = new();
		private int _references = 1;

		public void AddReference() => Interlocked.Increment(ref _references);

		public void Release()
		{
			if (Interlocked.Decrement(ref _references) == 0)
				Source.Dispose();
		}
	}

	/// <summary>
	/// Creates a new async command.
	/// </summary>
	/// <param name="execute">The async execution logic.</param>
	/// <param name="canExecute">The execution status logic.</param>
	/// <param name="allowMultipleExecution">Allow multiple concurrent executions.</param>
	public AsyncCommand(
		Func<T, CancellationToken, Task> execute,
		Func<T, bool> canExecute = null,
		bool allowMultipleExecution = false)
	{
		_execute = execute ?? throw new ArgumentNullException(nameof(execute));
		_canExecute = canExecute;
		_allowMultipleExecution = allowMultipleExecution;

		CancelCommand = new DelegateCommand(_ => Cancel(), _ => IsExecuting);

		if (_canExecute != null)
			DelegateCommandSettings.Registry?.Register(this);
	}

	/// <summary>
	/// Creates a new async command without cancellation support.
	/// </summary>
	/// <param name="execute">The async execution logic.</param>
	/// <param name="canExecute">The execution status logic.</param>
	/// <param name="allowMultipleExecution">Allow multiple concurrent executions.</param>
	public AsyncCommand(
		Func<T, Task> execute,
		Func<T, bool> canExecute = null,
		bool allowMultipleExecution = false)
		: this((p, _) => execute(p), canExecute, allowMultipleExecution)
	{
		if (execute is null)
			throw new ArgumentNullException(nameof(execute));
	}

	/// <summary>
	/// Gets whether the command is currently executing.
	/// </summary>
	public bool IsExecuting
	{
		get
		{
			using (_syncRoot.EnterScope())
				return _active.Count != 0;
		}
	}

	private void NotifyExecutionChanged()
	{
		NotifyChanged(nameof(IsExecuting));
		RaiseCanExecuteChanged();
		CancelCommand.RaiseCanExecuteChanged();
	}

	/// <summary>
	/// Gets the command to cancel the current execution.
	/// </summary>
	public IRevalidatableCommand CancelCommand { get; }

	/// <summary>
	/// Gets whether cancellation has been requested.
	/// </summary>
	public bool IsCancellationRequested
	{
		get
		{
			using (_syncRoot.EnterScope())
				return _active.Count > 0 && _active[^1].Source.IsCancellationRequested;
		}
	}

	/// <inheritdoc />
	public event EventHandler CanExecuteChanged;

	/// <inheritdoc />
	public bool CanExecute(object parameter)
	{
		using (_syncRoot.EnterScope())
		{
			if (_isDisposed || (!_allowMultipleExecution && _active.Count > 0))
				return false;
		}

		return _canExecute == null || _canExecute((T)parameter);
	}

	/// <inheritdoc />
	public async void Execute(object parameter)
	{
		try
		{
			await ExecuteAsync((T)parameter);
		}
		catch (Exception ex)
		{
			System.Diagnostics.Trace.WriteLine(ex);
		}
	}

	/// <summary>
	/// Executes the command asynchronously.
	/// </summary>
	/// <param name="parameter">The command parameter.</param>
	/// <returns>A task representing the async operation.</returns>
	public async Task ExecuteAsync(T parameter)
	{
		if (!CanExecute(parameter))
			return;

		Execution execution;
		bool first;

		using (_syncRoot.EnterScope())
		{
			first = _active.Count == 0;
			if (_isDisposed || (!first && !_allowMultipleExecution))
				return;

			execution = new();
			_active.Add(execution);
		}

		try
		{
			if (first)
				NotifyExecutionChanged();

			await _execute(parameter, execution.Source.Token);
		}
		finally
		{
			bool last;
			using (_syncRoot.EnterScope())
			{
				_active.Remove(execution);
				last = _active.Count == 0;
			}

			execution.Release();

			if (last)
				NotifyExecutionChanged();
		}
	}

	/// <summary>
	/// Cancels the current execution.
	/// </summary>
	public void Cancel()
	{
		Execution[] active;

		using (_syncRoot.EnterScope())
		{
			active = [.. _active];

			// Cancellation callbacks can complete an execution synchronously.
			foreach (var execution in active)
				execution.AddReference();
		}

		try
		{
			foreach (var execution in active)
				execution.Source.Cancel();
		}
		finally
		{
			foreach (var execution in active)
				execution.Release();
		}
	}

	/// <inheritdoc />
	public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

	/// <summary>
	/// Disposes the command and cancels any pending operation.
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Disposes the command resources.
	/// </summary>
	/// <param name="disposing">True if disposing managed resources.</param>
	protected virtual void Dispose(bool disposing)
	{
		using (_syncRoot.EnterScope())
		{
			if (_isDisposed)
				return;

			_isDisposed = true;
		}

		if (disposing)
		{
			DelegateCommandSettings.Registry?.Unregister(this);
			try
			{
				Cancel();
			}
			finally
			{
				(CancelCommand as IDisposable)?.Dispose();
			}
		}
	}
}

/// <summary>
/// Async delegate command without argument.
/// </summary>
public class AsyncCommand : AsyncCommand<object>
{
	/// <summary>
	/// Creates a new async command.
	/// </summary>
	/// <param name="execute">The async execution logic.</param>
	/// <param name="canExecute">The execution status logic.</param>
	/// <param name="allowMultipleExecution">Allow multiple concurrent executions.</param>
	public AsyncCommand(
		Func<CancellationToken, Task> execute,
		Func<bool> canExecute = null,
		bool allowMultipleExecution = false)
		: base((_, ct) => execute(ct), canExecute != null ? _ => canExecute() : null, allowMultipleExecution)
	{
		if (execute is null)
			throw new ArgumentNullException(nameof(execute));
	}

	/// <summary>
	/// Creates a new async command without cancellation support.
	/// </summary>
	/// <param name="execute">The async execution logic.</param>
	/// <param name="canExecute">The execution status logic.</param>
	/// <param name="allowMultipleExecution">Allow multiple concurrent executions.</param>
	public AsyncCommand(
		Func<Task> execute,
		Func<bool> canExecute = null,
		bool allowMultipleExecution = false)
		: base(_ => execute(), canExecute != null ? _ => canExecute() : null, allowMultipleExecution)
	{
		if (execute is null)
			throw new ArgumentNullException(nameof(execute));
	}

	/// <summary>
	/// Executes the command asynchronously.
	/// </summary>
	/// <returns>A task representing the async operation.</returns>
	public Task ExecuteAsync() => ExecuteAsync(null);
}
