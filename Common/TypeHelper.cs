namespace Ecng.Common;

using System.Dynamic;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

/// <summary>
/// Provides helper methods for working with types and related operations.
/// </summary>
public static class TypeHelper
{
	private static readonly Type _enumType = typeof(Enum);

	// Explicitly registered constructors and closed generic types can be used by
	// Native AOT without runtime discovery or generation. The JIT fallback stays intact.
	private static readonly ConcurrentDictionary<Type, Func<object[], object>> _registeredFactories = new();
	private sealed class TypeArgumentsComparer : IEqualityComparer<Type[]>
	{
		public bool Equals(Type[] x, Type[] y)
		{
			if (ReferenceEquals(x, y))
				return true;

			if (x is null || y is null || x.Length != y.Length)
				return false;

			for (var i = 0; i < x.Length; i++)
			{
				if (x[i] != y[i])
					return false;
			}

			return true;
		}

		public int GetHashCode(Type[] arguments)
		{
			var hash = new HashCode();
			foreach (var argument in arguments)
				hash.Add(argument);
			return hash.ToHashCode();
		}
	}

	// Structural type-argument lookup avoids scanning generic candidates and
	// allocating GenericTypeArguments arrays on every invocation of Make.
	private static readonly ConcurrentDictionary<Type, ConcurrentDictionary<Type[], Type>> _registeredGenerics = new();

	/// <summary>
	/// Registers an AOT-safe factory for a known type. Registration must happen at startup.
	/// </summary>
	public static void RegisterFactory<T>(Func<object[], T> factory)
	{
		ArgumentNullException.ThrowIfNull(factory);

		if (!_registeredFactories.TryAdd(typeof(T), args => factory(args)))
			throw new InvalidOperationException($"A factory for '{typeof(T)}' is already registered.");
	}

	/// <summary>
	/// Registers a constructed generic type that can be resolved without runtime generic instantiation.
	/// </summary>
	public static void RegisterConstructedGenericType(Type constructedType)
	{
		ArgumentNullException.ThrowIfNull(constructedType);

		if (!constructedType.IsConstructedGenericType)
			throw new ArgumentException("Expected a closed generic type.", nameof(constructedType));

		var definition = constructedType.GetGenericTypeDefinition();

		var types = _registeredGenerics.GetOrAdd(definition,
			static _ => new ConcurrentDictionary<Type[], Type>(new TypeArgumentsComparer()));

		types.TryAdd(constructedType.GenericTypeArguments, constructedType);
	}

	/// <summary>
	/// Creates an instance of the specified type using the given arguments.
	/// </summary>
	/// <param name="type">The type to instantiate.</param>
	/// <param name="args">The constructor arguments.</param>
	/// <returns>Returns the created instance as an object.</returns>
	public static object CreateInstance(this Type type, params object[] args)
		=> type.CreateInstance<object>(args);

	/// <summary>
	/// Creates an instance of a specified type T using the given arguments.
	/// </summary>
	/// <typeparam name="T">The type to instantiate.</typeparam>
	/// <param name="type">The type to instantiate.</param>
	/// <param name="args">The constructor arguments.</param>
	/// <returns>Returns the created instance as T.</returns>
	public static T CreateInstance<T>(this Type type, params object[] args)
	{
		if (type is null)
			throw new ArgumentNullException(nameof(type));

		if (args is null)
			throw new ArgumentNullException(nameof(args));

		var obj = _registeredFactories.TryGetValue(type, out var factory)
			? factory(args)
			: type is ITypeConstructor ctor
				? ctor.CreateInstance(args)
				: Activator.CreateInstance(type, args);

		return obj.To<T>();
	}

