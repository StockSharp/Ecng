namespace Ecng.Tests.Serialization;

using Ecng.Serialization;

/// <summary>Dictionary values in JSON documents and persistable properties.</summary>
[TestClass]
public class JsonDictionaryTests : BaseTestClass
{
	private sealed class Message : IAsyncPersistable
	{
		public Dictionary<long, string> Titles { get; set; }
		public IDictionary<string, decimal?> Prices { get; set; }
		public int Sequence { get; set; }

		async Task IAsyncPersistable.LoadAsync(SettingsStorage storage, CancellationToken cancellationToken)
		{
			Titles = await storage.GetValueAsync<Dictionary<long, string>>(nameof(Titles), cancellationToken: cancellationToken);
			Prices = storage.GetValue<IDictionary<string, decimal?>>(nameof(Prices));
			Sequence = storage.GetValue<int>(nameof(Sequence));
		}

		Task IAsyncPersistable.SaveAsync(SettingsStorage storage, CancellationToken cancellationToken)
		{
			storage.Set(nameof(Titles), Titles).Set(nameof(Prices), Prices).Set(nameof(Sequence), Sequence);
			return Task.CompletedTask;
		}
	}

	private async Task<T> RoundTrip<T>(T value, bool fill)
	{
		var serializer = new JsonSerializer<T> { FillMode = fill };
		using var stream = new MemoryStream();
		await serializer.SerializeAsync(value, stream, CancellationToken);
		stream.Position = 0;
		return await serializer.DeserializeAsync(stream, CancellationToken);
	}

	/// <summary>Keys retain their types and case, and the next property remains readable.</summary>
	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task DictionaryProperties(bool fill)
	{
		var copy = await RoundTrip(new Message
		{
			Titles = new() { [51] = "Terminal", [long.MaxValue] = "Designer" },
			Prices = new Dictionary<string, decimal?> { ["ABC"] = 1.25m, ["abc"] = null, [""] = 0m },
			Sequence = 9,
		}, fill);

		AreEqual(2, copy.Titles.Count);
		AreEqual("Terminal", copy.Titles[51]);
		AreEqual("Designer", copy.Titles[long.MaxValue]);
		AreEqual(3, copy.Prices.Count);
		AreEqual(1.25m, copy.Prices["ABC"]);
		IsNull(copy.Prices["abc"]);
		AreEqual(0m, copy.Prices[""]);
		AreEqual(9, copy.Sequence);
	}

	/// <summary>Top-level dictionaries support persistable values, empty dictionaries and null.</summary>
	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task DictionaryRoot(bool fill)
	{
		var original = new Dictionary<DayOfWeek, Message>
		{
			[DayOfWeek.Friday] = new() { Titles = [], Sequence = 42 },
		};
		var message = (await RoundTrip(original, fill))[DayOfWeek.Friday];
		AreEqual(42, message.Sequence);
		AreEqual(0, message.Titles.Count);
		IsNull(message.Prices);
	}
}
