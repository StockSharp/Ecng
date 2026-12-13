# Ecng SQL dialect for SQL Server

Use SQL Server syntax when Ecng data access code builds SQL. The dialect works with the ADO.NET provider and connection settings supplied by your application.

```shell
dotnet add package Ecng.Data.SqlServer
```

## Configure SQL Server

Select the shared dialect instance when configuring the database.

```csharp
using Ecng.Data;

var dialect = SqlServerDialect.Instance;
```

Pass `dialect` together with the SQL Server provider factory to the Ecng ORM `Database` constructor. Check a query with a schema-qualified table name, a parameter and a page of ordered results against your target engine before using the configuration in the application.

[Source](https://github.com/StockSharp/Ecng/tree/master/Data.SqlServer) · [Ecng.Data](https://www.nuget.org/packages/Ecng.Data) · [Ecng.Data.ORM](https://www.nuget.org/packages/Ecng.Data.ORM)