	/// <summary>
	/// Makes a generic type using the provided type arguments.
	/// </summary>
	/// <param name="type">The generic type definition.</param>
	/// <param name="args">The type arguments.</param>
	/// <returns>Returns the constructed generic type.</returns>
	public static Type Make(this Type type, params Type[] args)
	{
		if (type is null)
			throw new ArgumentNullException(nameof(type));

		if (args is null)
			throw new ArgumentNullException(nameof(args));


		if (_registeredGenerics.TryGetValue(type, out var registered) &&
			registered.TryGetValue(args, out var constructedType))
			return constructedType;

		// Preserve normal JIT behavior, but give a useful diagnostic on Native AOT.
		if (!RuntimeFeature.IsDynamicCodeSupported)
			throw new NotSupportedException($"Generic instantiation '{type}' is not registered. Call RegisterConstructedGenericType with the closed type before using Make.");

		return type.MakeGenericType(args);
	}

	/// <summary>
	/// Makes a generic type using a list of provided type arguments.
	/// </summary>
	/// <param name="type">The generic type definition.</param>
	/// <param name="args">The type arguments as an IEnumerable.</param>
	/// <returns>Returns the constructed generic type.</returns>
	public static Type Make(this Type type, IEnumerable<Type> args)
	{
		return type.Make([.. args]);
	}

	/// <summary>
	/// Determines whether a type is considered primitive, including common system types.
	/// </summary>
	/// <param name="type">The type to check.</param>
	/// <returns>Returns true if the type is primitive or commonly handled as a primitive.</returns>
	public static bool IsPrimitive(this Type type)
	{
		if (type is null)
			throw new ArgumentNullException(nameof(type));

		return (
			type.IsPrimitive ||
			type.IsEnum() ||
			type == typeof(decimal) ||
			type == typeof(string) ||
			type == typeof(DateTime) ||
			type == typeof(DateTimeOffset) ||
			type == typeof(Guid) ||
			type == typeof(byte[]) ||
			type == typeof(TimeSpan) ||
			type == typeof(DateOnly) ||
			type == typeof(TimeOnly) ||
			type == typeof(TimeZoneInfo)
		);
	}

	/// <summary>
	/// Determines if a type is numeric, including floating-point and decimal types.
	/// </summary>
	/// <param name="type">The type to check.</param>
	/// <returns>Returns true if the type is numeric.</returns>
	public static bool IsNumeric(this Type type)
		=> Type.GetTypeCode(type) switch
		{
			TypeCode.Byte or
			TypeCode.SByte or
			TypeCode.UInt16 or
			TypeCode.UInt32 or
			TypeCode.UInt64 or
			TypeCode.Int16 or
			TypeCode.Int32 or
			TypeCode.Int64 or
			TypeCode.Decimal or
			TypeCode.Double or
			TypeCode.Single
				=> true,
			_ => false,
		};

	/// <summary>
	/// Determines if a type is an integer numeric type.
	/// </summary>
	/// <param name="type">The type to check.</param>
	/// <returns>Returns true if the type is an integer numeric type.</returns>
	public static bool IsNumericInteger(this Type type)
		=> Type.GetTypeCode(type) switch
		{
			TypeCode.Byte or
			TypeCode.SByte or
			TypeCode.UInt16 or
			TypeCode.UInt32 or
			TypeCode.UInt64 or
			TypeCode.Int16 or
			TypeCode.Int32 or
			TypeCode.Int64
				=> true,
			_ => false,
		};

	/// <summary>
	/// Retrieves the type name as a string either in assembly-qualified form or not.
	/// </summary>
	/// <param name="type">The type to convert.</param>
	/// <param name="isAssemblyQualifiedName">True to return the assembly-qualified name.</param>
	/// <returns>Returns the string representation of the type.</returns>
	public static string GetTypeAsString(this Type type, bool isAssemblyQualifiedName)
	{
		if (type is null)
			throw new ArgumentNullException(nameof(type));

		return type.TryGetCSharpAlias().IsEmpty(type.GetTypeName(isAssemblyQualifiedName));
	}

