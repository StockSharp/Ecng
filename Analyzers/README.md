# Ecng asynchronous code analyzer

Catch blocking calls to Ecng and Nito async helpers while compiling a C# project. The analyzer runs in Roslyn and reports the call site in the build output.

```shell
dotnet add package Ecng.Analyzers
```

## Resolve ECNGASYNC001

A call to `AsyncHelper.Run` or `AsyncContext.Run` holds the calling thread while the asynchronous operation completes. On a busy server, concurrent requests can exhaust the available worker threads.

Make the caller asynchronous, await the operation and pass the cancellation token through the call chain. Build the project again to verify the diagnostic is gone.

[Source](https://github.com/StockSharp/Ecng/tree/master/Analyzers) · [Ecng.Common](https://www.nuget.org/packages/Ecng.Common)
