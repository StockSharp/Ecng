namespace Ecng.Tests.Compilation;

using Ecng.Compilation.Formatting;

[TestClass]
public class PythonFormatterTests : BaseTestClass
{
	private readonly ICodeFormatter _formatter = new PythonFormatter();

	private async Task<string> FormatAsync(string text, int start, int length)
	{
		var changes = await _formatter.FormatAsync(text, start, length, true, 4, CancellationToken);
		var output = new StringBuilder(text.Length);
		var position = 0;
		foreach (var change in changes)
		{
			IsTrue(change.Offset >= start && change.Offset + change.Length <= start + length);
			IsTrue(change.Offset >= position);
			IsTrue(text.AsSpan(change.Offset, change.Length).IsWhiteSpace());
			IsTrue(change.Text.AsSpan().IsWhiteSpace());
			output.Append(text, position, change.Offset - position).Append(change.Text);
			position = change.Offset + change.Length;
		}

		return output.Append(text, position, text.Length - position).ToString();
	}

	[TestMethod]
	[DataRow("def price ( bar , qty = 2 ) :\n  if(bar.close>0) :\n   return  bar . close* qty\n  else :\n   return - 1",
		"def price(bar, qty=2):\n    if (bar.close > 0):\n        return bar.close * qty\n    else:\n        return -1")]
	[DataRow("def f(x:int=1,y=2,*args,**kwargs)->int:\n    return g ( x , y = y , *args , **kwargs )",
		"def f(x: int = 1, y=2, *args, **kwargs) -> int:\n    return g(x, y=y, *args, **kwargs)")]
	[DataRow("label='{}'.format(value).strip( )\nresult=1.5.is_integer( )\nn=1 .real",
		"label = '{}'.format(value).strip()\nresult = 1.5.is_integer()\nn = 1 .real")]
	[DataRow("from ...rates import low,high", "from ...rates import low, high")]
	[DataRow("if a:\n  if b:\n     x=1\n  # still inside a\n  y=2", "if a:\n    if b:\n        x = 1\n    # still inside a\n    y = 2")]
	[DataRow("if ready:\n  result=call(\n   x,y=2\n  )", "if ready:\n    result = call(\n        x,\n        y=2\n    )")]
	[DataRow("risk= - price**2+fees//-qty\nflags= ~ mask&other\nx=1e-3* + a",
		"risk = -price ** 2 + fees // -qty\nflags = ~mask & other\nx = 1e-3 * +a")]
	[DataRow("result= [ x*2 for x in bars [ 1 : -1 : 2 ] if x not in skip ]",
		"result = [x * 2 for x in bars[1:-1:2] if x not in skip]")]
	[DataRow("data={ 'ask' :book[ : 3 ],'bid':book[ -3 : ],'all' :book[ :: -1 ] }",
		"data = {'ask': book[:3], 'bid': book[-3:], 'all': book[::-1]}")]
	[DataRow("f=lambda x = 1,y = 2:x+y\nz=f ( x = 10 )", "f = lambda x=1, y=2: x + y\nz = f(x=10)")]
	[DataRow("@ cache (size = 2)\ndef f (x):\n return x@y", "@cache(size=2)\ndef f(x):\n    return x @ y")]
	[DataRow("from ..rates import bid,ask\nx=1 .real\nx  +=  2;  y=- x",
		"from ..rates import bid, ask\nx = 1 .real\nx += 2; y = -x")]
	[DataRow("if ready:\r\n  # leave a=b alone\r\n  name='''a =  b\r\n  c=d'''\r\n  print( name , '#z=2' )\r\n",
		"if ready:\r\n    # leave a=b alone\r\n    name = '''a =  b\r\n  c=d'''\r\n    print(name, '#z=2')\r\n")]
	[DataRow("result=send(\nprice, # keep\nsize,config = {'x':1,'y':2}\n)", "result = send(\n    price, # keep\n    size,\n    config={'x': 1, 'y': 2}\n)")]
	[DataRow("if a:\n x=  2\n if b:\n  y= 3\n z=4\nw=5", "if a:\n    x = 2\n    if b:\n        y = 3\n    z = 4\nw = 5")]
	[DataRow("x=1\n-2\n+ 3", "x = 1\n-2\n+3")]
	[DataRow("x=1\n# fmt: off\ncfg = { 1:2,3: 4}\n# fmt: on\ny=3\nz=  7  # fmt: skip\n",
		"x = 1\n# fmt: off\ncfg = { 1:2,3: 4}\n# fmt: on\ny = 3\nz=  7  # fmt: skip\n")]
	[DataRow("x=1  \n\ny=  2  ", "x = 1\n\ny = 2")]
	public async Task FormatsOnce(string input, string expected)
	{
		var result = await FormatAsync(input, 0, input.Length);
		AreEqual(expected, result);
		AreEqual(0, (await _formatter.FormatAsync(result, 0, result.Length, true, 4, CancellationToken)).Count);
	}

