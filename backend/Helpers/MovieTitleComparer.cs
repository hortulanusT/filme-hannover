using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace backend.Helpers;

/// <summary>
/// How well two movie titles fit together.
/// </summary>
public enum TitleMatch
{
	/// <summary>Different titles, e.g. because of an additional number.</summary>
	None = 0,

	/// <summary>Only a single word is the same, e.g. "Komplizinnen". Needs a lot more proof.</summary>
	Word = 1,

	/// <summary>Only a part is the same, e.g. because one title has a subtitle or an additional word. Needs more proof.</summary>
	Partial = 2,

	/// <summary>A single letter is different. It's either a typo or another movie, e.g. "Monster" and "Monsters".</summary>
	Typo = 3,

	/// <summary>The same title with small differences, e.g. a missing article.</summary>
	Near = 4,

	/// <summary>The same title, apart from case, punctuation, accents and spaces.</summary>
	Exact = 5,
}

/// <summary>
/// Compares movie titles and prepares them for a search.
/// </summary>
public static partial class MovieTitleComparer
{
	private const int _minimumTypoLength = 6;
	private const int _minimumDistinctiveWords = 3;
	private const int _minimumDistinctiveLength = 12;
	private const int _minimumWordsForAdditionalWord = 4;

	private static readonly string[] _articles = ["der", "die", "das", "ein", "eine", "the", "a", "an"];
	private static readonly string[] _conjunctions = ["und", "and"];
	private static readonly string[] _saints = ["St.", "Saint", "Sankt"];

	// Every title is compared with many others, so its words are only determined once
	private static readonly ConcurrentDictionary<string, string[]> _words = new();

	/// <summary>
	/// Removes everything cinemas add to a title that isn't part of it, e.g. "Seniorenkino" or "Best of Cinema".
	/// </summary>
	public static string Clean(string title)
	{
		var result = ParenthesisRegex().Replace(title, " ");
		result = LabelPrefixRegex().Replace(result, string.Empty);

		result = LabelSuffixRegex().Replace(result, string.Empty);
		result = WhitespaceRegex().Replace(result, " ").Trim(':', '-', '–', ' ');
		return result.Length > 0 ? result : title.Trim();
	}

	/// <summary>
	/// Checks if the title belongs to an event that isn't a movie, e.g. an opera broadcast or a sneak preview.
	/// </summary>
	public static bool IsEvent(string title) => EventRegex().IsMatch(title);

	/// <summary>
	/// Gets the year of titles like "Emil und die Detektive (2026)".
	/// </summary>
	public static int? GetYear(string title)
	{
		var match = YearRegex().Match(title);
		return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
	}

	/// <summary>
	/// Compares two titles. Labels have to be removed with <see cref="Clean"/> before.
	/// </summary>
	public static TitleMatch Compare(string first, string second)
	{
		var best = TitleMatch.None;
		foreach (var firstVariant in SplitAlternatives(first))
		{
			foreach (var secondVariant in SplitAlternatives(second))
			{
				var match = CompareVariant(firstVariant, secondVariant);
				best = match > best ? match : best;
			}
		}
		return best;
	}

	/// <summary>
	/// Checks if a title consists of several titles of the same movie, e.g. "Comédie Française - De la Comédie-Française"
	/// with the German and the original one. Every part has to be a complete title, so other movies of a series don't fit.
	/// </summary>
	public static bool IsCombinationOf(string title, IReadOnlyCollection<string> titles)
	{
		var segments = GetSegments(title);
		return segments.Length > 1 && Array.TrueForAll(segments, s => titles.Any(t => Compare(s, t) >= TitleMatch.Near));
	}

	/// <summary>
	/// Gets the search terms for a title, the most promising ones first.
	/// </summary>
	public static IEnumerable<string> GetSearchTerms(string title)
	{
		List<string> terms = [];
		foreach (var variant in SplitAlternatives(title))
		{
			terms.Add(variant);
			// TMDb doesn't find some titles with punctuation
			terms.Add(WhitespaceRegex().Replace(PunctuationRegex().Replace(variant, " "), " ").Trim());

			// TMDb doesn't know that it's the same
			if (SaintRegex().IsMatch(variant))
			{
				terms.AddRange(_saints.Select(s => SaintRegex().Replace(variant, s)));
			}

			var words = GetWords(variant);
			if (words.Length == 2)
			{
				terms.Add(string.Concat(words));
			}

			var segments = GetSegments(variant);
			if (segments.Length > 1)
			{
				terms.AddRange(segments.Where(s => s.Length > 3));
			}
		}
		return terms.Where(t => t.Length > 0);
	}

