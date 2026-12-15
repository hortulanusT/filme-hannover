namespace backend.Helpers;

/// <summary>
/// Everything that is known about a movie to identify it.
/// </summary>
/// <param name="Titles">All known titles.</param>
/// <param name="Year">The year of the release or production. Null if it's unknown.</param>
/// <param name="Runtime">The runtime in minutes. Null if it's unknown.</param>
public sealed record MovieIdentity(IReadOnlyCollection<string> Titles, int? Year, int? Runtime);

/// <summary>
/// A movie that could be the one we are looking for.
/// </summary>
public sealed record MovieCandidate(int Id, MovieIdentity Identity, DateTime? ReleaseDate = null, double Popularity = 0);

/// <summary>
/// Decides if two movies are the same. The title alone isn't enough for that, so year and runtime count as well.
/// </summary>
public static class MovieMatcher
{
	/// <summary>
	/// The score that is necessary to accept a match. An exact title is enough, as long as nothing contradicts it.
	/// A partial title needs a fitting runtime, a single word a fitting year as well.
	/// </summary>
	private const int _acceptedScore = 50;

	/// <summary>
	/// From this score on, title and either year or runtime fit, so there is no need to search any further.
	/// </summary>
	private const int _certainScore = 75;

	/// <summary>
	/// Everything below this runtime in minutes is a short film.
	/// </summary>
	private const int _minimumFeatureRuntime = 40;

	/// <summary>
	/// Selects the best fitting candidate. Null if there is none or if it's unclear.
	/// </summary>
	public static MovieCandidate? FindBest(MovieIdentity movie, IEnumerable<MovieCandidate> candidates, DateTime today)
	{
		return candidates
			.Select((candidate, index) => (candidate, index, score: GetScore(movie, candidate.Identity)))
			.Where(e => e.score >= _acceptedScore)
			.OrderByDescending(e => e.score + GetPreference(movie, e.candidate, today))
			.ThenBy(e => e.index)
			.FirstOrDefault().candidate;
	}

	public static bool IsSameMovie(MovieIdentity first, MovieIdentity second)
	{
		return GetTitleMatch(first, second) >= TitleMatch.Near && GetScore(first, second) >= _acceptedScore;
	}

	public static bool IsCertain(MovieIdentity movie, MovieIdentity candidate) => GetScore(movie, candidate) >= _certainScore;

	private static TitleMatch GetTitleMatch(MovieIdentity movie, MovieIdentity candidate)
	{
		return movie.Titles
			.SelectMany(_ => candidate.Titles, MovieTitleComparer.Compare)
			.DefaultIfEmpty(TitleMatch.None)
			.Max();
	}

	private static int GetScore(MovieIdentity movie, MovieIdentity candidate)
	{
		var titleScore = GetTitleMatch(movie, candidate) switch
		{
			TitleMatch.Exact => 60,
			TitleMatch.Near => 50,
			TitleMatch.Partial => 25,
			TitleMatch.Word => 10,
			_ => 0,
		};

		// TMDb has entries without any data. If there is something to compare, a missing value is suspicious.
		var isEmpty = candidate.Year is null && candidate.Runtime is null && (movie.Year ?? movie.Runtime) is not null;
		if (titleScore == 0 || isEmpty)
		{
			return 0;
		}

		return titleScore + GetYearScore(movie.Year, candidate.Year) + GetRuntimeScore(movie.Runtime, candidate.Runtime);
	}

	private static int GetYearScore(int? year, int? candidateYear)
	{
		if (year is null || candidateYear is null)
		{
			return 0;
		}

		// Some cinemas use the year of the production, which is often one year before the release.
		return Math.Abs(year.Value - candidateYear.Value) switch
		{
			<= 1 => 20,
			2 => 5,
			_ => -30,
		};
	}

	private static int GetRuntimeScore(int? runtime, int? candidateRuntime)
	{
		if (runtime is null || candidateRuntime is null)
		{
			return 0;
		}

		// A short film and a feature film are never the same.
		if (runtime < _minimumFeatureRuntime != candidateRuntime < _minimumFeatureRuntime)
		{
			return -60;
		}

		return (runtime.Value - candidateRuntime.Value) switch
		{
			>= -5 and <= 5 => 25,
			>= -10 and <= 10 => 12,
			// Some cinemas only provide the length of the whole event, so a longer runtime says nothing.
			>= -20 => 0,
			_ => -25,
		};
	}

	/// <summary>
	/// Helps to choose between movies with the same title, but never makes a bad match acceptable.
	/// </summary>
	private static double GetPreference(MovieIdentity movie, MovieCandidate candidate, DateTime today)
	{
		// Cinemaxx provides the original title as well, so a movie that fits to both is the better one.
		var fittingTitles = movie.Titles.Count(t => candidate.Identity.Titles.Any(c => MovieTitleComparer.Compare(t, c) >= TitleMatch.Near));
		var preference = (5.0 * fittingTitles) + Math.Min(15, 8 * Math.Log10(1 + candidate.Popularity));

		// Cinemas rarely show a single short film.
		if (candidate.Identity.Runtime < _minimumFeatureRuntime)
		{
			return preference - 10;
		}

		// Without a year, a new movie is more likely than an old one with the same title.
		if (movie.Year is null && candidate.ReleaseDate > today.AddMonths(-6) && candidate.ReleaseDate < today.AddYears(1))
		{
			preference += 8;
		}
		return preference;
	}
}
