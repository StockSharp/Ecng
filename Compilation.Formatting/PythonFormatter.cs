namespace Ecng.Compilation.Formatting;

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using IronPython.Compiler;
using IronPython.Hosting;
using IronPython.Runtime;

using Microsoft.CodeAnalysis.Text;
using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;
using Microsoft.Scripting.Hosting.Providers;
using Microsoft.Scripting.Runtime;

using Kind = IronPython.Compiler.TokenKind;

/// <summary>Formats Python source using the IronPython syntax tree and original tokens.</summary>
public sealed partial class PythonFormatter : ICodeFormatter
{
	private static readonly Lazy<ScriptEngine> _engine = new(() => Python.CreateEngine(new Dictionary<string, object> { ["NoSite"] = true }));

	/// <summary>Creates a source unit for parsing or tokenizing a Python file without executing it.</summary>
	/// <param name="text">The original document.</param>
	/// <returns>The source unit for the shared Python engine.</returns>
	public static SourceUnit CreateSource(string text)
		=> HostingHelpers.GetSourceUnit(_engine.Value.CreateScriptSourceFromString(text, SourceCodeKind.File));

	/// <summary>Tokenizes a Python file with the same offsets used when formatting it.</summary>
	/// <param name="text">The original document.</param>
	/// <returns>Tokens in source order, including comments and literals.</returns>
	public static IEnumerable<TokenInfo> GetTokens(string text)
	{
		var tokenizer = new Tokenizer();
		tokenizer.Initialize(CreateSource(text));
		while (true)
		{
			var token = tokenizer.ReadToken();
			if (token.Category == TokenCategory.EndOfStream)
				yield break;
			yield return token;
		}
	}

	/// <inheritdoc />
	public async ValueTask<IReadOnlyList<CodeChange>> FormatAsync(string text, int offset, int length, bool spaces, int tabSize, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tabSize);
		cancellationToken.ThrowIfCancellationRequested();

		var span = new TextSpan(offset, length);
		if (span.IsEmpty || span.End > text.Length)
			return [];

		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		try
		{
			var source = CreateSource(text);
			using var parser = Parser.CreateParser(new CompilerContext(source, new PythonCompilerOptions(), ErrorSink.Default), new PythonOptions());
			var tree = parser.ParseFile(true);
			cancellationToken.ThrowIfCancellationRequested();

			var syntax = new Syntax();
			tree.Walk(syntax);
			var layout = new Layout(text, span, syntax, tabSize, cancellationToken);
			layout.Read(source);
			var edits = layout.Print();
			return edits.Count == 0 || PreservesTokens(source, text, edits, cancellationToken) ? edits : [];
		}
		catch (SyntaxErrorException)
		{
			// A document can be incomplete while the user is typing.
			return [];
		}
	}

	// Whitespace is significant in Python. Check the exact lexemes and block boundaries
	// after formatting, including the boundary between selected and unselected code.
	private static bool PreservesTokens(SourceUnit source, string text, List<CodeChange> edits, CancellationToken cancellationToken)
	{
		var result = new StringBuilder(text.Length);
		var position = 0;
		foreach (var edit in edits)
		{
			result.Append(text, position, edit.Offset - position).Append(edit.Text);
			position = edit.Offset + edit.Length;
		}

		var formatted = result.Append(text, position, text.Length - position).ToString();
		var before = new Tokenizer();
		var after = new Tokenizer();
		before.Initialize(source);
		after.Initialize(CreateSource(formatted));

		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var kind = before.GetNextToken().Kind;
			if (kind != after.GetNextToken().Kind)
				return false;

			if (kind == Kind.EndOfFile)
				return true;

			if (kind is Kind.Indent or Kind.Dedent or Kind.NewLine or Kind.NLToken)
				continue;

			var left = before.TokenSpan;
			var right = after.TokenSpan;
			if (!text.AsSpan(left.Start, left.Length).SequenceEqual(formatted.AsSpan(right.Start, right.Length)))
				return false;
		}
	}
}
