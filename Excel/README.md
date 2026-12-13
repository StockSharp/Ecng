# Ecng spreadsheet interfaces

Build spreadsheet import and export routines against a common .NET API. Choose the Open XML or DevExpress provider in the application that opens the workbook.

```shell
dotnet add package Ecng.Excel
```

## Write a worksheet

Accept an `IExcelWorkerProvider` and an output stream. The worker takes the column index first and the row index second.

```csharp
using var book = provider.CreateNew(outputStream);
book.AddSheet().RenameSheet("Prices");
book.SetCell(0, 0, "Symbol").SetCell(1, 0, "Price");
```

Use `OpenExist` with a provider that supports reading to inspect a workbook. Select a sheet with `SwitchSheet` before reading its cells.

[Source](https://github.com/StockSharp/Ecng/tree/master/Excel) · [Ecng.Excel.OpenXml](https://www.nuget.org/packages/Ecng.Excel.OpenXml) · [Ecng.Excel.DX](https://www.nuget.org/packages/Ecng.Excel.DX)