	/// <summary>
	/// Determines whether the specified type is a struct.
	/// </summary>
	/// <param name="type">The type to check.</param>
	/// <returns>Returns true if the type is a struct.</returns>
	public static bool IsStruct(this Type type)
	{
		if (type is null)
			throw new ArgumentNullException(nameof(type));

		return type.IsValueType && !type.IsEnum();
	}

	/// <summary>
	/// Determines whether the specified type is an enum.
	/// </summary>
	/// <param name="type">The type to check.</param>
	/// <returns>Returns true if the type is an enum.</returns>
	public static bool IsEnum(this Type type)
	{
		if (type is null)
			throw new ArgumentNullException(nameof(type));

		//
		// 2 times faster than Type.IsEnum
		//
		return type.BaseType == _enumType;
	}

	/// <summary>
	/// Determines whether the specified type is an attribute.
	/// </summary>
	/// <param name="type">The type to check.</param>
	/// <returns>Returns true if the type is an attribute.</returns>
	public static bool IsAttribute(this Type type)
		=> type.Is<Attribute>();

	/// <summary>
	/// Determines whether the specified type is a delegate.
	/// </summary>
	/// <param name="type">The type to check.</param>
	/// <returns>Returns true if the type is a delegate.</returns>
	public static bool IsDelegate(this Type type)
		=> type.Is<Delegate>();

	/// <summary>
	/// Disposes the source if it implements IDisposable.
	/// </summary>
	/// <typeparam name="TSource">The type of the source.</typeparam>
	/// <param name="source">The instance to dispose.</param>
	public static void DoDispose<TSource>(this TSource source)
	{
		if (source is IDisposable disposable)
			disposable.Dispose();
	}

	/// <summary>
	/// Disposes the source asynchronously if it implements <see cref="IAsyncDisposable"/>.
	/// </summary>
	/// <typeparam name="TSource">The type of the source.</typeparam>
	/// <param name="source">The instance to dispose.</param>
	/// <returns>The disposal operation, or a completed operation for other sources.</returns>
	public static ValueTask DoDisposeAsync<TSource>(this TSource source)
		=> source is IAsyncDisposable disposable ? disposable.DisposeAsync() : default;

	private static readonly Lazy<string> _applicationName = new(() =>
	{
		var asm = Assembly.GetEntryAssembly();
		if (asm is null)
			return "None";
		var attr = asm.GetAttribute<AssemblyTitleAttribute>();
		return attr != null ? attr.Title : asm.GetName().Name;
	});

	/// <summary>
	/// Gets the name of the application.
	/// </summary>
	public static string ApplicationName => _applicationName.Value;

	private static readonly Lazy<string> _applicationNameWithVersion = new(() =>
	{
		var asm = Assembly.GetEntryAssembly();

		if (asm is null)
			return "None";

		return ApplicationName + " v" + asm.GetName().Version;
	});

	/// <summary>
	/// Gets the name of the application with version.
	/// </summary>
	public static string ApplicationNameWithVersion => _applicationNameWithVersion.Value;

	// http://stackoverflow.com/questions/8517159/how-to-detect-at-runtime-that-net-version-4-5-currently-running-your-code

	/// <summary>
	/// Gets the fully qualified name of a type or its assembly-qualified name.
	/// </summary>
	/// <param name="type">The type to convert.</param>
	/// <param name="isAssemblyQualifiedName">Whether to return the assembly-qualified name.</param>
	/// <returns>Returns the string representation of the type name.</returns>
	public static string GetTypeName(this Type type, bool isAssemblyQualifiedName)
	{
		if (type is null)
			throw new ArgumentNullException(nameof(type));

		return isAssemblyQualifiedName
			? type.AssemblyQualifiedName
			: $"{type.FullName}, {type.Assembly.GetName().Name}";
	}

	/// <summary>
	/// Gets the default value for the specified type.
	/// </summary>
	/// <param name="type">The type to get the default value for.</param>
	/// <returns>Returns the default value as an object.</returns>
	public static object GetDefaultValue(this Type type)
	{
		return type.IsValueType ? Activator.CreateInstance(type) : null;
	}

