namespace Ecng.Tests.Compilation;

using Ecng.Compilation.Formatting;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

[TestClass]
public class RoslynFormatterTests : BaseTestClass
{
	private async Task<string> FormatAsync(string text, int start, int length, bool spaces = true, int width = 4, bool incomplete = false)
	{
		using var workspace = new AdhocWorkspace();
		var project = workspace.AddProject("Editor", LanguageNames.CSharp);
		var formatter = new RoslynFormatter(source => project.AddDocument("Strategy.cs", source));
		var changes = await formatter.FormatAsync(text, start, length, spaces, width, CancellationToken);
		var result = text;
		var end = length == 0 ? start : start + length;
		foreach (var change in changes.Reverse())
		{
			IsTrue(change.Offset + change.Length <= end);
			IsTrue(length == 0 || change.Offset >= start);
			result = result.Remove(change.Offset, change.Length).Insert(change.Offset, change.Text);
			end = change.Offset;
		}

		var before = SyntaxFactory.ParseCompilationUnit(text);
		var after = SyntaxFactory.ParseCompilationUnit(result);
		AreEqual(incomplete, before.ContainsDiagnostics, text);
		IsTrue(before.GetDiagnostics().Select(d => d.Id).SequenceEqual(after.GetDiagnostics().Select(d => d.Id)), result);
		AreEqual(before.NormalizeWhitespace().ToFullString(), after.NormalizeWhitespace().ToFullString());

		var delta = result.Length - text.Length;
		var next = await formatter.FormatAsync(result, length == 0 ? start + delta : start, length == 0 ? 0 : length + delta, spaces, width, CancellationToken);
		AreEqual(0, next.Count, result);
		return result;
	}

	[TestMethod]
	[DataRow("var q=book?.Levels?[i+1]?.Price??0m;", "var q = book?.Levels?[i + 1]?.Price ?? 0m;")]
	[DataRow("var p=fee<0?-price*qty:price*(1+fee);", "var p = fee < 0 ? -price * qty : price * (1 + fee);")]
	[DataRow("var x=rows.Skip(1).Where(t=>t.Qty>0).Sum(t=>t.Price*t.Qty);", "var x = rows.Skip(1).Where(t => t.Qty > 0).Sum(t => t.Price * t.Qty);")]
	[DataRow("var x=(bid:book.Bid??0m,ask:book.Ask??0m);", "var x = (bid: book.Bid ?? 0m, ask: book.Ask ?? 0m);")]
	[DataRow("var r=price is >0 and <100 or 200;", "var r = price is > 0 and < 100 or 200;")]
	[DataRow("var v=bars[1..^1].Select((x,i)=>x.Close-src[i]);", "var v = bars[1..^1].Select((x, i) => x.Close - src[i]);")]
	[DataRow("if(x is {Quote:{Price:>0}}q&&q.Active)Buy(q);", "if (x is { Quote: { Price: > 0 } } q && q.Active) Buy(q);")]
	[DataRow("var z=ticks is [var first,..,var last]&&last>first;", "var z = ticks is [var first, .., var last] && last > first;")]
	[DataRow("Dictionary<string,List<(int id,decimal qty)>> byId=new();", "Dictionary<string, List<(int id, decimal qty)>> byId = new();")]
	[DataRow("ref var slot=ref (buy?ref bid:ref ask);", "ref var slot = ref (buy ? ref bid : ref ask);")]
	[DataRow("var v=checked((a+b)*-scale/(1m+fee));", "var v = checked((a + b) * -scale / (1m + fee));")]
	[DataRow("var result=await FetchAsync(id,ct).ConfigureAwait(false)??fallback;", "var result = await FetchAsync(id, ct).ConfigureAwait(false) ?? fallback;")]
	[DataRow("var mask=(bits>>2)&0xff|~flag;", "var mask = (bits >> 2) & 0xff | ~flag;")]
	[DataRow("var s=$\"price={price*qty:F2} {{raw}}\";", "var s = $\"price={price * qty:F2} {{raw}}\";")]
	[DataRow("var n=nameof(Order.Price)+\":\"+typeof(List<decimal>).Name;", "var n = nameof(Order.Price) + \":\" + typeof(List<decimal>).Name;")]
	[DataRow("var s=@\"C:\\{raw}  a=b\"; // { a+b }", "var s = @\"C:\\{raw}  a=b\"; // { a+b }")]
	[DataRow("var json=\"\"\"{ \"k\" : \" x=y; } \" }\"\"\";", "var json = \"\"\"{ \"k\" : \" x=y; } \" }\"\"\";")]
	[DataRow("var label=\"💹\";var цена=bid+ask;", "var label = \"💹\"; var цена = bid + ask;")]
	public async Task ExpressionsKeepSyntaxAndLiteralContents(string input, string expected)
	{
		AreEqual(expected, await FormatAsync(input, 0, input.Length));
	}

