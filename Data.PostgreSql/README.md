# Ecng SQL dialect for PostgreSQL

Use PostgreSQL syntax when Ecng data access code builds SQL. The dialect works with the ADO.NET provider and connection settings supplied by your application.

```shell
dotnet add package Ecng.Data.PostgreSql
```

## Configure PostgreSQL

Select the shared dialect instance when configuring the database.

```csharp
using Ecng.Data;

var dialect = PostgreSqlDialect.Instance;
```

Pass `dialect` together with the PostgreSQL provider factory to the Ecng ORM `Database` constructor. Check a query with a mixed-case identifier, a date filter and a page of results against your target engine before using the configuration in the application.

[Source](https://github.com/StockSharp/Ecng/tree/master/Data.PostgreSql) · [Ecng.Data](https://www.nuget.org/packages/Ecng.Data) · [Ecng.Data.ORM](https://www.nuget.org/packages/Ecng.Data.ORM)
