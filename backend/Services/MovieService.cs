using backend.Data;
using backend.Extensions;
using backend.Helpers;
using backend.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;

namespace backend.Services;

public sealed partial class MovieService(DatabaseContext context, ILogger<MovieService> logger, TmdbService tmdbService) : DataServiceBase<Movie>(context, logger)
{
	private static readonly Uri _tmdbPosterBaseUrl = new("https://image.tmdb.org/t/p/w500");
	private static readonly Uri _youtubeVideoBaseUrl = new("https://www.youtube.com/watch?v=");
	private const string _tmdbVideoTypeConst = "Trailer";
	private const string _tmdbVideoPlatformConst = "YouTube";
	/// <summary>
	/// Everything below this runtime in minutes is a short film.
	/// </summary>
	private const int _minimumFeatureRuntime = 40;

	public override async Task<Movie> CreateAsync(Movie movie)
	{
		movie.DisplayName = movie.DisplayName.Trim();
		movie.DisplayName = ReplaceLineBreakRegex().Replace(movie.DisplayName, " ");
		movie.DisplayName = DuplicateSpaceRegex().Replace(movie.DisplayName, " ");
		// Check if the movie is already in the database
		var existingMovie = await FindMovieAsync(movie);
		if (existingMovie is not null)
		{
			AddMissingData(existingMovie, movie);
			await AddOriginalLanguageAsync(existingMovie);
			return existingMovie;
		}
		// If it's not in the database, query TMDb
		movie = await QueryTmdbAsync(movie);

		// If we found a match in TMDb, check again if the movie is in the database
		existingMovie = await FindMovieAsync(movie);
		if (existingMovie is not null)
		{
			AddMissingData(existingMovie, movie);
			return existingMovie;
		}

		// Only fall back to the average runtime after querying TMDb, so that an unknown runtime
		// can be replaced by the one from TMDb. An unknown runtime must never be stored.
		if (!HasKnownRuntime(movie))
		{
			movie.Runtime = Constants.AverageMovieRuntime;
		}

		// If the movie is still not in the database, create it
		await AddMovieAsync(movie);
		return movie;
	}

	/// <summary>
	/// Adds data to a stored movie that the previous cinemas didn't provide.
	/// </summary>
	private static void AddMissingData(Movie existingMovie, Movie movie)
	{
		if (existingMovie.Rating is MovieRating.Unknown)
		{
			existingMovie.Rating = movie.Rating;
		}
		if (!HasKnownRuntime(existingMovie) && HasKnownRuntime(movie))
		{
			existingMovie.Runtime = movie.Runtime;
		}
		existingMovie.OriginalLanguage ??= movie.OriginalLanguage;
	}

	public async Task<Movie> CreateAsync(string displayName)
	{
		if (string.IsNullOrWhiteSpace(displayName))
		{
			throw new ArgumentException("Display name cannot be null or empty.", nameof(displayName));
		}

		var movie = new Movie
		{
			DisplayName = displayName,
		};
		return await CreateAsync(movie);
	}

	private async Task<Movie> AddMovieAsync(Movie movie)
	{
		logger.LogInformation("Creating movie {Title}", movie.DisplayName);
		await Context.Movies.AddAsync(movie);
		return movie;
	}

	private async Task<Movie?> FindMovieAsync(Movie movie)
	{
		var query = Context.Movies.Include(m => m.Cinemas).Include(e => e.Aliases).AsQueryable();

		if (movie.TmdbId.HasValue)
		{
			return await query.FirstOrDefaultAsync(m => m.TmdbId == movie.TmdbId);
		}

		var identity = GetIdentity(movie);
		var movies = await query.ToListAsync();
		return movies.Find(m => MovieMatcher.IsSameMovie(identity, GetIdentity(m)));
	}

	/// <summary>
	/// Collects everything that helps to identify a movie.
	/// </summary>
	private static MovieIdentity GetIdentity(Movie movie)
	{
		var titles = movie.Aliases.Select(a => a.Value).Append(movie.DisplayName);
		return new MovieIdentity(
			[.. titles.SelectMany(t => new[] { MovieTitleComparer.Clean(t), t.Trim() }).Distinct(StringComparer.OrdinalIgnoreCase)],
			movie.ReleaseDate?.Year ?? movie.Aliases.Select(a => MovieTitleComparer.GetYear(a.Value)).FirstOrDefault(y => y.HasValue),
			HasKnownRuntime(movie) ? (int)movie.Runtime.TotalMinutes : null);
	}

	private async Task<Movie> QueryTmdbAsync(Movie movie, bool guessHarder = true)
	{
		try
		{
			// Operas, sneak previews etc. are not on TMDb, but there are movies with the same title.
			if (movie.Aliases.Any(a => MovieTitleComparer.IsEvent(a.Value)))
			{
				return movie;
			}

			var tmdbMovieDetails = await tmdbService.FindMovieAsync(GetIdentity(movie));
			if (tmdbMovieDetails is not null)
			{
				movie.TmdbId = tmdbMovieDetails.Id;
				movie.OriginalLanguage = tmdbMovieDetails.OriginalLanguage;
				movie.DisplayName = MovieTitleHelper.DetermineMovieTitle(MovieTitleComparer.Clean(movie.DisplayName), tmdbMovieDetails, guessHarder);
				movie.PosterUrl = _tmdbPosterBaseUrl + tmdbMovieDetails.PosterPath;
				movie.ReleaseDate = tmdbMovieDetails.ReleaseDate;
				movie.Runtime = DetermineMovieLength(originalRuntime: movie.Runtime, tmdbRuntime: tmdbMovieDetails.Runtime);
				movie.TrailerUrl = SelectTrailer(tmdbMovieDetails);
			}
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Error querying TMDb for movie {Movie}", movie);
		}
		return movie;
	}

