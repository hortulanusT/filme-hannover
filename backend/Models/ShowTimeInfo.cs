namespace backend.Models;

public enum ShowTimeInfoKind
{
	/// <summary>The version and language, e.g. "OmU, Englisch".</summary>
	Version = 0,

	/// <summary>A showing before the release, e.g. "CineLady Preview".</summary>
	Preview = 1,

	/// <summary>The type of a sneak preview, e.g. "Horror Sneak Preview".</summary>
	Sneak = 2,

	/// <summary>Any other special screening, e.g. "Seniorenkino".</summary>
	Special = 3,
}

/// <summary>
/// Something special about a showing.
/// </summary>
/// <param name="Kind">The kind of the info.</param>
/// <param name="Text">The text shown to the user, without brackets.</param>
public sealed record ShowTimeInfo(ShowTimeInfoKind Kind, string Text);
