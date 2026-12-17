namespace Ecng.Compilation.Formatting;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Formatting;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;

/// <summary>Formats Roslyn documents using the host's workspace and syntax tree.</summary>
public sealed class RoslynFormatter : ICodeFormatter
{
	private readonly Func<string, Document> _getDocument;

	/// <summary>Reuses the host's document and parsing options.</summary>
	/// <param name="getDocument">Returns the Roslyn document for the supplied text.</param>
	[CLSCompliant(false)]
	public RoslynFormatter(Func<string, Document> getDocument)
	{
		_getDocument = getDocument ?? throw new ArgumentNullException(nameof(getDocument));
	}

	/// <inheritdoc />
	public async ValueTask<IReadOnlyList<CodeChange>> FormatAsync(string text, int offset, int length, bool spaces, int tabSize, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(text);
		cancellationToken.ThrowIfCancellationRequested();

		var range = new TextSpan(offset, length);
		if (range.End > text.Length)
			return [];

		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		var document = _getDocument(text);
		var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
		if (root is null)
			return [];

		var language = document.Project.Language;
		if (length == 0)
		{
			if (language != LanguageNames.CSharp || offset == 0)
				return [];

			var token = root.FindToken(offset - 1);
			if (!token.IsKind(SyntaxKind.CloseBraceToken) || token.Span.End != offset || token.Parent is InterpolationSyntax)
				return [];

			var node = token.Parent;
			if (node is null || !node.ChildTokens().Any(t => t.IsKind(SyntaxKind.OpenBraceToken) && !t.IsMissing))
				return [];

			if (node is BlockSyntax or AccessorListSyntax && node.Parent is not BlockSyntax)
				node = node.Parent;

			if (node is null || node.ContainsDiagnostics && node.DescendantTokens().Any(t => t.IsMissing && t.IsKind(SyntaxKind.OpenBraceToken)))
				return [];

			var lines = root.SyntaxTree.GetText(cancellationToken).Lines;
			var line = lines.GetLineFromPosition(node.SpanStart);
			var from = text.AsSpan(line.Start, node.SpanStart - line.Start).IsWhiteSpace() && line.LineNumber > 0
				? lines[line.LineNumber - 1].End
				: node.SpanStart;
			range = TextSpan.FromBounds(from, token.Span.End);
		}

		var options = document.Project.Solution.Options
			.WithChangedOption(FormattingOptions.UseTabs, language, !spaces)
			.WithChangedOption(FormattingOptions.TabSize, language, tabSize)
			.WithChangedOption(FormattingOptions.IndentationSize, language, tabSize)
			.WithChangedOption(FormattingOptions.NewLine, language, text.Contains("\r\n") ? "\r\n" : "\n");

		if (length == 0)
			options = options
				.WithChangedOption(CSharpFormattingOptions.WrappingPreserveSingleLine, false)
				.WithChangedOption(CSharpFormattingOptions.WrappingKeepStatementsOnSingleLine, false);

		return [.. Formatter.GetFormattedTextChanges(root, range, document.Project.Solution.Workspace, options, cancellationToken)
			.Where(change => change.Span.Start >= range.Start && change.Span.End <= range.End)
			.Select(change => new CodeChange(change.Span.Start, change.Span.Length, change.NewText ?? string.Empty))];
	}
}
