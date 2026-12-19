namespace Ecng.Tests.Logging;

using Ecng.Logging;

[TestClass]
public class EmailLogListenerTests : BaseTestClass
{
	private sealed class SlowListener : EmailLogListener
	{
		public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public readonly TaskCompletionSource Resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public readonly List<string> Sent = [];

		protected override async Task SendAsync((string from, string to, string subj, string body) message, CancellationToken token)
		{
			Started.TrySetResult();
			await Resume.Task.WaitAsync(token);
			Sent.Add(message.body);
		}
	}

	[TestMethod]
	public async Task FullQueue_WaitsAndDrainsInOrder()
	{
		using var source = new LogReceiver();
		using var listener = new SlowListener { From = "a@example.org", To = "b@example.org" };
		var messages = Enumerable.Range(0, 25)
			.Select(i => new LogMessage(source, DateTime.UtcNow, LogLevels.Info, i.ToString())).ToArray();

		var writing = listener.WriteMessagesAsync(messages, CancellationToken);
		await listener.Started.Task.WaitAsync(CancellationToken);
		var blocked = !writing.IsCompleted;
		listener.Resume.SetResult();
		await writing;
		listener.Dispose();

		blocked.AssertTrue();
		listener.Sent.ToArray().AssertEqual(messages.Select(m => m.Message).ToArray());
	}

	[TestMethod]
	public async Task FullQueue_CanCancelPendingWrite()
	{
		using var source = new LogReceiver();
		using var listener = new SlowListener { From = "a@example.org", To = "b@example.org" };
		using var cancel = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
		var message = new LogMessage(source, DateTime.UtcNow, LogLevels.Info, "message");
		var writing = listener.WriteMessagesAsync(Enumerable.Repeat(message, 25), cancel.Token);

		await listener.Started.Task.WaitAsync(CancellationToken);
		cancel.Cancel();
		listener.Resume.SetResult();
		await ThrowsAsync<OperationCanceledException>(async () => await writing);
	}
}