	// http://stackoverflow.com/questions/57383/in-c-how-can-i-rethrow-innerexception-without-losing-stack-trace

	/// <summary>
	/// Generates a salt byte array of the specified size.
	/// </summary>
	/// <param name="saltSize">The size of the salt array to create.</param>
	/// <returns>Returns a byte array representing the salt.</returns>
	public static byte[] GenerateSalt(int saltSize)
#if NET5_0_OR_GREATER
		=> RandomNumberGenerator.GetBytes(saltSize);
#else
	{
		var salt = new byte[saltSize];

		using var saltGen = new RNGCryptoServiceProvider();
		saltGen.GetBytes(salt);

		return salt;
	}
#endif

	/// <summary>
	/// Creates a scope for the specified value with optional ownership.
	/// </summary>
	/// <typeparam name="T">The type of the resource.</typeparam>
	/// <param name="value">The resource to be scoped.</param>
	/// <param name="ownInstance">Whether the scope owns the instance.</param>
	/// <returns>Returns the newly created Scope.</returns>
	public static Scope<T> ToScope<T>(this T value, bool ownInstance = true)
	{
		return new Scope<T>(value, ownInstance);
	}

	/// <summary>
	/// Returns either a single exception or an aggregate if there are multiple exceptions.
	/// </summary>
	/// <param name="errors">A collection of exceptions.</param>
	/// <returns>Returns one exception or an AggregateException.</returns>
	public static Exception SingleOrAggr(this IList<Exception> errors)
	{
		if (errors is null)
			throw new ArgumentNullException(nameof(errors));

		return errors.Count == 1 ? errors[0] : new AggregateException(errors);
	}

	/// <summary>
	/// Checks if a value is null and throws an exception if it is.
	/// </summary>
	/// <typeparam name="T">The reference type to check.</typeparam>
	/// <param name="value">The value to check for null.</param>
	/// <param name="paramName">The name of the parameter.</param>
	/// <returns>Returns the provided value if not null.</returns>
	public static T CheckOnNull<T>(this T value, string paramName = "value")
		where T : class
	{
		if (value is null)
			throw new ArgumentNullException(paramName);

		return value;
	}

	/// <summary>
	/// Retrieves the platform attribute for the specified type.
	/// </summary>
	/// <param name="type">The type to inspect.</param>
	/// <returns>Returns the platform value defined by TargetPlatformAttribute or AnyCPU.</returns>
	public static Platforms GetPlatform(this Type type) => type.GetAttribute<TargetPlatformAttribute>()?.Platform ?? Platforms.AnyCPU;

	/// <summary>
	/// Extracts the high word from the integer.
	/// </summary>
	/// <param name="iValue">The integer value.</param>
	/// <returns>Returns the high word.</returns>
	public static int HiWord(this int iValue)
	{
		return (iValue >> 16) & 0xFFFF;
	}

	/// <summary>
	/// Extracts the low word from the integer.
	/// </summary>
	/// <param name="iValue">The integer value.</param>
	/// <returns>Returns the low word.</returns>
	public static int LoWord(this int iValue)
	{
		return iValue & 0xFFFF;
	}

	// https://stackoverflow.com/a/30528667

	/// <summary>
	/// Checks if a dynamic or regular object has a property with the specified name.
	/// </summary>
	/// <param name="settings">The object to inspect.</param>
	/// <param name="name">The property name.</param>
	/// <returns>Returns true if the property exists.</returns>
	public static bool HasProperty(this object settings, string name)
	{
		if (settings is ExpandoObject)
			return ((IDictionary<string, object>)settings).ContainsKey(name);

		return settings.GetType().GetProperty(name) != null;
	}

