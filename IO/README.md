# Ecng stream and CSV utilities

Process delimited files without loading an entire table into memory. The package also provides stream wrappers and file system abstractions for import and export workflows.

```shell
dotnet add package Ecng.IO
```

## Read a price file

This example reads a semicolon-separated stream without a header. Each line contains a symbol and a price.

```csharp
using Ecng.IO;

using var csv = new FastCsvReader("ABC;125\nDEF;130\n", "\n");
while (await csv.NextLineAsync())
{
    var symbol = csv.ReadString();
    var price = csv.ReadDecimal();
    System.Console.WriteLine($"{symbol} {price}");
}
```

Set `ColumnSeparator` for another delimiter. For large inputs, construct the reader with a stream or a text reader.

[Source](https://github.com/StockSharp/Ecng/tree/master/IO) · [Ecng.Common](https://www.nuget.org/packages/Ecng.Common)
