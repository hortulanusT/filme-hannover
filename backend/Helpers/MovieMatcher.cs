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
public sealed record MovieCandidate(int Id, MovieIdentity Identity, DateTime? ReleaseDate, double Popularity, bool IsAdult);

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
	/// Adult movies often use the titles of well-known movies, so the title alone isn't enough. Year or runtime have to fit as well.
	/// </summary>
	private const int _acceptedAdultScore = 70;

	/// <summary>
	/// From this score on, title and either year or runtime fit, so there is no need to search any further.
	/// </summary>
	private const int _certainScore = 75;

	/// <summary>
	/// Selects the best fitting candidate. Null if there is none or if it's unclear.
	/// </summary>
	public static MovieCandidate? FindBest(MovieIdentity movie, IEnumerable<MovieCandidate> candidates)
	{
		return candidates
			.Select(candidate => (candidate, score: GetTmdbScore(movie, candidate.Identity)))
			.Where(e => e.score >= (e.candidate.IsAdult ? _acceptedAdultScore : _acceptedScore))
			.OrderByDescending(e => e.score + GetPreference(movie, e.candidate))
			.FirstOrDefault().candidate;
	}

	/// <summary>
	/// Selects the movie of another cinema that is the same one. Null if there is none.
	/// </summary>
	public static T? FindSame<T>(MovieIdentity movie, IEnumerable<T> movies, Func<T, MovieIdentity> getIdentity) where T : class
	{
		return movies
			.Select(other => (other, score: GetCinemaScore(movie, getIdentity(other))))
			.Where(e => e.score >= _acceptedScore)
			.OrderByDescending(e => e.score)
			.FirstOrDefault().other;
	}

	public static bool IsCertain(MovieIdentity movie, MovieIdentity candidate) => GetTmdbScore(movie, candidate) >= _certainScore;

	/// <summary>
	/// Compares a movie of a cinema with one from TMDb.
	/// </summary>
	private static int GetTmdbScore(MovieIdentity movie, MovieIdentity candidate)
	{
		// TMDb has entries without any data. If there is something to compare, a missing value is suspicious.
		var isEmpty = candidate.Year is null && candidate.Runtime is null && (movie.Year ?? movie.Runtime) is not null;

		// A longer runtime alone says nothing, but with another year it's most likely a different movie with the same title.
		var isOtherMovie = movie.Year - candidate.Year is < -1 or > 1 && movie.Runtime - candidate.Runtime > 20;
		return isEmpty || isOtherMovie ? 0 : GetScore(GetTitleMatch(movie, candidate), GetYearScore(movie.Year, candidate.Year), GetRuntimeScore(movie.Runtime, candidate.Runtime));
	}

	/// <summary>
	/// Compares the movies of two cinemas. The result doesn't depend on their order.
	/// </summary>
	private static int GetCinemaScore(MovieIdentity first, MovieIdentity second)
	{
		var titleMatch = GetTitleMatch(first, second);
		var yearScore = GetYearScore(first.Year, second.Year);
		// Each of the cinemas could provide the length of the whole event.
		var runtimeScore = Math.Max(GetRuntimeScore(first.Runtime, second.Runtime), GetRuntimeScore(second.Runtime, first.Runtime));

		return titleMatch switch
		{
			< TitleMatch.Typo => 0,
			// A different letter is only a typo if something else fits. TMDb can still find out that it's the same movie.
			TitleMatch.Typo when yearScore <= 0 && runtimeScore <= 0 => 0,
			_ => GetScore(titleMatch, yearScore, runtimeScore),
		};
	}

	private static TitleMatch GetTitleMatch(MovieIdentity movie, MovieIdentity candidate)
	{
		if (movie.Titles.Any(t => MovieTitleComparer.IsCombinationOf(t, candidate.Titles))
			|| candidate.Titles.Any(t => MovieTitleComparer.IsCombinationOf(t, movie.Titles)))
		{
			return TitleMatch.Exact;
		}

		return movie.Titles
			.SelectMany(_ => candidate.Titles, MovieTitleComparer.Compare)
			.DefaultIfEmpty(TitleMatch.None)
			.Max();
	}

	private static int GetScore(TitleMatch titleMatch, int yearScore, int runtimeScore)
	{
		var titleScore = titleMatch switch
		{
			TitleMatch.Exact => 60,
			TitleMatch.Near or TitleMatch.Typo => 50,
			TitleMatch.Partial => 25,
			TitleMatch.Word => 10,
			_ => 0,
		};

		return titleScore == 0 ? 0 : titleScore + yearScore + runtimeScore;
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

		// A short film and a feature film are never the same. Close to the limit, the runtimes have to be different as well,
		// e.g. 42 minutes in the cinema and 39 on TMDb are the same movie.
		var difference = runtime.Value - candidateRuntime.Value;
		if (Math.Abs(difference) > 5 && runtime < Constants.MinimumFeatureRuntime != candidateRuntime < Constants.MinimumFeatureRuntime)
		{
			return -60;
		}

		return difference switch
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
	private static double GetPreference(MovieIdentity movie, MovieCandidate candidate)
	{
		// Cinemaxx provides the original title as well, so a movie that fits to both is the better one.
		var fittingTitles = movie.Titles.Count(t => candidate.Identity.Titles.Any(c => MovieTitleComparer.Compare(t, c) >= TitleMatch.Typo));
		var preference = (5.0 * fittingTitles) + Math.Min(15, 8 * Math.Log10(1 + candidate.Popularity));

		// Cinemas rarely show a single short film.
		if (candidate.Identity.Runtime < Constants.MinimumFeatureRuntime)
		{
			return preference - 10;
		}

		// Without a year, a new movie is more likely than an old one with the same title.
		if (movie.Year is null && candidate.ReleaseDate > DateTime.Today.AddMonths(-6) && candidate.ReleaseDate < DateTime.Today.AddYears(1))
		{
			preference += 8;
		}
		return preference;
	}
}
