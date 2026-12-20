using backend.Data;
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
			return existingMovie;
		}
		// If it's not in the database, query TMDb
		movie = await QueryTmdbAsync(movie);

		// If we found a match in TMDb, check again if the movie is in the database
		existingMovie = movie.TmdbId.HasValue ? await FindMovieAsync(movie) : null;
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
		// The movie can only be found again once it's saved. Its first showtime might be expired, so don't wait for that.
		await Context.SaveChangesAsync();
		return movie;
	}

	private async Task<Movie?> FindMovieAsync(Movie movie)
	{
		var query = Context.Movies.Include(m => m.Cinemas).Include(e => e.Aliases).AsQueryable();

		if (movie.TmdbId.HasValue)
		{
			return await query.FirstOrDefaultAsync(m => m.TmdbId == movie.TmdbId);
		}

		return MovieMatcher.FindSame(GetIdentity(movie), await query.ToListAsync(), GetIdentity);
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
				movie.ImdbId = string.IsNullOrWhiteSpace(tmdbMovieDetails.ImdbId) ? null : tmdbMovieDetails.ImdbId;
				movie.OriginalLanguage = GetOriginalLanguage(tmdbMovieDetails);
				movie.DisplayName = MovieTitleHelper.DetermineMovieTitle(MovieTitleComparer.Clean(movie.DisplayName), tmdbMovieDetails, guessHarder);
				movie.PosterUrl = _tmdbPosterBaseUrl + tmdbMovieDetails.PosterPath;
				movie.ReleaseDate = tmdbMovieDetails.ReleaseDate;
				movie.Runtime = DetermineMovieLength(movie, tmdbMovieDetails.Runtime);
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
	/// Returns the language of the original version. The original language on TMDb is sometimes the one of the production
	/// country, e.g. French for "The Fifth Element", which is in English. The spoken languages are more reliable, but their
	/// order doesn't say which one is the main language.
	/// </summary>
	/// <returns>The ISO 639-1 code, or null if it's unclear.</returns>
	private static string? GetOriginalLanguage(TMDbLib.Objects.Movies.Movie tmdbMovieDetails)
	{
		var spokenLanguages = GetSpokenLanguages(tmdbMovieDetails);
		if (spokenLanguages.Count == 0 || spokenLanguages.Contains(tmdbMovieDetails.OriginalLanguage, StringComparer.OrdinalIgnoreCase))
		{
			return tmdbMovieDetails.OriginalLanguage;
		}
		return spokenLanguages.Count == 1 ? spokenLanguages[0] : null;
	}

	/// <returns>The ISO 639-1 codes of the languages spoken in the movie.</returns>
	private static List<string> GetSpokenLanguages(TMDbLib.Objects.Movies.Movie tmdbMovieDetails)
	{
		// "xx" means no language, e.g. for silent movies
		return tmdbMovieDetails.SpokenLanguages?.Select(l => l.Iso_639_1).OfType<string>()
			.Where(code => !string.IsNullOrWhiteSpace(code) && !code.Equals("xx", StringComparison.OrdinalIgnoreCase))
			.ToList() ?? [];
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
			var spokenLanguages = tmdbMovieDetails is null ? [] : GetSpokenLanguages(tmdbMovieDetails);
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
	/// Determines the length of the movie. The runtime from TMDb is preferred, unless it's too different from the one
	/// provided by the cinema.
	/// </summary>
	/// <param name="movie">The movie with the runtime provided by the cinema.</param>
	/// <param name="tmdbRuntime">The runtime from TMDb in minutes. It's zero for movies without a known runtime.</param>
	private static TimeSpan DetermineMovieLength(Movie movie, int? tmdbRuntime)
	{
		if (tmdbRuntime is not > 0)
		{
			return movie.Runtime;
		}

		var runtime = TimeSpan.FromMinutes(tmdbRuntime.Value);
		var isTooDifferent = HasKnownRuntime(movie) && (movie.Runtime - runtime).Duration() >= TimeSpan.FromMinutes(10);
		return isTooDifferent ? movie.Runtime : runtime;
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
