# DevExpress workbook export for Ecng.Excel

Generate spreadsheet reports with the DevExpress Excel exporter. Applications can keep the code that writes rows and formats columns behind the shared Ecng.Excel interfaces.

```shell
dotnet add package Ecng.Excel.DX
```

## Select the DevExpress provider

Supply the DevExpress runtime dependencies for your application and create the provider at the reporting boundary.

```csharp
using Ecng.Excel;

IExcelWorkerProvider provider = new DevExpExcelWorkerProvider();
```

Pass the provider to the report writer, call `CreateNew` with the destination stream and dispose the workbook to finish writing the file.

[Source](https://github.com/StockSharp/Ecng/tree/master/Excel.DX) · [Ecng.Excel](https://www.nuget.org/packages/Ecng.Excel) · [Ecng.Excel.OpenXml](https://www.nuget.org/packages/Ecng.Excel.OpenXml)