	/// <summary>
	/// Indicates whether a type is the specified base type or derives from it.
	/// </summary>
	/// <typeparam name="TBase">The base type to check.</typeparam>
	/// <param name="type">The type to compare.</param>
	/// <param name="canSame">Allows checking if the types are the same.</param>
	/// <returns>Returns true if type is or derives from the base type.</returns>
	public static bool Is<TBase>(this Type type, bool canSame = true)
		=> type.Is(typeof(TBase), canSame);

	/// <summary>
	/// Indicates whether a type is the specified base type or derives from it.
	/// </summary>
	/// <param name="type">The type to compare.</param>
	/// <param name="baseType">The base type.</param>
	/// <param name="canSame">Allows checking if the types are the same.</param>
	/// <returns>Returns true if type is or derives from the base type.</returns>
	public static bool Is(this Type type, Type baseType, bool canSame = true)
		=> baseType.CheckOnNull(nameof(baseType)).IsAssignableFrom(type) && (canSame || type != baseType);

	/// <summary>
	/// Determines if the specified type is generated by a compiler.
	/// </summary>
	/// <param name="type">The type to check.</param>
	/// <returns>Returns true if the type has a CompilerGeneratedAttribute.</returns>
	public static bool IsAutoGenerated(this Type type)
		=> type.GetAttribute<CompilerGeneratedAttribute>() is not null;

	/// <summary>
	/// Ensures the static constructor for a type is run.
	/// </summary>
	/// <param name="type">The type to use.</param>
	public static void EnsureRunClass(this Type type)
		=> RuntimeHelpers.RunClassConstructor(type.TypeHandle);

	/// <summary>
	/// Checks if a string is a valid web link.
	/// </summary>
	/// <param name="link">The link to check.</param>
	/// <returns>Returns true if the link is a valid absolute URI.</returns>
	public static bool IsValidWebLink(this string link)
		=> Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.IsWebLink();

	/// <summary>
	/// Checks if a URI is a web-based link (http, https, or ftp).
	/// </summary>
	/// <param name="uri">The URI to check.</param>
	/// <returns>Returns true if the URI is web-based.</returns>
	public static bool IsWebLink(this Uri uri)
		=> uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeFtp;

	/// <summary>
	/// Returns the size in bytes of an unmanaged type T.
	/// </summary>
	/// <typeparam name="T">The unmanaged type.</typeparam>
	/// <returns>The size in bytes of the specified type.</returns>
	public static int SizeOf<T>()
	{
		return SizeOf(typeof(T));
	}

	/// <summary>
	/// Returns the size in bytes of the specified unmanaged type.
	/// </summary>
	/// <param name="type">The type whose size is to be computed.</param>
	/// <returns>The size in bytes of the specified type.</returns>
	public static int SizeOf(this Type type)
	{
		if (type.IsDateTime())
			type = typeof(long);
		else if (type == typeof(TimeSpan))
			type = typeof(long);
		else if (type.IsEnum())
			type = type.GetEnumBaseType();
		else if (type == typeof(bool))
			type = typeof(byte);
		else if (type == typeof(char))
			type = typeof(short);

		// Marshal.SizeOf answers from interop metadata, which a NativeAOT build only carries for types it
		// saw marshalled; asking it for a primitive throws there. Primitives have a fixed size anyway.
		return Type.GetTypeCode(type) switch
		{
			TypeCode.Byte or TypeCode.SByte => sizeof(byte),
			TypeCode.Int16 or TypeCode.UInt16 => sizeof(short),
			TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Single => sizeof(int),
			TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Double => sizeof(long),
			TypeCode.Decimal => sizeof(decimal),
			_ => Marshal.SizeOf(type),
		};
	}

	/// <summary>
	/// Enters a synchronized scope for thread-safe operations on the <see cref="ISynchronizable"/>.
	/// </summary>
	/// <param name="sync"><see cref="ISynchronizable"/></param>
	/// <returns>A <see cref="Lock.Scope"/> that represents the synchronized scope.</returns>
	public static Lock.Scope EnterScope(this ISynchronizable sync)
		=> sync.CheckOnNull(nameof(sync)).SyncRoot.EnterScope();
}