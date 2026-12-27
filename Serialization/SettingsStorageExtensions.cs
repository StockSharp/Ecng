namespace Ecng.Serialization;

/// <summary>Synchronous access to settings for callers that cannot await.</summary>
public static class SettingsStorageExtensions
{
	/// <summary>Reads a typed value, falling back to the supplied default for a missing setting.</summary>
	public static T GetValue<T>(this SettingsStorage storage, string name, T defaultValue = default)
		=> (T)storage.GetValue(typeof(T), name, defaultValue);

	/// <summary>Reads a setting using its runtime type.</summary>
	public static object GetValue(this SettingsStorage storage, Type type, string name, object defaultValue = default)
		=> AsyncHelper.Run(() => storage.GetValueAsync(type, name, defaultValue));

	/// <summary>Reads a typed setting or its default value.</summary>
	public static T TryGet<T>(this SettingsStorage storage, string name, T defaultValue = default)
		=> storage.GetValue(name, defaultValue);

	/// <summary>Reads a setting by type or returns its default value.</summary>
	public static object TryGet(this SettingsStorage storage, Type type, string name, object defaultValue = default)
		=> storage.GetValue(type, name, defaultValue);
}
