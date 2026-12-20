using backend.Models;
using System.Text.RegularExpressions;

namespace backend.Helpers;

/// <summary>
/// Detects the kind of a special screening, e.g. "Preview" or "Seniorenkino".
/// </summary>
public static partial class ShowTimeInfoHelper
{
	public const string SneakTitle = "Sneak Preview";

	/// <summary>
	/// A label that cinemas add to the title of a movie or provide separately.
	/// </summary>
	/// <param name="Kind">The kind of the info.</param>
	/// <param name="Text">The text shown to the user. Null if the label is only removed from titles, because it doesn't
	/// say anything about the showing.</param>
	/// <param name="Pattern">Everything the cinemas use for it.</param>
	/// <param name="Unambiguous">True if no movie is called like it, e.g. "Seniorenkino", but not "Happy Family". Then it's
	/// also found if it's the whole title or if there is only a space after it.</param>
	private sealed record Label(ShowTimeInfoKind Kind, string? Text, string Pattern, bool Unambiguous = false);

	// The more specific labels of a kind have to be first
	private static readonly Label[] _labels =
	[
		new(ShowTimeInfoKind.Preview, "CineLady Preview", @"CineLady(?:\s+Preview)?", Unambiguous: true),
		new(ShowTimeInfoKind.Preview, "Happy Family Preview", @"Happy Family(?:\s+Preview)?"),
		new(ShowTimeInfoKind.Preview, "Fan Preview", @"(?:Early\s+)?Fan[\s-]Preview", Unambiguous: true),
		new(ShowTimeInfoKind.Preview, "Premiere", "Premiere"),
		new(ShowTimeInfoKind.Preview, "Preview", @"Preview|Vorpremiere|Sparkle[\s-]?Preview"),

		new(ShowTimeInfoKind.Special, "Best of Cinema", "Best of Cinema", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Filmklassiker", "Filmklassiker", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Wiederaufführung", "Wiederaufführung", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Kinotour", "Kinotour", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Kinofest", "Kinofest", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Seniorenkino", @"Senioren[\s-]?kino", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Mein erster Kinobesuch", "Mein erster Kinobesuch", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Mini-Mornings", @"Mini[\s-]?Mornings", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Kinderkino EXTRA", "Kinderkino EXTRA", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Kinderwagen-Kino", @"Kinderwagen[\s-]?kino", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Kinofuchs", "Kinofuchs", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Mitmachkino", @"Mitmach[\s-]?kino", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Dinner-Kino", @"Dinner[\s-]?kino", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "Stricken im Kino", @"Stricken (?:im|&|und) Kino", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "MonGay-Filmnacht", @"MonGay[\s-]?Filmnacht", Unambiguous: true),
		new(ShowTimeInfoKind.Special, "WoMonGay", "WoMonGay", Unambiguous: true),

		new(ShowTimeInfoKind.Special, null, @"CineSpecial|CineAnime|Anime Nights \d{4}", Unambiguous: true),
		new(ShowTimeInfoKind.Special, null, "Das Kinoerlebnis|Zum Knallerpreis"),
	];

	// Versions of a movie, e.g. "Blade Runner – The Final Cut". They are part of its name, so they are only removed to find it.
	private const string _cutPattern = @"(?:The\s+)?Final Cut|Director'?s Cut|Extended (?:Version|Cut|Edition)";

	private const string _quoteBefore = @"['""‘’“”„]";
	private const string _quoteAfter = @"['""‘’“”]";
	private const RegexOptions _regexOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
	private static readonly TimeSpan _regexTimeout = TimeSpan.FromSeconds(1);

	private static readonly string _labelPattern = string.Join('|', _labels.Select(l => l.Pattern));
	private static readonly string _unambiguousPattern = string.Join('|', _labels.Where(l => l.Unambiguous).Select(l => l.Pattern));

	// Attributes and notes can consist of a label only. Titles only if it's unambiguous, e.g. not the movie "Happy Family".
	private static readonly Regex _labelRegex = new($@"^\s*(?<label>{_labelPattern})\s*$", _regexOptions, _regexTimeout);
	private static readonly Regex _titleLabelRegex = new($@"^\s*(?<label>{_unambiguousPattern})\s*$", _regexOptions, _regexTimeout);

	private static readonly Regex _labelPrefixRegex = BuildPrefixRegex($"{_labelPattern}|{_cutPattern}");
	private static readonly Regex _labelSuffixRegex = BuildSuffixRegex($"{_labelPattern}|{_cutPattern}");
	private static readonly Regex _labelPrefixWithoutCutsRegex = BuildPrefixRegex(_labelPattern);
	private static readonly Regex _labelSuffixWithoutCutsRegex = BuildSuffixRegex(_labelPattern);

	/// <summary>
	/// Gets the infos from the titles of a showing and from notes or names of events. In titles the labels have to be at
	/// the start, at the end or in brackets, as they can also be a regular part of a title, e.g. "The Preview Murder Mystery".
	/// </summary>
	public static List<ShowTimeInfo> GetInfos(string? title) => GetInfos([title], []);