	[TestMethod]
	public async Task LongCallBreaksAtArgumentsAndKeepsNestedCallsTogether()
	{
		const string input = "if ready:\r\n    result=submit_order(instrument,price=round(close,2),volume=calculate_order_volume(balance,price),side=side)\r\n";
		const string expected = "if ready:\r\n    result = submit_order(\r\n        instrument,\r\n        price=round(close, 2),\r\n        volume=calculate_order_volume(balance, price),\r\n        side=side\r\n    )\r\n";
		await FormatsOnce(input, expected);
	}

	[TestMethod]
	public async Task LongConditionBreaksBeforeBooleanOperatorsInsideParentheses()
	{
		const string input = "if (bar.ClosePrice > moving_average and bar.TotalVolume > minimum_volume and position.CurrentValue == 0):\n    buy()";
		const string expected = "if (\n    bar.ClosePrice > moving_average\n    and bar.TotalVolume > minimum_volume\n    and position.CurrentValue == 0\n):\n    buy()";
		await FormatsOnce(input, expected);
	}

	[TestMethod]
	public async Task ComprehensionKeepsTheUnpackedTargetTogether()
	{
		const string input = "ticks=[(price, volume) for price, volume in order_book.get_levels() if volume > minimum_quantity]";
		const string expected = "ticks = [\n    (price, volume)\n    for price, volume in order_book.get_levels()\n    if volume > minimum_quantity\n]";
		await FormatsOnce(input, expected);
	}

	[TestMethod]
	public async Task UsesEditorIndentWidthWithoutInsertingTabs()
	{
		const string input = "if ready:\n\tif other:\n\t\ta=1";
		var edits = await _formatter.FormatAsync(input, 0, input.Length, false, 2, CancellationToken);
		var text = input;
		foreach (var edit in edits.Reverse())
			text = text.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Text);

