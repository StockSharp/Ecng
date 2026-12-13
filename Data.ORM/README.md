# Ecng object persistence for .NET

Store and query mapped entities using Ecng.Data. A database instance ties together an ADO.NET provider factory, a connection string and the SQL dialect for the target database.

```shell
dotnet add package Ecng.Data.ORM
```

## Create a database for a repository

Choose a provider factory and the matching dialect. This example assumes the caller supplies the connection settings and those two dependencies.

```csharp
using Ecng.Data;

using var database = new Database("Orders", connectionString, factory, dialect);
```

Use the database as `IStorage` in the repository. Await query execution and pass the request cancellation token when loading a page of entities.

[Source](https://github.com/StockSharp/Ecng/tree/master/Data.ORM) · [Ecng.Data.Entities.Generator](https://www.nuget.org/packages/Ecng.Data.Entities.Generator) · [Ecng.Data.PostgreSql](https://www.nuget.org/packages/Ecng.Data.PostgreSql) · [Ecng.Data.SQLite](https://www.nuget.org/packages/Ecng.Data.SQLite) · [Ecng.Data.SqlServer](https://www.nuget.org/packages/Ecng.Data.SqlServer)
