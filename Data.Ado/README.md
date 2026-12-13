# Ecng ADO.NET database provider

Use an ADO.NET connection factory with Ecng data access code. The provider handles command execution while the application supplies the database-specific connection.

```shell
dotnet add package Ecng.Data.Ado
```

## Configure the provider

Construct `AdoDatabaseProvider` with a function that creates a `DbConnection` from the supplied `DatabaseConnectionPair`. Return a fresh connection for each request.

Use the SQL dialect for the target database. Test a parameterized query and cancellation with the same provider configuration the application will use.

[Source](https://github.com/StockSharp/Ecng/tree/master/Data.Ado) · [Ecng.Data](https://www.nuget.org/packages/Ecng.Data) · [Ecng.Data.ORM](https://www.nuget.org/packages/Ecng.Data.ORM)
