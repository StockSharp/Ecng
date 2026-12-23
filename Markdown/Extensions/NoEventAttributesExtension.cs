namespace Ecng.Markdown.Extensions;

using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

/// <summary>
/// Restricts links, embedded pages and attributes in untrusted markdown, including nested styled text.
/// </summary>
public class NoEventAttributesExtension : IMarkdownExtension
{
	/// <inheritdoc />
	public void Setup(MarkdownPipelineBuilder pipeline)
	{
		ArgumentNullException.ThrowIfNull(pipeline);

		pipeline.DocumentProcessed -= Strip;
		pipeline.DocumentProcessed += Strip;
	}

	/// <inheritdoc />
	public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
	{
	}

	private static void Strip(MarkdownDocument document)
	{
		foreach (var node in document.Descendants())
		{
			if (node is IframeBlock frame)
				frame.IsSandboxed = true;

			if (node is LinkInline link && !UrlHelper.IsSafeLink(link.Url))
				link.Url = string.Empty;

			if (node.TryGetAttributes()?.Properties is { Count: > 0 } properties)
				properties.RemoveAll(p => p.Key.StartsWithIgnoreCase("on") || p.Key.EqualsIgnoreCase("href") ||
					p.Key.EqualsIgnoreCase("src") || p.Key.EqualsIgnoreCase("srcdoc") || p.Key.EqualsIgnoreCase("data-video"));
		}
	}
}
