namespace Ecng.Tests.Serialization;

using Ecng.Serialization;

[TestClass]
public class SettingsStorageTests : BaseTestClass
{
	private sealed class Child : IAsyncPersistable
	{
		public int Number { get; set; }
		public CancellationToken ReadToken { get; private set; }

		public async Task LoadAsync(SettingsStorage storage, CancellationToken cancellationToken)
		{
			await Task.Yield();
			ReadToken = cancellationToken;
			Number = await storage.GetValueAsync<int>(nameof(Number), cancellationToken: cancellationToken);
		}

		public Task SaveAsync(SettingsStorage storage, CancellationToken cancellationToken)
		{
			storage.Set(nameof(Number), Number);
			return Task.CompletedTask;
		}
	}

	private sealed class Parent : IAsyncPersistable
	{
		public Child First { get; set; }
		public Child Second { get; set; }

		public async Task LoadAsync(SettingsStorage storage, CancellationToken cancellationToken)
		{
			First = storage.GetValue<Child>(nameof(First));
			Second = await storage.GetValueAsync<Child>(nameof(Second));
		}

		public Task SaveAsync(SettingsStorage storage, CancellationToken cancellationToken)
		{
			storage.Set(nameof(First), First).Set(nameof(Second), Second);
			return Task.CompletedTask;
		}
	}

	[TestMethod]
	public async Task ReaderPropagatesTheOuterTokenToBothGetters()
	{
		var serializer = new JsonSerializer<Parent> { FillMode = false };
		using var stream = new MemoryStream();
		await serializer.SerializeAsync(new Parent { First = new() { Number = 1 }, Second = new() { Number = 2 } }, stream, CancellationToken);
		stream.Position = 0;
		var copy = await serializer.DeserializeAsync(stream, CancellationToken);

		AreEqual(1, copy.First.Number);
		AreEqual(2, copy.Second.Number);
		AreEqual(CancellationToken, copy.First.ReadToken);
		AreEqual(CancellationToken, copy.Second.ReadToken);
	}

	[TestMethod]
	public async Task BothGettersLoadNestedValuesAndRespectDefaults()
	{
		var storage = new SettingsStorage().Set("children", new[] { new SettingsStorage().Set("Number", 7), null });
		var children = (Child[])storage.GetValue(typeof(Child[]), "children");
		var copy = await storage.GetValueAsync<Child[]>("children", cancellationToken: CancellationToken);

		AreEqual(7, children[0].Number);
		AreEqual(children[0].Number, copy[0].Number);
		IsNull(children[1]);
		IsNull(copy[1]);
		AreEqual(12, storage.TryGet("missing", 12));
		AreEqual(12, storage.TryGet(typeof(int), "missing", 12));
		AreEqual(12, await storage.GetValueAsync("missing", 12, CancellationToken));
	}

	[TestMethod]
	public async Task CancelledReadDoesNotStartLoading()
	{
		var storage = new SettingsStorage().Set("child", new SettingsStorage().Set("Number", 1));
		using var source = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
		source.Cancel();
		await ThrowsAsync<OperationCanceledException>(() => storage.GetValueAsync<Child>("child", cancellationToken: source.Token).AsTask());
	}
}
