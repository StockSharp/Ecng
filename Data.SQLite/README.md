# Ecng SQL dialect for SQLite

Use SQLite syntax when Ecng data access code builds SQL. The dialect works with the ADO.NET provider and connection settings supplied by your application.

```shell
dotnet add package Ecng.Data.SQLite
```

## Configure SQLite

Select the shared dialect instance when configuring the database.

```csharp
using Ecng.Data;

var dialect = SQLiteDialect.Instance;
```

Pass `dialect` together with the SQLite provider factory to the Ecng ORM `Database` constructor. Check a small local database with an identity column and a paged query against your target engine before using the configuration in the application.

[Source](https://github.com/StockSharp/Ecng/tree/master/Data.SQLite) · [Ecng.Data](https://www.nuget.org/packages/Ecng.Data) · [Ecng.Data.ORM](https://www.nuget.org/packages/Ecng.Data.ORM)
