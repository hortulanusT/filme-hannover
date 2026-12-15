using backend.Data;
using backend.Helpers;
using backend.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace backend.Services;

public sealed class ShowTimeService(DatabaseContext context, ILogger<ShowTimeService> logger, MovieService movieService) : DataServiceBase<ShowTime>(context, logger)
{
	public override async Task<ShowTime> CreateAsync(ShowTime showTime)
	{
		// Check if the showtime has already expired (more than an hour ago).
		// Returning the original showTime is intentional to avoid adding outdated entries to the database.
		if (showTime.StartTime < DateTime.Now.AddHours(-1))
		{
			logger.LogWarning("Attempted to process an expired ShowTime for '{Movie}' at {Time}. Returning the original entry.", showTime.Movie.DisplayName, showTime.StartTime);
			return showTime;
		}

		AddOriginalLanguage(showTime);
		await RemoveWrongOriginalVersionAsync(showTime);

		// Check if the showtime is already in the database. Ids, Cinema and Time are not enough to uniquely identify a showtime.
		var existingShowTime = await Context.ShowTime.FirstOrDefaultAsync(s => s.StartTime == showTime.StartTime
																  && s.Movie == showTime.Movie
																  && s.Cinema == showTime.Cinema
																  && s.DubType == showTime.DubType
																  && s.Language == showTime.Language);

		if (existingShowTime is null)
		{
			logger.LogDebug("Adding ShowTime for '{Movie}' at {Time} at '{Cinema}'", showTime.Movie.DisplayName, showTime.StartTime, showTime.Cinema);
			await Context.ShowTime.AddAsync(showTime);
			await Context.SaveChangesAsync();
		}
		else
		{
			showTime = existingShowTime;
		}

		return showTime;
	}

	/// <summary>
	/// Cinemas often only write "OV" or "OmU" without a language. It's the original language of the movie in this case.
	/// A language provided by the cinema is never replaced, as there are showings in other languages as well. German is
	/// the default of the scrapers, so it counts as not provided.
	/// </summary>
	private static void AddOriginalLanguage(ShowTime showTime)
	{
		if (showTime.DubType is ShowTimeDubType.Regular
			|| showTime.Language is not (ShowTimeLanguage.Unknown or ShowTimeLanguage.German)
			|| string.IsNullOrWhiteSpace(showTime.Movie.OriginalLanguage))
		{
			return;
		}

		var language = ShowTimeHelper.GetLanguageFromCode(showTime.Movie.OriginalLanguage);
		if (language is not ShowTimeLanguage.Other)
		{
			showTime.Language = language;
		}
	}

	/// <summary>
	/// Some cinemas list every showing in a foreign language as OV, even if the movie is dubbed, e.g. "Ice Age" in Ukrainian.
	/// German is skipped, because it's the default of the scrapers.
	/// </summary>
	private async Task RemoveWrongOriginalVersionAsync(ShowTime showTime)
	{
		if (showTime.DubType is ShowTimeDubType.OriginalVersion
			&& showTime.Language is not (ShowTimeLanguage.German or ShowTimeLanguage.Unknown or ShowTimeLanguage.Other)
			&& await movieService.IsDubbedAsync(showTime.Movie, showTime.Language))
		{
			showTime.DubType = ShowTimeDubType.Regular;
		}
	}

	public async Task<ShowTime?> FindSimilarShowTime(Cinema cinema, DateTime startTime, string movieTitle, TimeSpan tolerance)
	{
		var query = Context.ShowTime.Include(s => s.Movie).Include(s => s.Cinema).AsQueryable();

		var lowerBound = startTime - tolerance;
		var upperBound = startTime + tolerance;

		ShowTime? result = await query.FirstOrDefaultAsync(s => s.Cinema == cinema
			&& s.StartTime >= lowerBound
			&& s.StartTime <= upperBound
			&& (s.Movie.DisplayName.Equals(movieTitle)
				|| s.Movie.Aliases.Any(a => a.Value.Equals(movieTitle))
				|| s.Movie.DisplayName.Contains(movieTitle)
				|| s.Movie.Aliases.Any(a => movieTitle.Contains(a.Value))
				));

		if (result is not null)
		{
			logger.LogDebug("Found similar ShowTime for {Movie} at {Time} at {Cinema}", result.Movie, result.StartTime, result.Cinema);
		}

		return result;
	}
}
