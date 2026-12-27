namespace Ecng.Serialization;

using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;

using Ecng.Collections;

/// <summary>Maps dictionaries to the JSON array of key/value pairs without converting keys to property names.</summary>
internal abstract class JsonDictionary
{
	private static readonly ConcurrentDictionary<Type, JsonDictionary> _cache = new();

	public static JsonDictionary Get(Type type)
		=> _cache.GetOrAdd(type, static t =>
		{
			if (t.IsArray)
				return null;

			var contract = t.GetGenericType(typeof(IDictionary<,>)) ?? t.GetGenericType(typeof(IReadOnlyDictionary<,>));

			if (contract is not null)
				return typeof(Typed<,>).Make(contract.GetGenericArguments()).CreateInstance<JsonDictionary>();

			return t.Is<IDictionary>() ? new Typed<object, object>() : null;
		});

	public abstract IEnumerable<DictionaryEntry> Entries(object value);
	public abstract ValueTask<object> ReadAsync(Type type, IEnumerable entries, CancellationToken cancellationToken);

	private static IEnumerable<DictionaryEntry> ReadEntries(object[] entries)
	{
		foreach (var item in entries)
		{
			if (item is not SettingsStorage entry || !entry.TryGetValue(nameof(DictionaryEntry.Key), out var key) || key is null)
				throw new InvalidDataException("A dictionary entry requires a key.");

			entry.TryGetValue(nameof(DictionaryEntry.Value), out var value);
			yield return new DictionaryEntry(key, value);
		}
	}

	private sealed class Typed<TKey, TValue> : JsonDictionary
	{
		public override IEnumerable<DictionaryEntry> Entries(object value)
		{
			if (value is IEnumerable<KeyValuePair<TKey, TValue>> pairs)
			{
				if (value is ISynchronizedCollection<KeyValuePair<TKey, TValue>> sync)
					pairs = sync.SyncGet(d => d.ToArray());

				foreach (var pair in pairs)
					yield return new DictionaryEntry(pair.Key, pair.Value);
			}
			else
			{
				foreach (DictionaryEntry pair in (IDictionary)value)
					yield return pair;
			}
		}

		public override async ValueTask<object> ReadAsync(Type type, IEnumerable entries, CancellationToken cancellationToken)
		{
			if (entries is null)
				return null;

			var result = type.Is<IDictionary<TKey, TValue>>() && !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) is not null
				? type.CreateInstance<IDictionary<TKey, TValue>>()
				: new Dictionary<TKey, TValue>(entries is ICollection collection ? collection.Count : 0);

			var pairs = entries is object[] raw
				? ReadEntries(raw)
				: Get(entries.GetType())?.Entries(entries) ?? throw new InvalidDataException("Expected dictionary entries.");

			foreach (var pair in pairs)
			{
				cancellationToken.ThrowIfCancellationRequested();

				if (pair.Value is null && default(TValue) is not null)
					throw new InvalidDataException("The dictionary value cannot be null.");

				result.Add(
					(TKey)await SettingsStorage.ConvertValueAsync(typeof(TKey), pair.Key, cancellationToken).NoWait(),
					(TValue)await SettingsStorage.ConvertValueAsync(typeof(TValue), pair.Value, cancellationToken).NoWait());
			}

			if (type == typeof(IReadOnlyDictionary<TKey, TValue>) || type == typeof(ReadOnlyDictionary<TKey, TValue>))
				return new ReadOnlyDictionary<TKey, TValue>(result);

			if (type.IsInstanceOfType(result))
				return result;

			if (type == typeof(ImmutableDictionary<TKey, TValue>) || type == typeof(IImmutableDictionary<TKey, TValue>))
				return result.ToImmutableDictionary();

			if (type == typeof(ImmutableSortedDictionary<TKey, TValue>))
				return result.ToImmutableSortedDictionary();

			if (type == typeof(FrozenDictionary<TKey, TValue>))
				return result.ToFrozenDictionary();

			return type.CreateInstance(result);
		}
	}
}
