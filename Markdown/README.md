# Ecng Markdown documents

Parse a Markdown message once and present its text, links and rich content through a host-specific renderer. The package builds a document model shared by desktop clients.

```shell
dotnet add package Ecng.Markdown
```

## Prepare content for display

Pass the text and the references already resolved by the service to `MarkdownDocumentFactory.Create`.

```csharp
using Ecng.Markdown;

var document = MarkdownDocumentFactory.Create(text, resolvedData);
```

The method returns an `MdDocument`. Render its blocks with the host's layout and colors. Apply access rules before sending source text or reference data to the client.

[Source](https://github.com/StockSharp/Ecng/tree/master/Markdown) · [Ecng.Common](https://www.nuget.org/packages/Ecng.Common)