	private static TitleMatch CompareVariant(string first, string second)
	{
		var firstWords = GetWords(first);
		var secondWords = GetWords(second);
		if (firstWords.Length == 0 || secondWords.Length == 0)
		{
			return TitleMatch.None;
		}

		if (IsSame(firstWords, secondWords))
		{
			return TitleMatch.Exact;
		}

		if (IsSame(GetWords(RemoveMovieSuffix(first)), GetWords(RemoveMovieSuffix(second))))
		{
			return TitleMatch.Near;
		}

		if (IsSameWithTypos(firstWords, secondWords))
		{
			return TitleMatch.Typo;
		}

		// "Bluey The Movie" and "The Bluey Movie" or "Die Klaus und Erika Mann-Story" and "The Erika and Klaus Mann Story"
		if (HasSameWords(firstWords, secondWords) || HasSameWords(RemoveArticles(firstWords), RemoveArticles(secondWords)))
		{
			return TitleMatch.Near;
		}

		var firstWithoutArticle = RemoveArticle(firstWords);
		if (IsSame(firstWithoutArticle, RemoveArticle(secondWords)))
		{
			// "Sneak" and "The Sneak" are most likely different movies, "Töchter Europas" and "Die Töchter Europas" aren't.
			return firstWithoutArticle.Length > 1 ? TitleMatch.Near : TitleMatch.Word;
		}

		if (HasAdditionalWord(firstWords, secondWords) || HasAdditionalWord(secondWords, firstWords))
		{
			return TitleMatch.Partial;
		}

		return CompareSegments(first, second);
	}

	/// <summary>
	/// Checks if one title is the other one with an additional subtitle or prefix, or if both share a distinctive subtitle.
	/// The same start isn't enough, because that's often the name of a series.
	/// </summary>
	private static TitleMatch CompareSegments(string first, string second)
	{
		var firstSegments = GetSegments(first).Select(GetWords).Where(w => w.Length > 0).ToArray();
		var secondSegments = GetSegments(second).Select(GetWords).Where(w => w.Length > 0).ToArray();

		if (IsStartOrEnd(firstSegments, secondSegments) || IsStartOrEnd(secondSegments, firstSegments))
		{
			return Math.Min(firstSegments.Sum(w => w.Length), secondSegments.Sum(w => w.Length)) > 1 ? TitleMatch.Partial : TitleMatch.Word;
		}

		return firstSegments.Length > 1 && secondSegments.Length > 1 && IsDistinctive(firstSegments[^1]) && IsSame(firstSegments[^1], secondSegments[^1])
			? TitleMatch.Partial
			: TitleMatch.None;
	}

	private static bool IsStartOrEnd(string[][] shortTitle, string[][] longTitle)
	{
		if (shortTitle.Length == 0 || shortTitle.Length >= longTitle.Length)
		{
			return false;
		}

		var words = shortTitle.SelectMany(w => w).ToArray();
		var additionalSegments = longTitle.Length - shortTitle.Length;
		return (IsSame(words, [.. longTitle.Take(shortTitle.Length).SelectMany(w => w)]) && !IsSequel(longTitle.TakeLast(additionalSegments)))
			|| (IsSame(words, [.. longTitle.TakeLast(shortTitle.Length).SelectMany(w => w)]) && !IsSequel(longTitle.Take(additionalSegments)));
	}

	private static bool IsSequel(IEnumerable<string[]> additionalSegments)
	{
		return additionalSegments.Any(words => words.Any(w => w.All(char.IsDigit)));
	}

	private static bool IsDistinctive(string[] words)
	{
		return words.Length >= _minimumDistinctiveWords && words.Sum(w => w.Length) >= _minimumDistinctiveLength;
	}

	private static bool IsSame(string[] first, string[] second)
	{
		return string.Concat(first).Equals(string.Concat(second), StringComparison.Ordinal);
	}

	/// <summary>
	/// Checks if a long title only has another word order.
	/// </summary>
	private static bool HasSameWords(string[] first, string[] second)
	{
		return first.Length >= _minimumDistinctiveWords && first.Order().SequenceEqual(second.Order());
	}

	/// <summary>
	/// Allows a single wrong letter in one long word. Additional words or different numbers are never a typo.
	/// </summary>
	private static bool IsSameWithTypos(string[] first, string[] second)
	{
		if (first.Length != second.Length)
		{
			return false;
		}

		var different = first.Zip(second).Where(pair => pair.First != pair.Second).ToArray();
		return different.Length == 1
			&& Math.Min(different[0].First.Length, different[0].Second.Length) >= _minimumTypoLength
			&& !different[0].First.Any(char.IsDigit)
			&& !different[0].Second.Any(char.IsDigit)
			&& Fastenshtein.Levenshtein.Distance(different[0].First, different[0].Second) == 1;
	}

	/// <summary>
	/// Checks if a long title only has one more word than the other one, e.g. "Vernunft ist (auch) keine Lösung".
	/// An additional number is most likely a sequel.
	/// </summary>
	private static bool HasAdditionalWord(string[] shortTitle, string[] longTitle)
	{
		if (shortTitle.Length < _minimumWordsForAdditionalWord || longTitle.Length != shortTitle.Length + 1)
		{
			return false;
		}

		var position = shortTitle.Zip(longTitle).TakeWhile(pair => pair.First == pair.Second).Count();
		return !longTitle[position].Any(char.IsDigit) && shortTitle[position..].SequenceEqual(longTitle[(position + 1)..]);
	}

