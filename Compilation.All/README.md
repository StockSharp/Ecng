# Ecng compiler providers

Add the Roslyn, F# and Python providers together with the common Ecng compilation interfaces. Use the package when a .NET host lets users choose a source language.

```shell
dotnet add package Ecng.Compilation.All
```

## Compile a document

Select the provider for the document language. Prepare its references, compile through `ICompiler` and inspect the `CompilationResult` for diagnostics before using the output.

Keep the reference set with the source so a later compile resolves the same assemblies. The individual compiler packages are also available for single-language tools.

[Source](https://github.com/StockSharp/Ecng/tree/master/Compilation.All) · [Ecng.Compilation](https://www.nuget.org/packages/Ecng.Compilation) · [Ecng.Compilation.Roslyn](https://www.nuget.org/packages/Ecng.Compilation.Roslyn) · [Ecng.Compilation.FSharp](https://www.nuget.org/packages/Ecng.Compilation.FSharp) · [Ecng.Compilation.Python](https://www.nuget.org/packages/Ecng.Compilation.Python)
