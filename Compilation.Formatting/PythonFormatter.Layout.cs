namespace Ecng.Compilation.Formatting;

using System;
using System.Collections.Generic;
using System.Threading;

using IronPython.Compiler;

using Microsoft.CodeAnalysis.Text;
using Microsoft.Scripting;

using Kind = IronPython.Compiler.TokenKind;

public sealed partial class PythonFormatter
{
	// Only split expressions where brackets allow an implicit line continuation.
	private sealed class Group(Group parent, bool subscript)
	{
		private int _lambdaHeaders;
		private int? _firstFor;
		private bool _hasComma;
		private bool _hasCondition;
		private bool _multiline;

		public Group Parent { get; } = parent;
		public int End { get; set; }
		public int Width { get; set; }
		public bool IsExpanded { get; set; }

		public bool ShouldExpand(int available)
			=> _multiline || Width > available && (_hasComma || _hasCondition || _firstFor.HasValue);

		public bool BreakBefore(Token token, Token previous, string text)
		{
			if (!IsExpanded)
				return false;

			if (previous.Opens || token.Closes)
				return true;

			if (_firstFor is int start)
				return token.Start >= start && token.Kind is Kind.KeywordFor or Kind.KeywordIf;

			if (_hasComma)
				return previous.Separator;

			// Keep an operator at the end of its existing line with its left operand.
			return token.Kind is Kind.KeywordAnd or Kind.KeywordOr &&
				text.AsSpan(token.End).TrimStart(" \t") is not ['\r' or '\n' or '#', ..];
		}

		// In a subscript a colon joins its operands, except within a lambda header.
		public bool Read(Kind kind, int start, ReadOnlySpan<char> gap, out bool separator)
		{
			separator = kind == Kind.Comma && _lambdaHeaders == 0;
			_hasComma |= separator;
			_multiline |= gap.ContainsAny('\r', '\n');
			switch (kind)
			{
				case Kind.KeywordLambda:
					_lambdaHeaders++;
					break;
				case Kind.Colon:
					if (_lambdaHeaders == 0)
						return subscript;
					_lambdaHeaders--;
					break;
				case Kind.KeywordFor:
					_firstFor ??= start;
					break;
				case Kind.KeywordAnd or Kind.KeywordOr:
					_hasCondition = true;
					break;
			}

			return false;
		}
	}

	private sealed class Layout(string text, TextSpan selection, Syntax syntax, int indentSize, CancellationToken cancellationToken)
	{
		private const int _lineLength = 88;
		private readonly string _newLine = text.Contains("\r\n") ? "\r\n" : "\n";
		private readonly List<Token> _tokens = [];
		private readonly List<CodeChange> _changes = [];
		private readonly List<TextSpan> _protected = [];
		private int _disabled = -1;

		private void Directive(int lineStart, int start, int end)
		{
			switch (text.AsSpan(start, end - start).TrimEnd())
			{
				case "# fmt: off" when _disabled < 0:
					_disabled = lineStart;
					break;
				case "# fmt: on" when _disabled >= 0:
					_protected.Add(TextSpan.FromBounds(_disabled, end));
					_disabled = -1;
					break;
				case "# fmt: skip" when _disabled < 0:
					_protected.Add(TextSpan.FromBounds(lineStart, end));
					break;
			}
		}

		// Comments do not generate INDENT or DEDENT. Match their original column
		// against the open suites, including the first comment after a header.
		private static int CommentLevel(List<int> columns, int column, bool header)
		{
			if (header && column > columns[^1])
				return columns.Count;

			var level = columns.Count - 1;
			while (level > 0 && column < columns[level])
				level--;
			return level;
		}

