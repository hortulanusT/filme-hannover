using backend.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using TMDbLib.Client;
using TMDbLib.Objects.Exceptions;
using TMDbLib.Objects.Movies;
using TMDbLib.Objects.Search;

namespace backend.Services;

/// <summary>
/// Finds movies on TMDb.
/// </summary>
public sealed class TmdbService(ILogger<TmdbService> logger, IOptions<AppOptions> appOptions) : IDisposable
{
	private const string _searchLanguage = "de-DE";
	private static readonly string[] _titleLanguages = ["de", "en"];

	/// <summary>
	/// The number of hits of every search that are always checked, because the search also considers
	/// alternative titles, which are not part of the search results.
	/// </summary>
	private const int _checkedSearchResults = 3;

	private readonly TMDbClient _client = new(appOptions.Value.TmdbApiKey);
	private readonly Dictionary<int, Movie?> _movies = [];

	/// <summary>
	/// A movie needs many requests, so a single failed one would often lose the match. Skipping it instead could lead to a
	/// wrong match, if it's the request of the right movie. Errors that won't go away, e.g. an invalid key, aren't retried.
	/// </summary>
	private readonly AsyncRetryPolicy _retryPolicy = Policy
		.Handle<TMDbServerException>()
		.Or<TMDbServiceUnavailableException>()
		.Or<RequestLimitExceededException>()
		.Or<HttpRequestException>()
		.Or<TaskCanceledException>()
		.WaitAndRetryAsync(
			2,
			retryAttempt => TimeSpan.FromSeconds(retryAttempt),
			(exception, _) => logger.LogWarning(exception, "Retrying a request to TMDb."));

	/// <summary>
	/// Searches for a movie with different variants of its titles. Returns null if there is no or no clear match.
	/// </summary>
	public async Task<Movie?> FindMovieAsync(MovieIdentity movie)
	{
		// TMDb hides adult movies in the search, but some of them are regular ones, e.g. "Eternity".
		return await FindMovieAsync(movie, includeAdult: false) ?? await FindMovieAsync(movie, includeAdult: true);
	}

	private async Task<Movie?> FindMovieAsync(MovieIdentity movie, bool includeAdult)
	{
		Dictionary<int, MovieCandidate> candidates = [];
		var searchTerms = movie.Titles.SelectMany(MovieTitleComparer.GetSearchTerms).Distinct(StringComparer.OrdinalIgnoreCase);

		var isCertain = false;
		foreach (var searchTerm in searchTerms)
		{
			foreach (var id in await SearchAsync(searchTerm, movie, includeAdult))
			{
				if (!candidates.ContainsKey(id) && await GetMovieAsync(id) is { } details)
				{
					var candidate = GetCandidate(details);
					candidates.Add(id, candidate);
					isCertain = isCertain || MovieMatcher.IsCertain(movie, candidate.Identity);
				}
			}

			if (isCertain)
			{
				break;
			}
		}

		var match = MovieMatcher.FindBest(movie, candidates.Values);
		logger.LogDebug("TMDb match for {Titles}: {Id}", string.Join(" | ", movie.Titles), match?.Id);
		return match is null ? null : await GetMovieAsync(match.Id);
	}

	public async Task<Movie?> GetMovieAsync(int id)
	{
		if (!_movies.TryGetValue(id, out var movie))
		{
			movie = await _retryPolicy.ExecuteAsync(() => _client.GetMovieAsync(id,
												language: _searchLanguage,
												extraMethods: MovieMethods.Videos | MovieMethods.AlternativeTitles | MovieMethods.Translations));
			_movies.Add(id, movie);
		}
		return movie;
	}

	private async Task<IEnumerable<int>> SearchAsync(string searchTerm, MovieIdentity movie, bool includeAdult)
	{
		var results = await SearchAsync(searchTerm, movie, includeAdult, null);
		if (movie.Year.HasValue)
		{
			// Short titles have too many hits, so the right one might be missing without the year. This isn't limited to the
			// primary release, as some cinemas use the year of a festival or of the release in another country.
			results = results.Concat(await SearchAsync(searchTerm, movie, includeAdult, movie.Year));
		}
		return results.Distinct();
	}

	private async Task<IEnumerable<int>> SearchAsync(string searchTerm, MovieIdentity movie, bool includeAdult, int? year)
	{
		var results = (await _retryPolicy.ExecuteAsync(() => _client.SearchMovieAsync(searchTerm, language: _searchLanguage, includeAdult: includeAdult, year: year ?? 0)))?.Results ?? [];
		return results
			.Where((result, index) => index < _checkedSearchResults || HasFittingTitle(movie, result))
			.Select(result => result.Id);
	}

	private static bool HasFittingTitle(MovieIdentity movie, SearchMovie result)
	{
		return movie.Titles.Any(t => MovieTitleComparer.Compare(t, result.Title ?? string.Empty) is not TitleMatch.None
			|| MovieTitleComparer.Compare(t, result.OriginalTitle ?? string.Empty) is not TitleMatch.None);
	}

	private static MovieCandidate GetCandidate(Movie movie)
	{
		var titles = new[] { movie.Title, movie.OriginalTitle }
			.Concat(movie.AlternativeTitles?.Titles?.Select(t => t.Title) ?? [])
			.Concat(movie.Translations?.Translations?.Where(t => _titleLanguages.Contains(t.Iso_639_1)).Select(t => t.Data?.Name) ?? [])
			.OfType<string>()
			.Where(t => !string.IsNullOrWhiteSpace(t))
			.Distinct(StringComparer.OrdinalIgnoreCase);

		return new MovieCandidate(
			movie.Id,
			new MovieIdentity([.. titles], movie.ReleaseDate?.Year, movie.Runtime > 0 ? movie.Runtime : null),
			movie.ReleaseDate,
			movie.Popularity ?? 0,
			movie.Adult);
	}

	public void Dispose() => _client.Dispose();
}
