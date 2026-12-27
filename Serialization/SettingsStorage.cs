namespace Ecng.Serialization;

using System.Collections;
using System.Collections.Generic;

using Ecng.Collections;
using Ecng.Common;

/// <summary>
/// Provides a synchronized storage for application settings with support for XML serialization.
/// </summary>
public class SettingsStorage : SynchronizedDictionary<string, object>
{
	private readonly JsonReader _reader;
	private readonly Func<JsonReader, SettingsStorage, string, Type, CancellationToken, ValueTask<object>> _readJson;
	private readonly CancellationToken _readToken;

	/// <summary>
	/// Initializes a new instance of the <see cref="SettingsStorage"/> class.
	/// </summary>
	public SettingsStorage()
		: base(StringComparer.InvariantCultureIgnoreCase)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SettingsStorage"/> class using the specified JSON reader and delegate for reading JSON.
	/// </summary>
	/// <param name="reader">The JSON reader used for deserialization.</param>
	/// <param name="readJson">The delegate to read JSON values.</param>
	/// <param name="cancellationToken">The default cancellation token for reads from the JSON reader.</param>
	internal SettingsStorage(JsonReader reader, Func<JsonReader, SettingsStorage, string, Type, CancellationToken, ValueTask<object>> readJson, CancellationToken cancellationToken)
		: this()
	{
		_reader = reader ?? throw new ArgumentNullException(nameof(reader));
		_readJson = readJson ?? throw new ArgumentNullException(nameof(readJson));
		_readToken = cancellationToken;
	}

	/// <summary>
	/// Gets the names of all stored settings.
	/// </summary>
	public IEnumerable<string> Names => this.SyncGet(d => d.Keys.ToArray());

	/// <summary>
	/// Sets the value for a specified setting name.
	/// </summary>
	/// <typeparam name="T">The type of the value to set.</typeparam>
	/// <param name="name">The name of the setting.</param>
	/// <param name="value">The value to set.</param>
	/// <returns>The current instance of <see cref="SettingsStorage"/>.</returns>
	public SettingsStorage Set<T>(string name, T value)
	{
		SetValue(name, value);
		return this;
	}

	/// <summary>
	/// Ensures that the current instance is not used as a reader.
	/// </summary>
	private void EnsureIsNotReader()
	{
		if (_reader != null)
			throw new InvalidOperationException("_reader != null");
	}

	/// <summary>
	/// Sets the value for a specified setting name.
	/// </summary>
	/// <typeparam name="T">The type of the value being set.</typeparam>
	/// <param name="name">The name of the setting.</param>
	/// <param name="value">The value to set.</param>
	public void SetValue<T>(string name, T value)
	{
		EnsureIsNotReader();

		this[name.ThrowIfEmpty(nameof(name))] = value;
	}

	/// <summary>
	/// Determines whether the storage contains a setting with the specified name.
	/// </summary>
	/// <param name="name">The name of the setting.</param>
	/// <returns><c>true</c> if the setting exists; otherwise, <c>false</c>.</returns>
	public bool Contains(string name)
	{
		return ContainsKey(name.ThrowIfEmpty(nameof(name)));
	}

	/// <summary>
	/// Determines whether the storage contains a setting with the given key.
	/// </summary>
	/// <param name="key">The key of the setting.</param>
	/// <returns><c>true</c> if the key exists; otherwise, <c>false</c>.</returns>
	public override bool ContainsKey(string key)
	{
		EnsureIsNotReader();

		return base.ContainsKey(key);
	}

	/// <summary>
	/// Gets or sets the deep level of deserialization.
	/// </summary>
	internal int DeepLevel { get; set; }

	/// <summary>
	/// Asynchronously gets the value of a setting with the specified name and converts it to the specified type.
	/// </summary>
	/// <typeparam name="T">The expected type of the value.</typeparam>
	/// <param name="name">The name of the setting.</param>
	/// <param name="defaultValue">The default value if the setting is not found.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A <see cref="ValueTask{T}"/> representing the asynchronous operation producing the value converted to type <typeparamref name="T"/>.</returns>
	public async ValueTask<T> GetValueAsync<T>(string name, T defaultValue = default, CancellationToken cancellationToken = default)
		=> (T)await GetValueAsync(typeof(T), name, defaultValue, cancellationToken).NoWait();

	/// <summary>
	/// Asynchronously gets the value of a setting with the specified name and converts it to the given type.
	/// </summary>
	/// <param name="type">The expected type of the value.</param>
	/// <param name="name">The name of the setting.</param>
	/// <param name="defaultValue">The default value if the setting is not found.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation producing the setting value converted to the specified type.</returns>
	public async ValueTask<object> GetValueAsync(Type type, string name, object defaultValue = default, CancellationToken cancellationToken = default)
	{
		if (type is null)
			throw new ArgumentNullException(nameof(type));

		if (name.IsEmpty())
			throw new ArgumentNullException(nameof(name));

		if (_reader != null && !cancellationToken.CanBeCanceled)
			cancellationToken = _readToken;

		cancellationToken.ThrowIfCancellationRequested();

		if (_reader != null)
			return await _readJson(_reader, this, name, type, cancellationToken).NoWait() ?? defaultValue;

		if (!TryGetValue(name, out var value))
			return defaultValue;

		if (value is SettingsStorage storage)
		{
			if (typeof(SettingsStorage).Is(type))
				return storage;

			var t = type.GetUnderlyingType() ?? type;

			return await storage.LoadPersistableAsync(t, cancellationToken).NoWait();
		}
		else if (value is object[] entries && !type.IsArray && type.GetGenericType(typeof(IDictionary<,>)) is { } dictionary)
			return await ReadDictionaryAsync(type, dictionary, entries, cancellationToken).NoWait();
		else if (type.IsCollection() && type.GetItemType().IsPersistable())
		{
			if (value is null)
				return default;

			var elemType = type.GetItemType();
			var items = ((IEnumerable)value).Cast<SettingsStorage>().ToArray();
			var typedArr = elemType.CreateArray(items.Length);

			for (var i = 0; i < items.Length; i++)
			{
				if (items[i] is not null)
					typedArr.SetValue(await items[i].LoadPersistableAsync(elemType, cancellationToken).NoWait(), i);
			}

			return typedArr.To(type);
		}
		else if (type == typeof(SecureString) && value is string str)
		{
			value = SecureStringHelper.Decrypt(str.Base64());
		}

		return value.To(type);
	}

	internal static async ValueTask<IDictionary> ReadDictionaryAsync(Type type, Type dictionary, object[] entries, CancellationToken cancellationToken)
	{
		if (entries is null)
			return null;

		var args = dictionary.GetGenericArguments();
		var result = (type.IsInterface ? typeof(Dictionary<,>).Make(args) : type).CreateInstance<IDictionary>();

		foreach (var item in entries)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (item is not SettingsStorage entry)
				throw new InvalidDataException("Expected a dictionary entry.");

			var key = await entry.GetValueAsync(args[0], nameof(DictionaryEntry.Key), cancellationToken: cancellationToken).NoWait();
			var value = await entry.GetValueAsync(args[1], nameof(DictionaryEntry.Value), cancellationToken: cancellationToken).NoWait();
			result.Add(key, value);
		}

		return result;
	}
}