	/// <summary>
	/// Adds the original language to movies that were stored before it was part of the database.
	/// </summary>
	public async Task AddOriginalLanguageAsync(Movie movie)
	{
		if (movie.OriginalLanguage is not null || !movie.TmdbId.HasValue)
		{
			return;
		}

		try
		{
			var tmdbMovieDetails = await tmdbService.GetMovieAsync(movie.TmdbId.Value);
			movie.OriginalLanguage = tmdbMovieDetails?.OriginalLanguage;
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Error querying TMDb for the original language of movie {Movie}", movie);
		}
	}

	/// <summary>
	/// Checks if a movie is dubbed in the given language, i.e. it's neither the original language nor one of the languages
	/// spoken in the movie. Both have to be checked, e.g. the original language of "The Fifth Element" is French on TMDb,
	/// but the movie is in English.
	/// </summary>
	/// <returns>True if the movie is dubbed, false if it isn't or if TMDb doesn't have enough information.</returns>
	public async Task<bool> IsDubbedAsync(Movie movie, ShowTimeLanguage language)
	{
		if (!movie.TmdbId.HasValue)
		{
			return false;
		}

		try
		{
			var tmdbMovieDetails = await tmdbService.GetMovieAsync(movie.TmdbId.Value);
			var spokenLanguages = tmdbMovieDetails?.SpokenLanguages?.Select(l => l.Iso_639_1).OfType<string>().ToList() ?? [];
			return spokenLanguages.Count > 0
				&& spokenLanguages.Append(tmdbMovieDetails!.OriginalLanguage ?? string.Empty)
					.All(code => ShowTimeHelper.GetLanguageFromCode(code) != language);
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Error querying TMDb for the spoken languages of movie {Movie}", movie);
			return false;
		}
	}

	/// <summary>
	/// Checks if the runtime of a movie is an actual value. Zero means "unknown" and
	/// the average runtime is only a placeholder for movies without a known runtime.
	/// </summary>
	private static bool HasKnownRuntime(Movie movie)
	{
		return movie.Runtime > TimeSpan.Zero && movie.Runtime != Constants.AverageMovieRuntime;
	}

	/// <summary>
	/// Determines the length of the movie.
	/// </summary>
	/// <param name="originalRuntime">The original runtime.</param>
	/// <param name="tmdbRuntime">The TMDB runtime.</param>
	/// <returns></returns>
	private static TimeSpan DetermineMovieLength(TimeSpan? originalRuntime, int? tmdbRuntime)
	{
		// The average runtime is the placeholder of the scrapers, if there is no runtime
		// on the website, so prefer the TMDb runtime. Short films are most likely a wrong
		// match, e.g. for sneak previews, so keep the placeholder for them.
		if (originalRuntime == Constants.AverageMovieRuntime && tmdbRuntime >= _minimumFeatureRuntime)
		{
			originalRuntime = null;
		}

		// A runtime of zero means "unknown", e.g. because the website does not
		// provide the actual end time of a screening.
		if (originalRuntime <= TimeSpan.Zero)
		{
			originalRuntime = null;
		}

		// TMDb reports a runtime of zero for movies without a known runtime.
		if (tmdbRuntime <= 0)
		{
			tmdbRuntime = null;
		}

		// If both runtimes are available, we check if they are similar and use the tmdb runtime if they are.
		if (originalRuntime.HasValue && tmdbRuntime.HasValue)
		{
			var difference = Math.Abs(originalRuntime.Value.TotalMinutes - tmdbRuntime.Value);
			if (difference < 10)
			{
				return TimeSpan.FromMinutes(tmdbRuntime.Value);
			}
			else
			{
				return originalRuntime.Value;
			}
		}

		// If we have runtime information from the TMDb but no original runtime, we use that.
		if (originalRuntime == null && tmdbRuntime.HasValue)
		{
			return TimeSpan.FromMinutes(tmdbRuntime.Value);
		}

		// If we have runtime information from the original source, we use that.
		if (originalRuntime.HasValue)
		{
			return originalRuntime.Value;
		}

		// Otherwise we use a default runtime.
		return Constants.AverageMovieRuntime;
	}

	private static Uri? SelectTrailer(TMDbLib.Objects.Movies.Movie tmdbResult)
	{
		var trailer = tmdbResult.Videos.Results.Find(v => v.Type.Equals(_tmdbVideoTypeConst, StringComparison.OrdinalIgnoreCase) && v.Site.Equals(_tmdbVideoPlatformConst, StringComparison.OrdinalIgnoreCase));

		if (trailer is not null)
		{
			return new Uri(_youtubeVideoBaseUrl, trailer.Key);
		}
		return null;
	}

	[GeneratedRegex(@"\s+")]
	private static partial Regex DuplicateSpaceRegex();

	[GeneratedRegex(@"\r\n?|\n")]
	private static partial Regex ReplaceLineBreakRegex();
}
