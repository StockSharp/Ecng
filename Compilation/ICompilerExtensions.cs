namespace Ecng.Compilation;

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

/// <summary>
/// Provides extension methods for the ICompiler interface and compilation results.
/// </summary>
public static class ICompilerExtensions
{
	private sealed record CachedImage(DateTime WriteTime, long Length, byte[] Body);

	// Every compilation pulls in the whole framework surface, tens of megabytes of it, and nothing
	// upstream holds on to the images. Keyed by file system so the cache dies together with it.
	private static readonly ConditionalWeakTable<IFileSystem, ConcurrentDictionary<string, CachedImage>> _refImages = new();

	/// <summary>
	/// Gets the runtime directory path where the System.Object assembly is located.
	/// </summary>
	public static string RuntimePath { get; } = Path.GetDirectoryName(typeof(object).Assembly.Location);

	/// <summary>
	/// Combines the runtime directory path with the given assembly name.
	/// </summary>
	/// <param name="assemblyName">The name of the assembly file.</param>
	/// <returns>The full path to the assembly in the runtime directory.</returns>
	public static string ToFullRuntimePath(this string assemblyName)
		=> Path.Combine(RuntimePath, assemblyName);

	/// <summary>
	/// Determines whether the given compilation result contains any errors.
	/// </summary>
	/// <param name="result">The compilation result to check.</param>
	/// <returns><c>true</c> if there are errors; otherwise, <c>false</c>.</returns>
	public static bool HasErrors(this CompilationResult result)
		=> result.CheckOnNull(nameof(result)).Errors.HasErrors();

	/// <summary>
	/// Determines whether the given collection of compilation errors contains any errors.
	/// </summary>
	/// <param name="errors">The collection of compilation errors to check.</param>
	/// <returns><c>true</c> if there are errors; otherwise, <c>false</c>.</returns>
	public static bool HasErrors(this IEnumerable<CompilationError> errors)
		=> errors.CheckOnNull(nameof(errors)).ErrorsOnly().Any();

	/// <summary>
	/// Compiles the provided source code using the specified compiler and references.
	/// </summary>
	/// <param name="compiler">The compiler instance.</param>
	/// <param name="name">The name of the compilation unit.</param>
	/// <param name="source">The source code as a string.</param>
	/// <param name="refs">A collection of reference paths.</param>
	/// <param name="fileSystem">The file system to use.</param>
	/// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
	/// <returns>A task representing the asynchronous compilation, containing the compilation result.</returns>
	public static Task<CompilationResult> Compile(this ICompiler compiler, string name, string source, IEnumerable<string> refs, IFileSystem fileSystem, CancellationToken cancellationToken = default)
		=> Compile(compiler, name, [source], refs, fileSystem, cancellationToken);

	/// <summary>
	/// Compiles the provided source code using the specified compiler and references.
	/// </summary>
	/// <param name="compiler">The compiler instance.</param>
	/// <param name="name">The name of the compilation unit.</param>
	/// <param name="sources">The source code files as strings.</param>
	/// <param name="refs">A collection of reference paths.</param>
	/// <param name="fileSystem">The file system to use.</param>
	/// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
	/// <returns>A task representing the asynchronous compilation, containing the compilation result.</returns>
	public static Task<CompilationResult> Compile(this ICompiler compiler, string name, IEnumerable<string> sources, IEnumerable<string> refs, IFileSystem fileSystem, CancellationToken cancellationToken = default)
		=> compiler.Compile(name, sources, refs.Select(r => ToRef(r, fileSystem)), cancellationToken);

	/// <summary>
	/// Reads the file at the given path and returns its file name and binary content.
	/// The content is cached per file system and re-read only once the file's last write time or
	/// length changes, so the same image instance is handed out to repeated compilations.
	/// </summary>
	/// <param name="path">The path to the reference file.</param>
	/// <param name="fileSystem">The file system to use.</param>
	/// <returns>A tuple containing the file name and its binary content.</returns>
	public static (string name, byte[] body) ToRef(this string path, IFileSystem fileSystem)
	{
		if (fileSystem is null)
			throw new ArgumentNullException(nameof(fileSystem));

		var name = Path.GetFileName(path);

		// A missing file has to fail the way reading it would.
		if (!fileSystem.FileExists(path))
			return (name, fileSystem.ReadAllBytes(path));

		var writeTime = fileSystem.GetLastWriteTimeUtc(path);
		var length = fileSystem.GetFileLength(path);
		var images = _refImages.GetOrCreateValue(fileSystem);

		if (images.TryGetValue(path, out var cached) && cached.WriteTime == writeTime && cached.Length == length)
			return (name, cached.Body);

		// Two threads racing on the first read both load the file; either image is valid.
		var body = fileSystem.ReadAllBytes(path);

		images[path] = new(writeTime, length, body);

		return (name, body);
	}

