using backend.Models;
using System.Text.RegularExpressions;

namespace backend.Helpers;

public static partial class MovieHelper
{
	private static readonly Dictionary<MovieRating, string[]> _movieRatingMap = new()
	{
		{ MovieRating.FSK0, ["FSK 0", "FSK0", "FSK_0", "FSK: 0", "ab 0 "] },
		{ MovieRating.FSK6, ["FSK 6", "FSK6","FSK_6", "FSK: 6", "ab 6 "] },
		{ MovieRating.FSK12, ["FSK 12", "FSK12", "FSK_12","FSK: 12", "ab 12 "] },
		{ MovieRating.FSK16, ["FSK 16", "FSK16", "FSK_16","FSK: 16", "ab 16"] },
		{ MovieRating.FSK18, ["FSK 18", "FSK18", "FSK_18","FSK: 18", "ab 18"] },
		{ MovieRating.Unrated, ["keine Freigabe", "FSK ?", "FSK_255", "FSKnotKnown"] }
	};

	/// <param name="age">The minimum age, e.g. 12 for "FSK 12". Null if the cinema doesn't provide it.</param>
	public static MovieRating GetRatingFromAge(int? age)
	{
		return age.HasValue && Enum.IsDefined((MovieRating)age.Value) ? (MovieRating)age.Value : MovieRating.Unknown;
	}

	public static MovieRating GetRatingMatch(string? ratingString)
	{
		if (string.IsNullOrWhiteSpace(ratingString))
		{
			return MovieRating.Unknown;
		}
		foreach (var (key, values) in _movieRatingMap)
		{
			if (Array.Exists(values, v => ratingString.Contains(v, StringComparison.CurrentCultureIgnoreCase)))
			{
				return key;
			}
		}
		return MovieRating.Unknown;
	}

	public static MovieRating GetRating(string text, string regEx = @"FSK\s*(\d{1,2})\s*J")
	{
		var ratingRegex = new Regex(regEx, RegexOptions.IgnoreCase);
		var ratingMatch = ratingRegex.Match(text);
		if (ratingMatch.Success)
		{
			return GetRatingFromAge(int.Parse(ratingMatch.Groups[1].Value));
		}
		return MovieRating.Unknown;
	}

	/// <returns>The runtime or null if there is none.</returns>
	public static TimeSpan? GetRuntime(string text, string regEx = @"(\d{1,3})\s*min\.?")
	{
		var runtimeRegex = new Regex(regEx, RegexOptions.IgnoreCase);
		var runtimeMatch = runtimeRegex.Match(text);
		if (!int.TryParse(runtimeMatch.Groups[1].Value, out int runtimeInt))
		{
			return null;
		}
		return ValidateRuntime(runtimeInt);
	}

	/// <summary>
	/// Gets the year from the details of a movie, e.g. "Kirill Serebrennikow, Russland/Frankreich, 2018, 128 Min.".
	/// </summary>
	/// <returns>The year or null if there is none.</returns>
	public static int? GetYear(string text)
	{
		return int.TryParse(YearRegex().Match(text).Groups[1].Value, out var year) ? year : null;
	}

	[GeneratedRegex(@"\b(19\d{2}|20\d{2})\s*,")]
	private static partial Regex YearRegex();

	/// <returns>The runtime or null if it's missing or implausible.</returns>
	public static TimeSpan? ValidateRuntime(int? runtimeInt)
	{
		if (runtimeInt.HasValue)
		{
			var runtime = TimeSpan.FromMinutes(runtimeInt.Value);
			if (runtime.TotalMinutes > 5 && runtime.TotalHours < 12)
			{
				return runtime;
			}
		}
		return null;
	}
}
