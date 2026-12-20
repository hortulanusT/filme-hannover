namespace backend.Models;

public enum ShowTimeInfoKind
{
	Version = 0,
}

/// <summary>
/// Something special about a showing.
/// </summary>
/// <param name="Kind">The kind of the info.</param>
/// <param name="Text">The text shown to the user, without brackets.</param>
public sealed record ShowTimeInfo(ShowTimeInfoKind Kind, string Text);
