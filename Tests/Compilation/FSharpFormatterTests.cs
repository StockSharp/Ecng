namespace Ecng.Tests.Compilation;

using Ecng.Compilation.Formatting;

[TestClass]
public class FSharpFormatterTests : BaseTestClass
{
	private readonly FSharpFormatter _formatter = new();

	private async Task<string> FormatAsync(string text, int start, int length)
	{
		var changes = await _formatter.FormatAsync(text, start, length, true, 4, CancellationToken);
		var result = text;
		var end = start + length;
		foreach (var edit in changes.Reverse())
		{
			IsTrue(edit.Offset >= start && edit.Offset + edit.Length <= end);
			result = result.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Text);
			end = edit.Offset;
		}

		var size = length + result.Length - text.Length;
		AreEqual(0, (await _formatter.FormatAsync(result, start, size, true, 4, CancellationToken)).Count, result);
		return result;
	}

	[TestMethod]
	public async Task ConcurrentDocumentAndSelectionKeepTheirOwnRanges()
	{
		const string first = "let a=1\n";
		const string second = "let b=2";
		const string text = first + second;
		var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		async Task<string> FormatOnStartAsync(int offset)
		{
			await start.Task;
			return await FormatAsync(text, offset, text.Length - offset);
		}

		var document = FormatOnStartAsync(0);
		var selection = FormatOnStartAsync(first.Length);
		start.SetResult();

		var results = await Task.WhenAll(document, selection);
		AreEqual("let a = 1\nlet b = 2\n", results[0]);
		AreEqual(first + "let b = 2", results[1]);
	}

	[TestMethod]
	[DataRow("let mid bid ask=(bid+ask)/2m", "let mid bid ask = (bid + ask) / 2m")]
	[DataRow("let pnl=trades|>List.sumBy(fun t->t.Price*t.Size)", "let pnl = trades |> List.sumBy (fun t -> t.Price * t.Size)")]
	[DataRow("let f xs=xs|>List.filter(fun x->x>0)|>List.map(fun x->x*x)", "let f xs =\n    xs |> List.filter (fun x -> x > 0) |> List.map (fun x -> x * x)")]
	[DataRow("let f(bid,ask)=if bid<ask then Some(bid,ask) else None", "let f (bid, ask) =\n    if bid < ask then Some(bid, ask) else None")]
	[DataRow("let p={Bid=1m;Ask=2m}", "let p = { Bid = 1m; Ask = 2m }")]
	[DataRow("let update q={q with Ask=q.Ask+step}", "let update q = { q with Ask = q.Ask + step }")]
	[DataRow("let quote={|Price=p;Volume=v;Meta=(a,b)|}", "let quote =\n    {|\n        Price = p\n        Volume = v\n        Meta = (a, b)\n    |}")]
	[DataRow("let xs=[|1;2;3|]|>Array.map((+)1)", "let xs = [| 1; 2; 3 |] |> Array.map ((+) 1)")]
	[DataRow("let f x=Some x|>Option.map(fun p->p+1)|>Option.defaultValue 0", "let f x =\n    Some x |> Option.map (fun p -> p + 1) |> Option.defaultValue 0")]
	[DataRow("let f (x:decimal option)=defaultArg x 0m", "let f (x: decimal option) = defaultArg x 0m")]
	[DataRow("let price=123.45M+0.01M // keep x=1", "let price = 123.45M + 0.01M // keep x=1")]
	[DataRow("let s=\"a=b,  c // data\"+symbol", "let s = \"a=b,  c // data\" + symbol")]
	[DataRow("let p= @\"C:\\dir\\f # 0\"", "let p = @\"C:\\dir\\f # 0\"")]
	[DataRow("let text= \"\"\"x  =  2; // {q}\"\"\"", "let text = \"\"\"x  =  2; // {q}\"\"\"")]
	[DataRow("let mask=(flags&&&0xff)|||(side<<<8)", "let mask = (flags &&& 0xff) ||| (side <<< 8)")]
	[DataRow("let dist (x:float<m>) y=x-y", "let dist (x: float<m>) y = x - y")]
	public async Task ExpressionsKeepOperatorsAndLiteralContents(string input, string expected)
		=> AreEqual(expected + "\n", await FormatAsync(input, 0, input.Length));

	[TestMethod]
	[DataRow("let f x=match x with |Some p when p>0m->p|_->0m", "| Some p when p > 0m -> p", "| _ -> 0m")]
	[DataRow("type Side=Buy of decimal|Sell of decimal|Flat", "| Buy of decimal", "| Sell of decimal")]
	[DataRow("let run ids=async {\n    let! rows=fetch ids\n    return rows|>Array.sumBy(fun x->x.Qty*x.Price)\n}", "let! rows = fetch ids", "return rows |> Array.sumBy (fun x -> x.Qty * x.Price)")]
	[DataRow("let normalize xs=\n    let n=List.sum xs\n    xs|>List.map(fun x->x/n)", "let n = List.sum xs", "xs |> List.map (fun x -> x / n)")]
	[DataRow("let f x=\n    // keep the sign\n    match x with\n    | a,b when a>b -> a-b\n    | _ -> 0", "// keep the sign", "| a, b when a > b -> a - b")]
	[DataRow("let run f=\n    try f() with\n    | :? System.Exception as ex -> log ex.Message", "try", "log ex.Message")]
	[DataRow("let x=\n#if DEBUG\n    log(1+2)\n#else\n    log(3+4)\n#endif", "log (1 + 2)", "log (3 + 4)")]
	public async Task BlocksPreserveBothBranchesAndCrLf(string input, string first, string second)
	{
		var text = input.ReplaceLineEndings("\r\n") + "\r\n";
		var result = await FormatAsync(text, 0, text.Length);
		AreNotEqual(text, result);
		Contains(first, result);
		Contains(second, result);
		AreEqual(result, result.ReplaceLineEndings("\r\n"));
	}

	[TestMethod]
	[DataRow("let x=bid+ask", "let x = bid + ask")]
	[DataRow("let fn x=x|>Option.defaultValue 0", "let fn x = x |> Option.defaultValue 0")]
	[DataRow("let x={Bid=p;Ask=q}", "let x = { Bid = p; Ask = q }")]
	public async Task SelectionDoesNotExpandIntoSurroundingBindings(string selection, string expected)
	{
		const string prefix = "let title=\"💰\"\r\n";
		const string suffix = "\r\nlet next=1+2\r\n";
		AreEqual(prefix + expected + suffix, await FormatAsync(prefix + selection + suffix, prefix.Length, selection.Length));
	}

	[TestMethod]
	[DataRow("let valid=1\nlet f=fun x ->")]
	[DataRow("let valid=1\nlet x={Bid=1;Ask=")]
	[DataRow("let valid=1\nlet xs=[1;2;")]
	[DataRow("let valid=1\nlet quote=\"missing")]
	[DataRow("let valid=1\nlet f x=match x with | Some n ->")]
	public async Task IncompleteBlockLeavesTheDocumentIntact(string text)
		=> AreEqual(text, await FormatAsync(text, 0, text.Length));

	[TestMethod]
	[DataRow("\n", false)]
	[DataRow("\n", true)]
	[DataRow("\r\n", false)]
	[DataRow("\r\n", true)]
	public async Task SelectingAnEntireLineIncludesTheLineBreak(string nl, bool leading)
	{
		var text = $"let a=1{nl}let bid=1+2*3{nl}let c=4";
		var start = leading ? text.IndexOf(nl, StringComparison.Ordinal) : text.IndexOf("let bid", StringComparison.Ordinal);
		var end = text.IndexOf("let c", StringComparison.Ordinal);
		AreEqual($"let a=1{nl}let bid = 1 + 2 * 3{nl}let c=4", await FormatAsync(text, start, end - start));
	}

	[TestMethod]
	[DataRow("symbol")]
	[DataRow("1+")]
	[DataRow("et value=")]
	[DataRow("(* a=b *)")]
	[DataRow("\n")]
	public async Task PartialSelectionNeverRewritesAnAdjacentBinding(string part)
	{
		const string text = "let label=\"symbol\"\nlet value=1+2*3 (* a=b *)\nlet x=2";
		AreEqual(text, await FormatAsync(text, text.IndexOf(part, StringComparison.Ordinal), part.Length));
	}
}
