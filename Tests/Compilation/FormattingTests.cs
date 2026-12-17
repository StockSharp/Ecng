namespace Ecng.Tests.Compilation;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Ecng.Compilation.Formatting;
using Ecng.UnitTesting;

using Microsoft.CodeAnalysis;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class FormattingTests : BaseTestClass
{
	private async Task<string> FormatAsync(ICodeFormatter formatter, string text, int offset, int length, int indentSize = 4)
	{
		var changes = await formatter.FormatAsync(text, offset, length, true, indentSize, CancellationToken);
		foreach (var change in changes.Reverse())
			text = text.Remove(change.Offset, change.Length).Insert(change.Offset, change.Text);
		return text;
	}

	[TestMethod]
	public async Task CancelledFormattingDoesNotOpenAnyDocuments()
	{
		ICodeFormatter[] formatters = [new FSharpFormatter(), new PythonFormatter(), new RoslynFormatter(_ => throw new InvalidOperationException())];
		foreach (var formatter in formatters)
			await ThrowsAsync<OperationCanceledException>(() => formatter.FormatAsync("x", 0, 1, true, 4, new CancellationToken(true)).AsTask());
	}

	[TestMethod]
	public async Task FSharpDocumentPreservesLineEndings()
	{
		const string text = "let a=1\r\nlet b=\"a=b\"\r\n";
		AreEqual("let a = 1\r\nlet b = \"a=b\"\r\n", await FormatAsync(new FSharpFormatter(), text, 0, text.Length));
	}

	[TestMethod]
	public async Task FSharpSelectionLeavesAdjacentBindingsAlone()
	{
		const string text = "let a=1\nlet b=2\nlet c=3";
		AreEqual("let a=1\nlet b = 2\nlet c=3", await FormatAsync(new FSharpFormatter(), text, 8, 7));
	}

	[TestMethod]
	public async Task FSharpIncompleteInputStaysEditable()
	{
		const string text = "let x = (";
		AreEqual(text, await FormatAsync(new FSharpFormatter(), text, 0, text.Length));
	}

	[TestMethod]
	public async Task PythonPreservesIndentationCommentsAndNamedArguments()
	{
		const string text = "if a==b:\n    x=f('a=b',y=3) # a=b";
		AreEqual("if a == b:\n    x = f('a=b', y=3) # a=b", await FormatAsync(new PythonFormatter(), text, 0, text.Length));
	}

	[TestMethod]
	public async Task PythonOnlyFormatsSelectedLines()
	{
		const string text = "a=1\nb=a*-2\nc=3";
		AreEqual("a=1\nb = a * -2\nc=3", await FormatAsync(new PythonFormatter(), text, 4, 6));
	}

	[TestMethod]
	public async Task CSharpClosingBraceFormatsOnlyTheCompletedBlock()
	{
		using var workspace = new AdhocWorkspace();
		var project = workspace.AddProject("Editor", LanguageNames.CSharp);
		var formatter = new RoslynFormatter(source => project.AddDocument("Editor.cs", source));
		const string text = "class C\n{\nvoid M(){int x=1;}\nvoid N(){int y=2;}\n}";
		var result = await FormatAsync(formatter, text, text.IndexOf('}') + 1, 0, 2);
		AreEqual("class C\n{\n  void M()\n  {\n    int x = 1;\n  }\nvoid N(){int y=2;}\n}", result);
	}
}
