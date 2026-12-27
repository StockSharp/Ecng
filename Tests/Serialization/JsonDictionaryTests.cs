namespace Ecng.Tests.Serialization;

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;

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

	private sealed class Envelope<T> : IAsyncPersistable
	{
		public T Data { get; set; }
		public int Marker { get; set; }

		public async Task LoadAsync(SettingsStorage storage, CancellationToken cancellationToken)
		{
			Data = await storage.GetValueAsync<T>(nameof(Data), cancellationToken: cancellationToken);
			Marker = storage.GetValue<int>(nameof(Marker));
		}

		public Task SaveAsync(SettingsStorage storage, CancellationToken cancellationToken)
		{
			storage.Set(nameof(Data), Data).Set(nameof(Marker), Marker);
			return Task.CompletedTask;
		}
	}

	private async Task<T> RoundTripProperty<T>(T value, bool fill)
	{
		var copy = await RoundTrip(new Envelope<T> { Data = value, Marker = 17 }, fill);
		AreEqual(17, copy.Marker);
		return copy.Data;
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task ReadOnlyDictionaries(bool fill)
	{
		var data = new ReadOnlyDictionary<string, int?>(new Dictionary<string, int?> { ["A"] = 1, ["a"] = null });
		IReadOnlyDictionary<string, int?> view = data;
		var copy = await RoundTripProperty(view, fill);
		AreEqual(2, copy.Count);
		AreEqual(1, copy["A"]);
		IsNull(copy["a"]);
		IsTrue((await RoundTrip(data, fill)).ContainsKey("a"));
		AreEqual(0, (await RoundTrip<IReadOnlyDictionary<int, string>>(new Dictionary<int, string>(), fill)).Count);
		IsNull(await RoundTripProperty<IReadOnlyDictionary<int, string>>(null, fill));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task GenericOnlyAndSortedDictionaries(bool fill)
	{
		var data = new SynchronizedDictionary<int, string> { [42] = "answer" };
		AreEqual("answer", (await RoundTrip(data, fill))[42]);
		AreEqual("answer", (await RoundTripProperty<IDictionary<int, string>>(data, fill))[42]);
		AreEqual(4, (await RoundTrip(new SortedDictionary<int, decimal> { [4] = 3.5m }, fill)).Keys.Single());
		AreEqual("x", (await RoundTrip(new SortedList<int, string> { [2] = "x" }, fill))[2]);
		var concurrent = new ConcurrentDictionary<Guid, long>();
		var key = Guid.NewGuid();
		concurrent[key] = long.MaxValue;
		AreEqual(long.MaxValue, (await RoundTripProperty(concurrent, fill))[key]);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task ImmutableAndFrozenDictionaries(bool fill)
	{
		var data = ImmutableDictionary<Guid, int>.Empty.Add(Guid.Empty, 7);
		AreEqual(7, (await RoundTrip(data, fill))[Guid.Empty]);
		AreEqual(7, (await RoundTripProperty<IImmutableDictionary<Guid, int>>(data, fill))[Guid.Empty]);
		AreEqual(7, (await RoundTrip(data.ToImmutableSortedDictionary(), fill))[Guid.Empty]);
		AreEqual(7, (await RoundTripProperty(data.ToFrozenDictionary(), fill))[Guid.Empty]);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task UntypedDictionaries(bool fill)
	{
		var data = new Hashtable { ["one"] = 1L, [2L] = "two", ["null"] = null };
		var copy = await RoundTripProperty<IDictionary>(data, fill);
		AreEqual(3, copy.Count);
		AreEqual("two", copy[2L]);
		IsNull(copy["null"]);
		AreEqual(1L, (await RoundTrip(data, fill))["one"]);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task NestedDictionaries(bool fill)
	{
		var data = new Dictionary<int, IReadOnlyDictionary<DayOfWeek, Message>>
		{
			[9] = new Dictionary<DayOfWeek, Message> { [DayOfWeek.Sunday] = new() { Sequence = 42 } },
			[8] = null,
		};
		var copy = await RoundTripProperty(data, fill);
		AreEqual(42, copy[9][DayOfWeek.Sunday].Sequence);
		IsNull(copy[8]);
	}

	[TestMethod]
	public async Task EntryFormatPreservesTypedKeys()
	{
		const string json = """[{"Key":42,"Value":"answer"}]""";
		var serializer = new JsonSerializer<Dictionary<int, string>> { Encoding = JsonHelper.UTF8NoBom };
		var data = await serializer.DeserializeAsync(json.UTF8(), CancellationToken);
		AreEqual("answer", data[42]);
		AreEqual(json, (await serializer.SerializeAsync(data, CancellationToken)).UTF8());
	}

	[TestMethod]
	public async Task IgnoreNullValuesPreservesKeys()
	{
		var serializer = JsonSerializer<Dictionary<string, int?>>.CreateDefault();
		using var stream = new MemoryStream();
		await serializer.SerializeAsync(new() { ["x"] = null }, stream, CancellationToken);
		stream.Position = 0;
		var copy = await serializer.DeserializeAsync(stream, CancellationToken);
		AreEqual(1, copy.Count);
		IsNull(copy["x"]);
	}

	[TestMethod]
	[DataRow("""[{"Value":1}]""")]
	[DataRow("""[{"Key":null,"Value":1}]""")]
	[DataRow("""[{"Key":1}]""")]
	[DataRow("""[null]""")]
	public async Task InvalidEntryIsRejected(string json)
	{
		using var stream = new MemoryStream(json.UTF8());
		var serializer = new JsonSerializer<Dictionary<int, int>>();
		await ThrowsAsync<InvalidDataException>(() => serializer.DeserializeAsync(stream, CancellationToken).AsTask());
	}

	[TestMethod]
	public async Task DuplicateKeysAreNotOverwritten()
	{
		using var stream = new MemoryStream("""[{"Key":1,"Value":2},{"Key":1,"Value":3}]""".UTF8());
		var serializer = new JsonSerializer<Dictionary<int, int>>();
		await ThrowsAsync<ArgumentException>(() => serializer.DeserializeAsync(stream, CancellationToken).AsTask());
	}

	private sealed class ReadOnlyMap(IDictionary<int, string> source) : IReadOnlyDictionary<int, string>
	{
		public string this[int key] => source[key];
		public IEnumerable<int> Keys => source.Keys;
		public IEnumerable<string> Values => source.Values;
		public int Count => source.Count;
		public bool ContainsKey(int key) => source.ContainsKey(key);
		public bool TryGetValue(int key, out string value) => source.TryGetValue(key, out value);
		public IEnumerator<KeyValuePair<int, string>> GetEnumerator() => source.GetEnumerator();
		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task ReadOnlyInterfaceOnly(bool fill)
	{
		var data = new ReadOnlyMap(new Dictionary<int, string> { [42] = "answer" });
		AreEqual("answer", (await RoundTrip(data, fill))[42]);
		AreEqual("answer", (await RoundTripProperty<IReadOnlyDictionary<int, string>>(data, fill))[42]);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task DictionaryValueTypes(bool fill)
	{
		var instant = new DateTime(2026, 12, 27, 4, 5, 6, DateTimeKind.Utc).AddTicks(123);
		var dates = await RoundTripProperty(new Dictionary<DateTime, TimeSpan> { [instant] = TimeSpan.FromTicks(1234) }, fill);
		AreEqual(TimeSpan.FromTicks(1234), dates[instant]);
		AreEqual(DateTimeKind.Utc, dates.Keys.Single().Kind);
		var bytes = await RoundTrip(new Dictionary<DayOfWeek, byte[]> { [DayOfWeek.Friday] = [0, 1, 255] }, fill);
		IsTrue(bytes[DayOfWeek.Friday].SequenceEqual(new byte[] { 0, 1, 255 }));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task CollectionsAndDictionariesNestInBothDirections(bool fill)
	{
		var data = new List<IReadOnlyDictionary<string, IReadOnlyList<Message>>>
		{
			new Dictionary<string, IReadOnlyList<Message>> { ["test"] = new Message[] { new() { Sequence = 42 }, null } },
			null,
		};
		var copy = await RoundTripProperty(data, fill);
		AreEqual(42, copy[0]["test"][0].Sequence);
		IsNull(copy[0]["test"][1]);
		IsNull(copy[1]);
		var array = await RoundTrip(new Dictionary<int, decimal?[]>[] { new() { [1] = [1.25m, null] } }, fill);
		AreEqual(1.25m, array[0][1][0]);
		IsNull(array[0][1][1]);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task OtherCollectionTypes(bool fill)
	{
		int[] numbers = [3, 1, 2];
		AreEqual(3, (await RoundTripProperty<IList<int>>(numbers, fill))[0]);
		AreEqual(3, (await RoundTripProperty<IReadOnlyCollection<int>>(numbers, fill)).Count);
		IsTrue((await RoundTripProperty(new ReadOnlyCollection<int>(numbers), fill)).SequenceEqual(numbers));
		IsTrue((await RoundTripProperty<ISet<int>>(new HashSet<int>(numbers), fill)).SetEquals(numbers));
		IsTrue((await RoundTrip<IReadOnlySet<int>>(new HashSet<int>(numbers), fill)).SetEquals(numbers));
		AreEqual(1, (await RoundTrip(new SortedSet<int>(numbers), fill)).Min);
		IsTrue((await RoundTripProperty(new Queue<int>(numbers), fill)).SequenceEqual(numbers));
		IsTrue((await RoundTrip(new Stack<int>(numbers), fill)).SequenceEqual(numbers.Reverse()));
	}

	[TestMethod]
	public async Task AlreadyTypedCollectionsAreNotReloaded()
	{
		var messages = new[] { new Message { Sequence = 3 } };
		var settings = new SettingsStorage().Set("messages", messages);
		AreSame(messages, settings.GetValue<Message[]>("messages"));
		AreSame(messages, await settings.GetValueAsync<IReadOnlyList<Message>>("messages", cancellationToken: CancellationToken));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task DateOnlyAndTimeOnly(bool fill)
	{
		var day = new DateOnly(2024, 2, 29);
		var time = new TimeOnly(15, 30, 42).Add(TimeSpan.FromTicks(1234));
		var copy = await RoundTripProperty(new Dictionary<DateOnly, TimeOnly?> { [day] = time, [day.AddDays(1)] = null }, fill);
		AreEqual(time, copy[day]);
		IsNull(copy[day.AddDays(1)]);
	}

	[TestMethod]
	public async Task UnsignedKeysAndDecimalValuesKeepAllDigits()
	{
		var data = new Dictionary<ulong, decimal> { [ulong.MaxValue] = decimal.MaxValue, [0] = decimal.MinValue };
		var copy = await RoundTrip(data, true);
		AreEqual(decimal.MaxValue, copy[ulong.MaxValue]);
		AreEqual(decimal.MinValue, copy[0]);
	}

	[TestMethod]
	public async Task EnumKeysAndReadOnlyValuesInSettings()
	{
		var serializer = JsonSerializer<SettingsStorage>.CreateDefault();
		var source = new SettingsStorage().Set("map", new Dictionary<DayOfWeek, string> { [DayOfWeek.Friday] = "open" });
		using var stream = new MemoryStream();
		await serializer.SerializeAsync(source, stream, CancellationToken);
		stream.Position = 0;
		var settings = await serializer.DeserializeAsync(stream, CancellationToken);
		var sync = settings.GetValue<IReadOnlyDictionary<DayOfWeek, string>>("map");
		var asyncCopy = await settings.GetValueAsync<IReadOnlyDictionary<DayOfWeek, string>>("map", cancellationToken: CancellationToken);
		AreEqual("open", sync[DayOfWeek.Friday]);
		AreEqual("open", asyncCopy[DayOfWeek.Friday]);
		IsTrue(((IDictionary<DayOfWeek, string>)sync).IsReadOnly);
	}

	[TestMethod]
	public async Task InMemoryDictionaryCanBeReadAsReadOnlyOrMutable()
	{
		var data = new SynchronizedDictionary<string, int> { ["key"] = 42 };
		var storage = new SettingsStorage().Set("map", data);
		var view = await storage.GetValueAsync<IReadOnlyDictionary<string, int>>("map", cancellationToken: CancellationToken);
		AreEqual(42, view["key"]);
		var map = new SettingsStorage().Set("view", view).GetValue<Dictionary<string, int>>("view");
		AreEqual(42, map["key"]);
	}
}