		AreEqual("if ready:\n  if other:\n    a = 1", text);
	}

	[TestMethod]
	public async Task SelectionDoesNotChangeTheEnclosingBlock()
	{
		const string input = "def f(x):\n  y=1\n  return  g( x, qty =2 )+1\nz=2";
		var start = input.IndexOf("g(", StringComparison.Ordinal);
		AreEqual("def f(x):\n  y=1\n  return  g(x, qty=2)+1\nz=2", await FormatAsync(input, start, input.IndexOf('+') - start));
	}

	[TestMethod]
	[DataRow("x= 1\nif True:\n  try:\n    a=1\n  except (TypeError,")]
	[DataRow("a= 1\nf(x=1, x=2)")]
	[DataRow("a= 1\nresult=[v for p,v in trades if v >]")]
	[DataRow("a= 1\ndef signal(x = 1, y): return x+y")]
	[DataRow("a= 1\ncfg={'threshold': [1,2},'days':4}")]
	[DataRow("a= 1\ns=\"\"\"unfinished\nx+y")]
	[DataRow("a= 1\nx=foo(1, bar(2, 3) # as typed")]
	[DataRow("def f(:\n    return  4")]
	[DataRow("x=1\ny=foo(")]
	[DataRow("if x:\n    y='unfinished")]
	[DataRow("if x:\n   one = 1\n two = 2")]
	public async Task IncompleteOrInvalidInputDoesNotChange(string input)
		=> AreEqual(0, (await _formatter.FormatAsync(input, 0, input.Length, true, 4, CancellationToken)).Count);

	[TestMethod]
	[DataRow("change= - (bar.close/bar.open-1)*100", "change = -(bar.close / bar.open - 1) * 100")]
	[DataRow("size=round((cash-fee)//(ask+slip),ndigits = - 2)", "size = round((cash - fee) // (ask + slip), ndigits=-2)")]
	[DataRow("fill=buy if bid<mid<=ask and not halted else None", "fill = buy if bid < mid <= ask and not halted else None")]
	[DataRow("flag=not(a is None or b not in held)and x is not False", "flag = not (a is None or b not in held) and x is not False")]
	[DataRow("mask=~ (bits&0xff)<<2|flag^(- 1>>3)", "mask = ~(bits & 0xff) << 2 | flag ^ (-1 >> 3)")]
	[DataRow("f=(a@b.T)@-c+d**-2**e", "f = (a @ b.T) @ -c + d ** -2 ** e")]
	[DataRow("n=-1.25e-4+3.1E+2j*(+ x- -y)", "n = -1.25e-4 + 3.1E+2j * (+x - -y)")]
	[DataRow("a,b=b,-a; x+=rate*-fee; bits&=~flags", "a, b = b, -a; x += rate * -fee; bits &= ~flags")]
	[DataRow("r=fn ( a ,* values,side = - 1,** kwargs ) [0].price", "r = fn(a, *values, side=-1, **kwargs)[0].price")]
	[DataRow("head,* mid,last=sorted( xs,key = lambda x:- x.pnl )", "head, *mid, last = sorted(xs, key=lambda x: -x.pnl)")]
	[DataRow("a={** left,'k':[* x,* y],** right}", "a = {**left, 'k': [*x, *y], **right}")]
	[DataRow("r=sorted(rows,key=lambda a:(-a[1],a[0]),reverse = True)", "r = sorted(rows, key=lambda a: (-a[1], a[0]), reverse=True)")]
	[DataRow("x= (lambda f:lambda a,b = 1:f(a)+b)(abs)(-2)", "x = (lambda f: lambda a, b=1: f(a) + b)(abs)(-2)")]
	[DataRow("f=lambda * xs,** kw:sum(xs)+kw.get('fee',0)", "f = lambda *xs, **kw: sum(xs) + kw.get('fee', 0)")]
	[DataRow("f=lambda: (lambda x = 1:x**2) ( )", "f = lambda: (lambda x=1: x ** 2)()")]
	[DataRow("k=book [ 1 : -2 : -1 , : , ... , -1 ]", "k = book[1:-2:-1, :, ..., -1]")]
	[DataRow("x=data [ r [ : 2 ] ,c[ -1 : ] ] [ :: -1 ][0]", "x = data[r[:2], c[-1:]][::-1][0]")]
	[DataRow("q=xs[lambda a,b = 0:a+b]", "q = xs[lambda a, b=0: a + b]")]
	[DataRow("s=prices[start(a,b) : stop( x = 3 ) : step or -1]", "s = prices[start(a, b):stop(x=3):step or -1]")]
	[DataRow("v={k:[a for a in xs if a>p] for k,p in levels}", "v = {k: [a for a in xs if a > p] for k, p in levels}")]
	[DataRow("v={(x,y) for x in xs for y in ys if x!=y if y>0}", "v = {(x, y) for x in xs for y in ys if x != y if y > 0}")]
	[DataRow("s=sum(v*p for p,v in trades if v and p>0)", "s = sum(v * p for p, v in trades if v and p > 0)")]
	[DataRow("v=[(a if a>b else b)for a,b in zip(x,y)]", "v = [(a if a > b else b) for a, b in zip(x, y)]")]
	[DataRow("a=xs[(lambda v:v+1)(i):][:2]", "a = xs[(lambda v: v + 1)(i):][:2]")]
	[DataRow("assert 0<=risk<1, 'bad: %s'% risk", "assert 0 <= risk < 1, 'bad: %s' % risk")]
	[DataRow("from . import a,b as c\nfrom ..data import (x,y)", "from . import a, b as c\nfrom ..data import (x, y)")]
	[DataRow("x=...; y=rows[...,0,...]; z= (42) . bit_length( )", "x = ...; y = rows[..., 0, ...]; z = (42).bit_length()")]
	[DataRow("цена=свеча.close*коэф-1 # ₽", "цена = свеча.close * коэф - 1 # ₽")]
	[DataRow("s='💹,a=b'+'  λ  '; n=len(s[1:])", "s = '💹,a=b' + '  λ  '; n = len(s[1:])")]
	[DataRow("path=r'C:\\dir\\a=b' ;raw=b'\\x00#[]'; x=1+2", "path = r'C:\\dir\\a=b'; raw = b'\\x00#[]'; x = 1 + 2")]
	[DataRow("fmt=f'{price:>9.2f} {qty!r} {{x=y}}';z=qty*price", "fmt = f'{price:>9.2f} {qty!r} {{x=y}}'; z = qty * price")]
	[DataRow("s=('one, '   'two: # still text').replace('=',':')", "s = ('one, ' 'two: # still text').replace('=', ':')")]
	[DataRow("x= '%(p).2f / %(s)s'% {'p':p,'s':s}", "x = '%(p).2f / %(s)s' % {'p': p, 's': s}")]
	public Task ComplexExpressions(string input, string expected)
		=> FormatsOnce(input, expected);

	[TestMethod]
	[DataRow("@ outer (fn = lambda x:x+1)\n@ inner\ndef submit (x:float = -1,*,flag = True):\n return x if flag else None",
		"@outer(fn=lambda x: x + 1)\n@inner\ndef submit(x: float = -1, *, flag=True):\n    return x if flag else None")]
	[DataRow("class S (Base,metaclass = Meta):\n  @ property\n  def mid(self):\n     return (self.bid+self.ask)/2",
		"class S(Base, metaclass=Meta):\n    @property\n    def mid(self):\n        return (self.bid + self.ask) / 2")]
	[DataRow("def run (items,transform = lambda x,y = 2:x*y):\n for i,x in enumerate(items):\n  if x:yield i,transform(x)\n else:\n  yield from fallback()",
		"def run(items, transform=lambda x, y=2: x * y):\n    for i, x in enumerate(items):\n        if x: yield i, transform(x)\n    else:\n        yield from fallback()")]
	[DataRow("try:\n a=run()\nexcept (IOError,ValueError) as ex:\n raise RuntimeError('failed')from ex\nelse:\n log(a)\nfinally:\n clean( )",
		"try:\n    a = run()\nexcept (IOError, ValueError) as ex:\n    raise RuntimeError('failed') from ex\nelse:\n    log(a)\nfinally:\n    clean()")]
	[DataRow("with open('in')as src,open('out','w')as dst:\n for line in src:\n   dst.write( line.strip( ) )",
		"with open('in') as src, open('out', 'w') as dst:\n    for line in src:\n        dst.write(line.strip())")]
	[DataRow("def make(x):\n def step(v):\n  nonlocal x\n  x+=v\n  return x\n return step",
		"def make(x):\n    def step(v):\n        nonlocal x\n        x += v\n        return x\n    return step")]
	[DataRow("while active:\n if x<0:break\n elif x==0:continue\n else:x-=1\nelse:\n done( )",
		"while active:\n    if x < 0: break\n    elif x == 0: continue\n    else: x -= 1\nelse:\n    done()")]
	[DataRow("if a:\n\tif b:\n\t\t# inside\n\t\tx=1\n\t# outside\n\ty=2\n# end\nz=3",
		"if a:\n    if b:\n        # inside\n        x = 1\n    # outside\n    y = 2\n# end\nz = 3")]
	[DataRow("if a:\n # one\n # two\n if b:\n  # inner\n  y=1\n # fallback\n else:\n  y=-1",
		"if a:\n    # one\n    # two\n    if b:\n        # inner\n        y = 1\n    # fallback\n    else:\n        y = -1")]
	[DataRow("def doc( ):\r\n  '''x=1 \r\n# fmt: off\r\n    [] ,  + \r\n  '''\r\n  return - 1\r\n",
		"def doc():\r\n    '''x=1 \r\n# fmt: off\r\n    [] ,  + \r\n  '''\r\n    return -1\r\n")]
	[DataRow("p=1+ \\\n    a*-b+ \\\n    c//-d\nq=p+1", "p = 1 + \\\n    a * -b + \\\n    c // -d\nq = p + 1")]
	[DataRow("a=1\n# fmt: off\nb=  2\n# fmt: on\nc=3\n# fmt: off\nd= 4  \n",
		"a = 1\n# fmt: off\nb=  2\n# fmt: on\nc = 3\n# fmt: off\nd= 4  \n")]
	[DataRow("label='# fmt: off';x=1\nx= 2 # fmt: skip\n# fmt: on\nz=3",
		"label = '# fmt: off'; x = 1\nx= 2 # fmt: skip\n# fmt: on\nz = 3")]
	[DataRow("#!/usr/bin/env python3\n# -*- coding: utf-8 -*-\n\ns='# fmt: skip';q=10",
		"#!/usr/bin/env python3\n# -*- coding: utf-8 -*-\n\ns = '# fmt: skip'; q = 10")]
	public Task CompoundStatementsAndComments(string input, string expected)
		=> FormatsOnce(input, expected);

	[TestMethod]
	[DataRow("order=send(\n sym, qty = fn( bid, ask ), side = sell,\n)",
		"order = send(\n    sym,\n    qty=fn(bid, ask),\n    side=sell,\n)")]
	[DataRow("out={\n 'asks':[(p,v) for p,v in trades if v>0],\n 'bids':{'levels':src[ : : -1 ],'sum':sum(src)}\n}",
		"out = {\n    'asks': [(p, v) for p, v in trades if v > 0],\n    'bids': {'levels': src[::-1], 'sum': sum(src)}\n}")]
	[DataRow("def run():\n  return filter_orders(\n    orders,predicate = lambda price,qty:price*qty>100,reverse = True\n  )",
		"def run():\n    return filter_orders(\n        orders,\n        predicate=lambda price, qty: price * qty > 100,\n        reverse=True\n    )")]
	[DataRow("x=call(\n   x=build(\n  price,volume=qty\n ), # first\n y=(bid+ask)/2\n)",
		"x = call(\n    x=build(\n        price,\n        volume=qty\n    ), # first\n    y=(bid + ask) / 2\n)")]
	[DataRow("x=call(\n # price, quantity\n p, q,\n # explicit fee\n fee = -rate\n)",
		"x = call(\n    # price, quantity\n    p,\n    q,\n    # explicit fee\n    fee=-rate\n)")]
	[DataRow("prices=[\n a*2 if a>0 else -a for symbol,values in groups for a in values if a!=0 if symbol\n]",
		"prices = [\n    a * 2 if a > 0 else -a\n    for symbol, values in groups\n    for a in values\n    if a != 0\n    if symbol\n]")]
	[DataRow("risk=(\n x>limit and (open_qty>0 or pending) or halted\n)",
		"risk = (\n    x > limit\n    and (open_qty > 0 or pending)\n    or halted\n)")]
	[DataRow("def f():\n  return (\n   first and\n    second or last\n  )",
		"def f():\n    return (\n        first and\n        second\n        or last\n    )")]
	[DataRow("if a:\r\n  frame=[\r\n   [a,b],\r\n   [c,d],\r\n  ]\r\n  send( frame )\r\n",
		"if a:\r\n    frame = [\r\n        [a, b],\r\n        [c, d],\r\n    ]\r\n    send(frame)\r\n")]
	public Task MultilineGroups(string input, string expected)
		=> FormatsOnce(input, expected);

	[TestMethod]
	[DataRow(87)]
	[DataRow(88)]
	[DataRow(89)]
	public Task WrapThresholdIncludesTheFunctionAndIndentation(int width)
	{
		const string prefix = "    return send(";
		const string suffix = ", qty=2)";
		var name = new string('x', width - prefix.Length - suffix.Length);
		var input = $"def f():\n return send( {name} ,qty =2 )";
		var expected = width <= 88 ? prefix + name + suffix : $"{prefix}\n        {name},\n        qty=2\n    )";
		return FormatsOnce(input, "def f():\n" + expected);
	}

	[TestMethod]
	[DataRow("if ready:\n  x=  2\n  ", "y=call( a,qty = -n )", "\n  z=3", "y = call(a, qty=-n)")]
	[DataRow("f( a,b , ", "calc( x , y = -2 )", ", q = 3 )", "calc(x, y=-2)")]
	[DataRow("title='💰'\r\nx=1\r\n", "a=2\r\nb=f( a )", "\r\ny=3", "a = 2\r\nb = f(a)")]
	[DataRow("x=1\n", "# fmt: off\nx= 2\n# fmt: on\nb=3", "\ny=4", "# fmt: off\nx= 2\n# fmt: on\nb = 3")]
	[DataRow("s='", "a+b = 2", "'\nx=3", "a+b = 2")]
	[DataRow("x=1  # ", "a  +b", "\ny=2", "a  +b")]
	[DataRow("x= 2\n# fmt: off\n", "a=1;b=2", "\n# fmt: on\ny= 4", "a=1;b=2")]
	[DataRow("if ready:\n  ", "x=1\n  if x:\n    y=- 2", "\n  z=3", "x = 1\n  if x:\n    y = -2")]
	public async Task SelectionOnlyChangesItsOwnTokens(string before, string selection, string after, string expected)
	{
		var result = await FormatAsync(before + selection + after, before.Length, selection.Length);
		AreEqual(before + expected + after, result);
		AreEqual(0, (await _formatter.FormatAsync(result, before.Length, expected.Length, true, 4, CancellationToken)).Count);
	}

	[TestMethod]
	public async Task NestedOrderRoutingKeepsEachBranchAndItsComments()
	{
		const string input = """
			def route(books,limit = 10):
			 for symbol,rows in books.items( ):
			  if not rows:continue
			  try:
			   # skip crossed books
			   if (rows[0].bid>=rows[0].ask or any(row.qty<=0 for row in rows) or symbol in ignored):
			    continue
			   for i,(p,v) in enumerate(rows [ :limit ]):
			    if v>0 and p>0:
			     yield symbol,i,round(p*v,2)
			   else:
			    complete( symbol )
			  except (ValueError,TypeError)as err:
			   log(symbol,error = str(err))
			  finally:
			   reset( )
			""";
		const string expected = """
			def route(books, limit=10):
			    for symbol, rows in books.items():
			        if not rows: continue
			        try:
			            # skip crossed books
			            if (
			                rows[0].bid >= rows[0].ask
			                or any(row.qty <= 0 for row in rows)
			                or symbol in ignored
			            ):
			                continue
			            for i, (p, v) in enumerate(rows[:limit]):
			                if v > 0 and p > 0:
			                    yield symbol, i, round(p * v, 2)
			            else:
			                complete(symbol)
			        except (ValueError, TypeError) as err:
			            log(symbol, error=str(err))
			        finally:
			            reset()
			""";
		await FormatsOnce(input, expected);
	}

	[TestMethod]
	public async Task ManyIndependentBlocksDoNotLeakIndentationOrDirectives()
	{
		var input = new StringBuilder();
		var expected = new StringBuilder();
		for (var i = 0; i < 250; i++)
		{
			input.Append($"if a[{i}]>0:\n  value=f( a[{i}],qty = -1 )\n# fmt: off\nkeep_{i}= 2\n# fmt: on\n");
			expected.Append($"if a[{i}] > 0:\n    value = f(a[{i}], qty=-1)\n# fmt: off\nkeep_{i}= 2\n# fmt: on\n");
		}

		await FormatsOnce(input.ToString(), expected.ToString());
	}

	[TestMethod]
	[DataRow("x=orders[\n : , -2: , : : -1 , ... , 0\n]", "x = orders[\n    :,\n    -2:,\n    ::-1,\n    ...,\n    0\n]")]
	[DataRow("x=call(\n lambda p,q = (a,b):p>q, key=lambda a,b:a*b, * args\n)",
		"x = call(\n    lambda p, q=(a, b): p > q,\n    key=lambda a, b: a * b,\n    *args\n)")]
	[DataRow("flags=(\n active and # keep a quote\n has_bid or # or last\n last>0\n)",
		"flags = (\n    active and # keep a quote\n    has_bid or # or last\n    last > 0\n)")]
	[DataRow("z=fn(\n callback=lambda x,y = lambda a,b:a*b:x+y(1,2),price = -a\n)",
		"z = fn(\n    callback=lambda x, y=lambda a, b: a * b: x + y(1, 2),\n    price=-a\n)")]
	[DataRow("x=1\nif x:\n    # fmt: off\n    y=2 +3  \n    # fmt: on\n    z=10*-y\nw=2",
		"x = 1\nif x:\n    # fmt: off\n    y=2 +3  \n    # fmt: on\n    z = 10 * -y\nw = 2")]
	[DataRow("x=fn(\n a,b, # keep , ) =\n c = [ -v for v in rows if v!=0 ]\n)\n# end",
		"x = fn(\n    a,\n    b, # keep , ) =\n    c=[-v for v in rows if v != 0]\n)\n# end")]
	public Task MultilineOperatorsAndLambdaHeaders(string input, string expected)
		=> FormatsOnce(input, expected);

	[TestMethod]
	public async Task CombinedPrecedenceAndUnpacking()
	{
		(string Source, string Expected)[] operands =
		[
			("- a", "-a"),
			("p [ :2 ]", "p[:2]"),
			("p[1, :]", "p[1, :]"),
			("f( * x )", "f(*x)"),
			("g( ** d )", "g(**d)"),
			("r (v = -1)", "r(v=-1)"),
			("~ mask", "~mask"),
			("(x+y)", "(x + y)"),
		];

		string[] operators = ["+", "-", "*", "**", "//", "<<", "&", "@"];
		foreach (var left in operands)
		foreach (var right in operands)
		foreach (var op in operators)
		{
			var expression = $"v=({left.Source}{op}{right.Source})if p>0 else -1";
			var expected = $"v = ({left.Expected} {op} {right.Expected}) if p > 0 else -1";
			await FormatsOnce(expression, expected);
		}
	}

	[TestMethod]
	public Task ConcurrentDocumentsKeepTheirOwnNewlinesAndTabWidth()
		=> Task.WhenAll(Enumerable.Range(1, 24).Select(async i =>
		{
			var nl = i % 2 == 0 ? "\r\n" : "\n";
			var pad = new string(' ', i % 5 + 1);
			var source = $"if enabled:{nl}  place({nl}price,qty = {i}{nl}  ){nl}";
			var expected = $"if enabled:{nl}{pad}place({nl}{pad}{pad}price,{nl}{pad}{pad}qty={i}{nl}{pad}){nl}";
			var edits = await _formatter.FormatAsync(source, 0, source.Length, true, pad.Length, CancellationToken);
			foreach (var edit in edits.Reverse())
				source = source.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Text);

			AreEqual(expected, source);
		}));
}
