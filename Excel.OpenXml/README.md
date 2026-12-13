# Open XML workbooks for Ecng.Excel

Read and write XLSX files from a .NET application using the Open XML SDK. This provider works with streams, so the same report can be saved to a file or returned from a service.

```shell
dotnet add package Ecng.Excel.OpenXml
```

## Create an XLSX file

Use the provider through the shared Excel interface. Dispose the workbook before reading the completed file.

```csharp
using Ecng.Excel;

IExcelWorkerProvider provider = new OpenXmlExcelWorkerProvider();
using var file = System.IO.File.Create("prices.xlsx");
using var book = provider.CreateNew(file);
book.AddSheet().RenameSheet("Prices");
book.SetCell(0, 0, "Symbol").SetCell(1, 0, "Price");
```

Use `provider.OpenExist(stream)` to read an existing workbook.

[Source](https://github.com/StockSharp/Ecng/tree/master/Excel.OpenXml) · [Ecng.Excel](https://www.nuget.org/packages/Ecng.Excel)
