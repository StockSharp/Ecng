namespace Ecng.Tests.Common;

[TestClass]
public class AsyncDisposableTests : BaseTestClass
{
	private sealed class PendingAsyncDisposable(Task completion) : IAsyncDisposable, IDisposable
	{
		public int CallCount { get; private set; }

		public ValueTask DisposeAsync()
		{
			CallCount++;
			return new(completion);
		}

		public void Dispose()
			=> throw new InvalidOperationException("Synchronous disposal was called.");
	}

	private sealed class ThrowingAsyncDisposable : AsyncDisposable
	{
		protected override async ValueTask DisposeManaged()
		{
			await default(ValueTask).NoWait();
			throw new InvalidOperationException("dispose failure");
		}
	}

	/// <summary>
	/// Regression test for AsyncDisposable synchronous dispose: ensures Dispose()
	/// surfaces the same bare exception as DisposeAsync() (InvalidOperationException
	/// here) instead of wrapping it in an AggregateException. (Was: Dispose() bridged
	/// to the async path via DisposeAsync().AsTask().Wait(), wrapping the exception,
	/// Common\AsyncDisposable.cs:53.)
	/// </summary>
	[TestMethod]
	public void AsyncDisposable_SyncDispose_SurfacesBareException()
	{
		var disposable = new ThrowingAsyncDisposable();

		ThrowsExactly<InvalidOperationException>(() => disposable.Dispose());
	}

	/// <summary>
	/// Regression test for AsyncDisposable asynchronous dispose: ensures DisposeAsync()
	/// surfaces the bare InvalidOperationException, matching the synchronous Dispose()
	/// path asserted above. Common\AsyncDisposable.cs:41,53.
	/// </summary>
	[TestMethod]
	public async Task AsyncDisposable_AsyncDispose_SurfacesBareException()
	{
		var disposable = new ThrowingAsyncDisposable();

		await ThrowsExactlyAsync<InvalidOperationException>(async () => await disposable.DisposeAsync());
	}

	[TestMethod]
	public async Task DoDisposeAsync_ReturnsAsyncDisposalCompletion()
	{
		var completion = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
		var disposable = new PendingAsyncDisposable(completion.Task);

		var disposal = disposable.DoDisposeAsync();

		AreEqual(1, disposable.CallCount);
		IsFalse(disposal.IsCompleted);
		completion.SetResult(null);
		await disposal;
	}

	[TestMethod]
	public async Task DoDisposeAsync_SkipsNullAndSynchronousDisposables()
	{
		var disposed = false;
		using var disposable = new object().MakeDisposable(_ => disposed = true);
		object missing = null;

		await missing.DoDisposeAsync();
		await disposable.DoDisposeAsync();

		IsFalse(disposed);
	}

	[TestMethod]
	public async Task DoDisposeAsync_PropagatesDisposalErrors()
	{
		var disposable = new ThrowingAsyncDisposable();

		await ThrowsExactlyAsync<InvalidOperationException>(async () => await disposable.DoDisposeAsync());
	}
}