	private static string[] RemoveArticle(string[] words)
	{
		return words.Length > 1 && _articles.Contains(words[0]) ? words[1..] : words;
	}

	private static string[] RemoveArticles(string[] words) => [.. words.Where(w => !_articles.Contains(w))];

	private static string RemoveMovieSuffix(string title) => MovieSuffixRegex().Replace(title, string.Empty);

	private static string[] GetSegments(string title)
	{
		return [.. SegmentRegex().Split(title).Select(s => s.Trim()).Where(s => s.Length > 0)];
	}

	/// <summary>
	/// Splits "nach/durch Afrika" into "nach Afrika" and "durch Afrika".
	/// </summary>
	private static IEnumerable<string> SplitAlternatives(string title)
	{
		yield return title;
		if (AlternativeRegex().IsMatch(title))
		{
			yield return AlternativeRegex().Replace(title, "$1");
			yield return AlternativeRegex().Replace(title, "$2");
		}
	}

	/// <summary>
	/// Gets the lower case words of a title without punctuation, accents and conjunctions. "Saint" and "Sankt" become "st".
	/// </summary>
	private static string[] GetWords(string title) => _words.GetOrAdd(title, SplitWords);

	private static string[] SplitWords(string title)
	{
		// These letters aren't a combination of a base letter and an accent
		title = title.ToLowerInvariant().Replace("ß", "ss").Replace('ı', 'i').Replace('ø', 'o').Replace("æ", "ae");

		var builder = new StringBuilder(title.Length);
		foreach (var character in title.Normalize(NormalizationForm.FormD))
		{
			if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
			{
				builder.Append(character);
			}
		}

		var words = PunctuationRegex().Replace(ApostropheRegex().Replace(builder.ToString(), string.Empty), " ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
		words = [.. words.Select(w => w is "saint" or "sankt" ? "st" : w)];
		var withoutConjunctions = words.Where(w => !_conjunctions.Contains(w)).ToArray();
		return withoutConjunctions.Length > 0 ? withoutConjunctions : words;
	}

	private const string _labels = @"Best of Cinema|Das Kinoerlebnis|Dinner-?kino|Senioren-?kino|Mitmach-?kino|CineSpecial|CineAnime|Kinofest|Mein erster Kinobesuch|(?:Early\s+)?Fan[\s-]Preview|(?:The\s+)?Final Cut|Director'?s Cut|Extended (?:Version|Cut|Edition)|(?:CineLady\s+|Happy Family\s+)?Preview|Vorpremiere|Wiederaufführung|Anime Nights \d{4}";

	// There can be more than one label at the end
	[GeneratedRegex(@"(?:(?:\s*[-–:|]\s*['""‘’“”„]?|\s+['""‘’“”„])(?:" + _labels + @")['""‘’“”]?\s*)+$", RegexOptions.IgnoreCase)]
	private static partial Regex LabelSuffixRegex();

	[GeneratedRegex(@"^\s*['""‘’“”„]?(?:Zum Knallerpreis|" + _labels + @")['""‘’“”]?\s*[-–:|]\s*", RegexOptions.IgnoreCase)]
	private static partial Regex LabelPrefixRegex();

	[GeneratedRegex(@"\bMet(?:ropolitan)?[\s-]Opera\b|\bMET\s+\d{4}|\baus der MET\b|\bRoyal (?:Ballet|Opera)\b|\bRBO\b|\bsneak(?:y friday|[\s-]preview)\b|^\s*sneak\s*$|\bLive to Projection\b|\bLive[\s-]Viewing\b|\bFilmquiz\b", RegexOptions.IgnoreCase)]
	private static partial Regex EventRegex();

	[GeneratedRegex(@"\((19\d{2}|20\d{2})\)")]
	private static partial Regex YearRegex();

	[GeneratedRegex(@"\([^)]*\)")]
	private static partial Regex ParenthesisRegex();

	[GeneratedRegex(@"[\s:–-]+(?:der Film|the Movie)\W*$", RegexOptions.IgnoreCase)]
	private static partial Regex MovieSuffixRegex();

	[GeneratedRegex(@"\s+[-–—]\s*|\s*[–—]\s+|:\s+")]
	private static partial Regex SegmentRegex();

	[GeneratedRegex(@"(\w+)/(\w+)")]
	private static partial Regex AlternativeRegex();

	[GeneratedRegex(@"['`´‘’]")]
	private static partial Regex ApostropheRegex();

	[GeneratedRegex(@"[^\w\s]|_")]
	private static partial Regex PunctuationRegex();

	[GeneratedRegex(@"\b(?:Saint|Sankt|St\.?)(?=\s)", RegexOptions.IgnoreCase)]
	private static partial Regex SaintRegex();

	[GeneratedRegex(@"\s+")]
	private static partial Regex WhitespaceRegex();
}