	[TestMethod]
	[DataRow("if(x>0){for(int i=0;i<n;i++){sum+=rows[i].Price;}}", "for (int i = 0; i < n; i++)", "sum += rows[i].Price;")]
	[DataRow("if(a){Buy();}else if(b){Sell();}else{Cancel();}", "else if (b)", "Cancel();")]
	[DataRow("try{Submit(x);}catch(Exception e)when(e is TimeoutException){Retry();}finally{Clear();}", "catch (Exception e) when (e is TimeoutException)", "Clear();")]
	[DataRow("foreach(var (price,qty) in ticks){if(qty>0){total+=price*qty;}}", "foreach (var (price, qty) in ticks)", "total += price * qty;")]
	[DataRow("lock(gate){using(var tx=Begin()){tx.Commit(x+y);}}", "using (var tx = Begin())", "tx.Commit(x + y);")]
	[DataRow("switch(side){case Buy when size>0:Send(qty*price);break;default:break;}", "case Buy when size > 0:", "Send(qty * price);")]
	[DataRow("Func<int,int> f=static x=>{var y=x+1;return y*y;};", "static x =>", "return y * y;")]
	[DataRow("decimal P(int n){return n>0?Ask(n):Bid(-n);}", "decimal P(int n)", "return n > 0 ? Ask(n) : Bid(-n);")]
	[DataRow("var req=new Order{Price=mid+step,Volume=calc(qty,2)};", "Price = mid + step,", "Volume = calc(qty, 2)")]
	[DataRow("var map=new Dictionary<int,int>{{1,2},{3,4}};", "Dictionary<int, int>", "1, 2")]
	[DataRow("var x=side switch{1=>p+fee,-1=>p-fee,_=>0};", "1 => p + fee,", "-1 => p - fee,")]
	[DataRow("var q=from t in src where t.P>0 orderby t.P descending select t.P*t.V;", "where t.P > 0", "select t.P * t.V;")]
	public async Task ClosingMethodBraceFormatsNestedConstructsAndSkipsNeighbours(string statement, string first, string second)
	{
		const string prefix = "class Strategy\n{\nvoid Before(){int n=0;}\n";
		const string suffix = "\nvoid After(){int k=1;}\n}";
		var text = prefix + "void Tick(){" + statement + "}" + suffix;
		var result = await FormatAsync(text, text.Length - suffix.Length, 0);
		IsTrue(result.StartsWith(prefix + "    void Tick()\n    {\n", StringComparison.Ordinal), result);
		IsTrue(result.EndsWith("\n    }" + suffix, StringComparison.Ordinal), result);
		Contains(first, result);
		Contains(second, result);
	}

	[TestMethod]
	[DataRow("class C{void M(){var s=\"a}|b\";}}")]
	[DataRow("class C{void M(){var s=@\"a}|b\";}}")]
	[DataRow("class C{void M(){var s=\"\"\"a}|b\"\"\";}}")]
	[DataRow("class C{void M(){var s=$\"{price+1:F2}|\";}}")]
	[DataRow("class C{void M(){var s=$\"{{raw}|}\";}}")]
	[DataRow("class C{void M(){int x=1; // }|\n}}")]
	[DataRow("class C{void M(){int x=1; /* }| */ }}")]
	[DataRow("class C{\n#if MISSING\n void M(){int x=1;}|\n#endif\n}")]
	[DataRow("class C{void M(){int x=1;}\n// }|\n}")]
	[DataRow("class C{void M(){int x=1;}\n/* }| */}")]
	public async Task BraceInTriviaOrLiteralDoesNotTriggerBlockFormatting(string input)
	{
		var caret = input.IndexOf('|');
		var text = input.Remove(caret, 1);
		AreEqual(text, await FormatAsync(text, caret, 0));
	}

	[TestMethod]
	[DataRow("int a=1;int b=2;", "int a = 1; int b = 2;")]
	[DataRow("var x=price*qty+fee;", "var x = price * qty + fee;")]
	[DataRow("var x=xs.Where(t=>t.P>0).Select(t=>t.V);", "var x = xs.Where(t => t.P > 0).Select(t => t.V);")]
	[DataRow("var s=$\"{price+fee:0.00}\";", "var s = $\"{price + fee:0.00}\";")]
	public async Task SelectionDoesNotTouchSurroundingCode(string selection, string expected)
	{
		const string before = "class X{void M(){var x=\"💰\";  ";
		const string after = "  var y=1;}}";
		var result = await FormatAsync(before + selection + after, before.Length, selection.Length);
		AreEqual(before + expected + after, result);
	}

	[TestMethod]
	[DataRow(true, 2, "\r\n", "  ")]
	[DataRow(true, 4, "\n", "    ")]
	[DataRow(false, 4, "\r\n", "\t")]
	public async Task ClosingBraceUsesEditorIndentationAndOriginalLineEndings(bool spaces, int width, string nl, string pad)
	{
		var prefix = "class C" + nl + "{" + nl;
		var suffix = nl + "}";
		var source = prefix + "void M(){if(enabled){Run();}}" + suffix;
		var lines = new[] { "void M()", "{", pad + "if (enabled)", pad + "{", pad + pad + "Run();", pad + "}", "}" };
		var expected = prefix + pad + string.Join(nl + pad, lines) + suffix;
		AreEqual(expected, await FormatAsync(source, source.Length - suffix.Length, 0, spaces, width));
	}

	[TestMethod]
	[DataRow("class C{void M(){int n=;}}")]
	[DataRow("class C{void M(){if(n>0){Run(;} }}")]
	[DataRow("class C{void M(){var list=new[]{1,2,,3};}}")]
	[DataRow("class C{void M(){var f=(int n)=>n+;}}")]
	public async Task ClosingBraceOnIncompleteCodeDoesNotLoseTokens(string input)
	{
		var result = await FormatAsync(input, input.LastIndexOf('}'), 0, incomplete: true);
		Contains("void M()", result);
	}

	[TestMethod]
	public async Task InactiveCodeAndRawStringSurviveMethodFormatting()
	{
		const string text = """"
			class Strategy
			{
			void M(){
			#if NEVER
			    broken +++ { }
			#endif
			var json="""
			    {"bid": "a  = b", "ask": "} //"}
			    """;
			if(allowed){Run(json);}
			}
			}
			"""";
		var result = await FormatAsync(text, text.LastIndexOf("\n}", StringComparison.Ordinal), 0);
		Contains("if (allowed)", result);
		Contains("    broken +++ { }", result);
		Contains("{\"bid\": \"a  = b\", \"ask\": \"} //\"}", result);
	}
}
