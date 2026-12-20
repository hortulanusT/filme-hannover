using HtmlAgilityPack;

namespace backend.Helpers;

public static class HtmlHelper
{
	/// <summary>
	/// Loads HTML and decodes all of its texts and attributes, so the scrapers don't have to take care of it.
	/// </summary>
	public static HtmlDocument Load(string? html)
	{
		var document = new HtmlDocument();
		document.LoadHtml(html ?? string.Empty);

		foreach (var node in document.DocumentNode.Descendants())
		{
			// Scripts contain code or JSON instead of HTML.
			if (node is HtmlTextNode textNode && textNode.ParentNode?.Name is not ("script" or "style"))
			{
				textNode.Text = Decode(textNode.Text);
			}

			foreach (var attribute in node.Attributes)
			{
				attribute.Value = Decode(attribute.Value);
			}
		}

		return document;
	}

	/// <summary>
	/// Decodes special characters, e.g. "&amp;uuml;". Non-breaking spaces are replaced by regular ones.
	/// </summary>
	public static string Decode(string? text)
	{
		return HtmlEntity.DeEntitize(text ?? string.Empty).Replace('\u00A0', ' ');
	}
}