	/// <summary>
	/// Asynchronously extracts valid reference images from the provided references.
	/// </summary>
	/// <typeparam name="TRef">The type of the code reference.</typeparam>
	/// <param name="references">The collection of code references.</param>
	/// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
	/// <returns>A task representing the asynchronous operation that returns an array of reference image tuples.</returns>
	public static async ValueTask<IEnumerable<(string name, byte[] body)>> ToValidRefImages<TRef>(this IEnumerable<TRef> references, CancellationToken cancellationToken)
		where TRef : ICodeReference
	{
		if (references is null)
			throw new ArgumentNullException(nameof(references));

		return [.. (await references.Where(r => r.IsValid).Select(r => r.GetImages(cancellationToken)).WhenAll().NoWait()).SelectMany(i => i)];
	}

	/// <summary>
	/// Throws an exception if the compilation result contains errors.
	/// </summary>
	/// <param name="res">The compilation result.</param>
	/// <returns>The original compilation result if no errors are found.</returns>
	public static CompilationResult ThrowIfErrors(this CompilationResult res)
	{
		res.Errors.ThrowIfErrors();
		return res;
	}

	/// <summary>
	/// Throws an exception if the collection of compilation errors contains any errors.
	/// </summary>
	/// <param name="errors">The collection of compilation errors.</param>
	/// <returns>The original collection of errors if no errors are found.</returns>
	public static IEnumerable<CompilationError> ThrowIfErrors(this IEnumerable<CompilationError> errors)
	{
		if (errors.HasErrors())
			throw new InvalidOperationException($"Compilation error: {errors.ErrorsOnly().Take(2).Select(e => e.ToString()).JoinN()}");

		return errors;
	}

	/// <summary>
	/// Filters and returns only the errors (excluding warnings and info) from the collection of compilation errors.
	/// </summary>
	/// <param name="errors">The collection of compilation errors to filter.</param>
	/// <returns>A filtered collection containing only errors.</returns>
	public static IEnumerable<CompilationError> ErrorsOnly(this IEnumerable<CompilationError> errors)
		=> errors.Where(e => e.Type == CompilationErrorTypes.Error);

	/// <summary>
	/// Converts an exception to a compilation error.
	/// </summary>
	/// <param name="ex">The exception to convert.</param>
	/// <returns>A new CompilationError instance representing the exception.</returns>
	public static CompilationError ToError(this Exception ex)
		=> new()
		{
			Type = CompilationErrorTypes.Error,
			Line = -1,
			Character = -1,
			Message = ex.Message,
		};

	/// <summary>
	/// Determines whether the specified event is an F# event.
	/// </summary>
	/// <param name="evt">The event information to check.</param>
	/// <returns><c>true</c> if the event is an F# event; otherwise, <c>false</c>.</returns>
	public static bool IsFSharp(this EventInfo evt)
		=> IsFSharpHandler(evt.CheckOnNull(nameof(evt)).EventHandlerType);

	/// <summary>
	/// Determines whether the specified event handler type is an F# handler.
	/// </summary>
	/// <param name="evtHandler">The event handler type to check.</param>
	/// <returns><c>true</c> if the type is an F# handler; otherwise, <c>false</c>.</returns>
	public static bool IsFSharpHandler(this Type evtHandler)
	{
		ArgumentNullException.ThrowIfNull(evtHandler);

		return evtHandler.IsGenericType &&
			!evtHandler.IsGenericTypeDefinition &&
			!evtHandler.IsGenericParameter &&
			evtHandler.GetGenericTypeDefinition().FullName == "Microsoft.FSharp.Control.FSharpHandler`1";
	}
}
