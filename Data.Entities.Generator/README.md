# Ecng persistence source generator

Generate entity mappings for Ecng.Data and report synchronous database queries during C# compilation. Use the package in the project that declares the persistent types.

```shell
dotnet add package Ecng.Data.Entities.Generator
```

## Check a mapping

Declare the entity as a partial class and provide its identity through an `Id` property or the identity attribute. The generator examines the class hierarchy and emits persistence code, including the schema for `IDbPersistable`.

Inspect generated sources when adding a relationship. Run a save and reload test to verify that the related entity ID is preserved. The included query analyzer also flags synchronous query materialization.

[Source](https://github.com/StockSharp/Ecng/tree/master/Data.Entities.Generator) · [Ecng.Data](https://www.nuget.org/packages/Ecng.Data) · [Ecng.Data.ORM](https://www.nuget.org/packages/Ecng.Data.ORM)