		// Record delimiter groups and their single-line widths before choosing line breaks.
		public void Read(SourceUnit source)
		{
			var reader = new Tokenizer();
			reader.Initialize(source);

			Group group = null;
			var columns = new List<int> { 0 };
			var first = true;
			var lineStart = 0;
			var header = false;
			Token previous = default;
			while (true)
			{
				cancellationToken.ThrowIfCancellationRequested();
				var kind = reader.GetNextToken().Kind;
				var start = reader.TokenSpan.Start;
				var end = reader.TokenSpan.End;
				var indent = columns.Count - 1;
				switch (kind)
				{
					case Kind.EndOfFile:
						if (_disabled >= 0)
							_protected.Add(TextSpan.FromBounds(_disabled, text.Length));
						return;
					case Kind.Indent:
						columns.Add(end - start - 1 - text.AsSpan(start, end - start).LastIndexOfAny('\r', '\n'));
						continue;
					case Kind.Dedent:
						columns.RemoveAt(indent);
						continue;
					case Kind.NewLine:
					case Kind.NLToken:
						first = true;
						lineStart = end;
						continue;
					case Kind.Comment:
						Directive(lineStart, start, end);
						if (first)
						{
							var prefix = text.AsSpan(previous.End, start - previous.End);
							indent = CommentLevel(columns, prefix.Length - 1 - prefix.LastIndexOfAny('\r', '\n'), header);
						}
						break;
					default:
						header = kind == Kind.Colon && group is null;
						break;
				}

				var joined = syntax.JoinsNext(kind, start, previous, first);
				var separator = false;
				if (group is not null)
					joined |= group.Read(kind, start, text.AsSpan(previous.End, start - previous.End), out separator);

				if (kind is Kind.LeftParenthesis or Kind.LeftBracket or Kind.LeftBrace)
					group = new(group, kind == Kind.LeftBracket && !first && previous.EndsValue);

				var token = new Token(kind, start, end, indent, joined, separator, group);
				_tokens.Add(token);
				if (group is not null)
				{
					group.Width += end - start;
					if (token.Owner is { } owner && token.NeedsSpaceAfter(previous, text))
						owner.Width++;

					if (token.Closes)
					{
						group.End = end;
						if (group.Parent is not null)
							group.Parent.Width += group.Width;
						group = group.Parent;
					}
				}

				previous = token;
				first = false;
			}
		}

		public List<CodeChange> Print()
		{
			Token previous = default;
			var depth = 0;
			var column = 0;
			var protectedIndex = 0;
			foreach (var token in _tokens)
			{
				cancellationToken.ThrowIfCancellationRequested();
				var group = token.Group;
				if (token.Closes && group.IsExpanded)
					depth--;

				while (protectedIndex < _protected.Count && _protected[protectedIndex].End < token.Start)
					protectedIndex++;

				var editable = token.Start >= selection.Start && token.End <= selection.End &&
					(protectedIndex == _protected.Count || _protected[protectedIndex].Start > token.Start);

				column = WriteGap(previous, token, column, depth, editable && previous.End >= selection.Start);

				if (token.Opens && editable && group.End <= selection.End && group.ShouldExpand(_lineLength - column))
				{
					group.IsExpanded = true;
					depth++;
				}

				var value = text.AsSpan(token.Start, token.End - token.Start);
				var lineBreak = value.LastIndexOfAny('\r', '\n');
				column = lineBreak < 0 ? column + value.Length : value.Length - lineBreak - 1;
				previous = token;
			}

			if (previous.End >= selection.Start && selection.End == text.Length && protectedIndex == _protected.Count)
			{
				var tail = text.AsSpan(previous.End);
				Replace(previous.End, tail.Length - tail.TrimStart(" \t").Length, string.Empty);
			}

			return _changes;
		}

		private int WriteGap(Token previous, Token token, int column, int depth, bool editable)
		{
			var gap = text.AsSpan(previous.End, token.Start - previous.End);
			var lastBreak = gap.LastIndexOfAny('\r', '\n');
			if (!editable || !gap.IsWhiteSpace())
				return lastBreak >= 0 ? gap.Length - lastBreak - 1 : column + gap.Length;

			var indent = checked((token.Indent + depth) * indentSize);
			if (lastBreak >= 0 || previous.End == 0)
			{
				if (lastBreak > 0)
					Replace(previous.End, gap.IndexOfAny('\r', '\n'), string.Empty);

				// Changing just part of a suite's indentation may change its meaning.
				var start = previous.End + lastBreak + 1;
				if (selection.Length < text.Length && depth == 0)
					return token.Start - start;

				if (token.Start - start != indent || gap[(lastBreak + 1)..].ContainsAnyExcept(' '))
					Replace(start, token.Start - start, new string(' ', indent));

				return indent;
			}

			if (token.Kind != Kind.Comment && token.Owner?.BreakBefore(token, previous, text) == true)
			{
				Replace(previous.End, gap.Length, _newLine + new string(' ', indent));
				return indent;
			}

			var spaces = token.Kind == Kind.Comment ? (gap.Length == 1 ? " " : "  ")
				: token.NeedsSpaceAfter(previous, text) ? " " : string.Empty;
			Replace(previous.End, gap.Length, spaces);
			return column + spaces.Length;
		}

		private void Replace(int start, int length, string replacement)
		{
			if (!text.AsSpan(start, length).SequenceEqual(replacement))
				_changes.Add(new(start, length, replacement));
		}
	}
}
