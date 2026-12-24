namespace Ecng.Compilation.Formatting;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Fantomas.Core;

using Microsoft.CodeAnalysis.Text;
using Microsoft.FSharp.Control;

/// <summary>Formats F# documents and selections with Fantomas.</summary>
public sealed class FSharpFormatter : ICodeFormatter
{
	private const string _fileName = "Document.fsx";

	static FSharpFormatter()
	{
		// Initialize the FCS file table before selection ranges and the parser can race on first use.
		_ = CodeFormatter.MakeRange(_fileName, 1, 0, 1, 0);
	}

	/// <inheritdoc />
	public async ValueTask<IReadOnlyList<CodeChange>> FormatAsync(string text, int offset, int length, bool spaces, int tabSize, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(text);
		cancellationToken.ThrowIfCancellationRequested();

		var span = new TextSpan(offset, length);
		if (span.Length == 0 || span.End > text.Length)
			return [];

		try
		{
			string formatted;
			if (span.Length == text.Length)
				formatted = (await FSharpAsync.StartAsTask(CodeFormatter.FormatDocumentAsync(false, text), null, cancellationToken).ConfigureAwait(false)).Code;
			else
			{
				// Fantomas expects the last selected token, not column zero of the next binding.
				var selected = text.AsSpan(span.Start, span.Length);
				if (selected.IsWhiteSpace())
					return [];

				var source = SourceText.From(text);
				var start = source.Lines.GetLinePosition(span.End - selected.TrimStart().Length);
				var end = source.Lines.GetLinePosition(span.Start + selected.TrimEnd().Length);
				var selection = CodeFormatter.MakeRange(_fileName, start.Line + 1, start.Character, end.Line + 1, end.Character);
				var (code, range) = await FSharpAsync.StartAsTask(CodeFormatter.FormatSelectionAsync(false, text, selection), null, cancellationToken).ConfigureAwait(false);
				var from = source.Lines[range.StartLine - 1].Start + range.StartColumn;
				span = new(from, source.Lines[range.EndLine - 1].Start + range.EndColumn - from);
				formatted = code;
			}

			formatted = formatted.ReplaceLineEndings(text.Contains("\r\n") ? "\r\n" : "\n");
			return text.AsSpan(span.Start, span.Length).SequenceEqual(formatted) ? [] : [new(span.Start, span.Length, formatted)];
		}
		catch (Fantomas.Core.FormatException)
		{
			// A partial edit can still contain unclosed expressions.
			return [];
		}
	}
}
