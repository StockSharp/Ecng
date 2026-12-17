namespace Ecng.Compilation.Formatting;

using System;
using System.Collections.Generic;

using IronPython.Compiler.Ast;

using Kind = IronPython.Compiler.TokenKind;

public sealed partial class PythonFormatter
{
	// Capture the syntactic roles that cannot be inferred from operator spelling alone.
	private sealed class Syntax : PythonWalker
	{
		private readonly HashSet<int> _prefixes = [];
		private readonly HashSet<int> _defaults = [];

		public override bool Walk(UnaryExpression node)
		{
			_prefixes.Add(node.StartIndex);
			return true;
		}

		public override bool Walk(StarredExpression node)
		{
			_prefixes.Add(node.StartIndex);
			return true;
		}

		public override bool Walk(Keyword node)
		{
			_defaults.Add(node.StartIndex);
			return true;
		}

		public override bool Walk(Parameter node)
		{
			if (node.Annotation is null && node.DefaultValue is not null)
				_defaults.Add(node.StartIndex);
			return true;
		}

		public bool JoinsNext(Kind kind, int start, Token previous, bool first)
			=> kind switch
			{
				Kind.Assign => !first && _defaults.Contains(previous.Start),
				Kind.Add or Kind.Subtract or Kind.Twiddle => _prefixes.Contains(start),
				Kind.Multiply or Kind.Power => _prefixes.Contains(start) || previous.Opens || previous.Kind is Kind.Comma or Kind.KeywordLambda,
				Kind.MatMult => first,
				_ => false,
			};
	}

	private readonly record struct Token(Kind Kind, int Start, int End, int Indent, bool Joined, bool Separator, Group Group)
	{
		public bool Opens => Kind is Kind.LeftParenthesis or Kind.LeftBracket or Kind.LeftBrace;
		public bool Closes => Kind is Kind.RightParenthesis or Kind.RightBracket or Kind.RightBrace;
		public Group Owner => Opens ? Group.Parent : Group;
		public bool EndsValue => Closes || Kind is Kind.Name or Kind.Constant;

		public bool NeedsSpaceAfter(Token previous, string text)
		{
			if (Kind == Kind.Colon)
				return previous.Kind == Kind.Comma;

			if (previous.Opens || Closes || Kind is Kind.Comma or Kind.Semicolon)
				return false;

			if (Kind == Kind.Dot)
				return previous.Kind == Kind.KeywordFrom || previous.Kind == Kind.Constant &&
					text.AsSpan(previous.Start, previous.End - previous.Start).IndexOfAnyExcept("0123456789_") < 0;

			if (previous.Kind == Kind.Dot || previous.Kind == Kind.Constant &&
				text.AsSpan(previous.Start, previous.End - previous.Start).SequenceEqual("...") && Kind == Kind.Name)
				return Kind == Kind.KeywordImport;

			if (previous.Joined || Kind == Kind.Assign && Joined)
				return false;

			if (Kind is Kind.LeftParenthesis or Kind.LeftBracket && previous.EndsValue)
				return false;

			return true;
		}
	}
}