	/// <inheritdoc cref="GetInfos(string?)"/>
	public static List<ShowTimeInfo> GetInfos(IEnumerable<string?> titles, IEnumerable<string?> notes)
	{
		var names = new List<string>();
		foreach (var (text, isTitle) in titles.Select(t => (t, true)).Concat(notes.Select(n => (n, false))))
		{
			if (text is null)
			{
				continue;
			}

			if (GetSneakType(text) is { } sneakType)
			{
				// The kind of a sneak preview is part of its name
				return sneakType.Length > 0 ? [new ShowTimeInfo(ShowTimeInfoKind.Sneak, sneakType)] : [];
			}

			var brackets = BracketRegex().Matches(text).Select(m => (m.Groups[1].Value, false));
			foreach (var (part, isTitlePart) in brackets.Append((BracketRegex().Replace(text, " "), isTitle)))
			{
				names.AddRange(new[] { isTitlePart ? _titleLabelRegex : _labelRegex, _labelPrefixRegex, _labelSuffixRegex }
					.SelectMany(r => r.Match(part).Groups["label"].Captures.Select(c => c.Value)));
			}
		}

		var labels = _labels.Where(l => l.Text is not null && names.Exists(n => IsLabel(n, l))).ToList();
		// "Preview" is redundant, if it's already a "CineLady Preview"
		var preview = labels.Find(l => l.Kind is ShowTimeInfoKind.Preview);
		return [.. labels.Where(l => l.Kind is not ShowTimeInfoKind.Preview || l == preview).Select(l => new ShowTimeInfo(l.Kind, l.Text!))];
	}

	/// <summary>
	/// Removes all labels from the start and the end of a title.
	/// </summary>
	/// <param name="title">The title.</param>
	/// <param name="keepCuts">Keeps versions like "Final Cut", e.g. for the name shown to the user.</param>
	public static string RemoveLabels(string title, bool keepCuts = false)
	{
		var (prefixRegex, suffixRegex) = keepCuts ? (_labelPrefixWithoutCutsRegex, _labelSuffixWithoutCutsRegex) : (_labelPrefixRegex, _labelSuffixRegex);
		var result = suffixRegex.Replace(prefixRegex.Replace(title, string.Empty), string.Empty);
		return string.IsNullOrWhiteSpace(result) ? title : result;
	}

	/// <summary>
	/// Checks if it's a sneak preview. The movie is a surprise, so all of them are the same one for us.
	/// </summary>
	public static bool IsSneak(string title) => SneakRegex().IsMatch(title) || SneakRegex().IsMatch(RemoveVersionAndBrackets(title));

	/// <summary>
	/// Gets the type of a sneak preview, e.g. "Horror Sneak Preview". It's empty for a regular one and null for other movies.
	/// </summary>
	private static string? GetSneakType(string title)
	{
		if (!IsSneak(title))
		{
			return null;
		}

		var type = WhitespaceRegex().Replace(RemoveVersionAndBrackets(title), " ").Trim(':', '-', '–', ' ');
		return RegularSneakRegex().IsMatch(type) ? string.Empty : type;
	}

	/// <summary>
	/// Removes the version, e.g. "Horror-Sneak – engl. OmU" or "Horror-Sneak (OV)", and all other brackets.
	/// </summary>
	private static string RemoveVersionAndBrackets(string title)
	{
		var result = BracketRegex().Replace(ShowTimeHelper.RemoveVersion(title), " ");
		return VersionRegex().Replace(result, " ");
	}

	private static Regex BuildPrefixRegex(string labels) => new(
		$@"^\s*{_quoteBefore}?(?:(?<label>{labels}){_quoteAfter}?\s*[-–:|]\s*"
		+ $@"|(?<label>{_unambiguousPattern}){_quoteAfter}?\s+(?!(?:{labels}){_quoteAfter}?\s*$))",
		_regexOptions, _regexTimeout);

	// There can be more than one label at the end
	private static Regex BuildSuffixRegex(string labels) => new(
		$@"(?:(?:\s*[-–:|]\s*{_quoteBefore}?|\s+{_quoteBefore})(?<label>{labels}){_quoteAfter}?\s*)+$",
		_regexOptions, _regexTimeout);

	private static bool IsLabel(string name, Label label) => Regex.IsMatch(name, $"^(?:{label.Pattern})$", _regexOptions, _regexTimeout);

	[GeneratedRegex(@"\bsneak(?:y friday|[\s-]preview)\b|^\s*sneak\s*$|\p{L}-sneak\s*$", RegexOptions.IgnoreCase)]
	private static partial Regex SneakRegex();

	[GeneratedRegex(@"^sneak(?:[\s-]preview)?$", RegexOptions.IgnoreCase)]
	private static partial Regex RegularSneakRegex();

	[GeneratedRegex(@"\b(?:OV|Om[ed]?U)\b", RegexOptions.IgnoreCase)]
	private static partial Regex VersionRegex();

	[GeneratedRegex(@"\(([^()]*)\)")]
	private static partial Regex BracketRegex();

	[GeneratedRegex(@"\s+")]
	private static partial Regex WhitespaceRegex();
}
