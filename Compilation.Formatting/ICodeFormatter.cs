namespace Ecng.Compilation.Formatting;

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

/// <summary>Formats source code without modifying the caller's document.</summary>
public interface ICodeFormatter
{
	/// <summary>Formats a document, a selection or a block ending at the caret.</summary>
	/// <param name="text">The original document.</param>
	/// <param name="offset">The zero-based selection start or caret position.</param>
	/// <param name="length">The selection length, or zero to format a completed block.</param>
	/// <param name="spaces">Use spaces for languages supporting configurable indentation.</param>
	/// <param name="tabSize">The number of columns per indentation level.</param>
	/// <param name="cancellationToken">Cancels formatting.</param>
	/// <returns>Non-overlapping edits in source order. Apply them from last to first.</returns>
	ValueTask<IReadOnlyList<CodeChange>> FormatAsync(string text, int offset, int length, bool spaces, int tabSize, CancellationToken cancellationToken);
}
