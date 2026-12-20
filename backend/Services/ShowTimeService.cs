using backend.Data;
using backend.Helpers;
using backend.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace backend.Services;

public sealed class ShowTimeService(DatabaseContext context, ILogger<ShowTimeService> logger, MovieService movieService) : DataServiceBase<ShowTime>(context, logger)
{
	private static readonly TimeSpan _minimumDuration = TimeSpan.FromMinutes(30);
	private static readonly TimeSpan _maximumDuration = TimeSpan.FromHours(12);

	public override async Task<ShowTime> CreateAsync(ShowTime showTime)
	{
		// Check if the showtime has already expired (more than an hour ago).
		// Returning the original showTime is intentional to avoid adding outdated entries to the database.
		if (showTime.StartTime < DateTime.Now.AddHours(-1))
		{
			logger.LogWarning("Attempted to process an expired ShowTime for '{Movie}' at {Time}. Returning the original entry.", showTime.Movie.DisplayName, showTime.StartTime);
			return showTime;
		}

		CorrectEndTime(showTime);
		AddOriginalLanguage(showTime);
		await SeparateOriginalAndDubbedVersionAsync(showTime);
		AddOriginalLanguageToMovie(showTime);

		// Check if the showtime is already in the database. Ids, Cinema and Time are not enough to uniquely identify a showtime.
		var similarShowTimes = await Context.ShowTime.Where(s => s.StartTime == showTime.StartTime
																  && s.Movie == showTime.Movie
																  && s.Cinema == showTime.Cinema
																  && s.DubType == showTime.DubType
																  && s.Language == showTime.Language).ToListAsync();
		// All sneak previews are the same movie, so there can be several of them at the same time.
		var existingShowTime = similarShowTimes.Find(s => GetSneakType(s) == GetSneakType(showTime));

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

	private static string? GetSneakType(ShowTime showTime) => showTime.Infos.Find(i => i.Kind is ShowTimeInfoKind.Sneak)?.Text;

	/// <summary>
	/// Some cinemas use placeholders like 20 minutes or the wrong day, if the showing ends after midnight. The day can be
	/// corrected, a placeholder is removed.
	/// </summary>
	private static void CorrectEndTime(ShowTime showTime)
	{
		if (!showTime.EndTime.HasValue)
		{
			return;
		}

		var startTime = showTime.StartTime.ToUniversalTime();
		var duration = showTime.EndTime.Value.ToUniversalTime() - startTime;
		if (duration < TimeSpan.Zero)
		{
			duration += TimeSpan.FromDays(1);
		}

		var isPlausible = duration >= _minimumDuration && duration <= _maximumDuration;
		showTime.EndTime = isPlausible ? (startTime + duration).ToLocalTime() : null;
	}

	/// <summary>
	/// Cinemas often only write "OV" or "OmU" without a language. It's the original language of the movie in this case.
	/// A language provided by the cinema is never replaced, as there are showings in other languages as well.
	/// </summary>
	private static void AddOriginalLanguage(ShowTime showTime)
	{
		if (showTime.DubType is ShowTimeDubType.Regular
			|| showTime.Language is not ShowTimeLanguage.Unknown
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
	/// TMDb doesn't always tell which language is the original one, e.g. "The Fifth Element" is French on TMDb, but it's
	/// spoken in English, Swedish and German. The original version at the cinema tells it in this case, as the language of
	/// the cinema always wins.
	/// </summary>
	private static void AddOriginalLanguageToMovie(ShowTime showTime)
	{
		if (showTime.DubType is ShowTimeDubType.Regular
			|| showTime.Movie.TmdbId is null
			|| !string.IsNullOrWhiteSpace(showTime.Movie.OriginalLanguage))
		{
			return;
		}

		showTime.Movie.OriginalLanguage = ShowTimeHelper.GetLanguageCode(showTime.Language);
	}

	/// <summary>
	/// Decides if a showing without subtitles is the original version or dubbed. The cinemas don't always tell them apart,
	/// some list every showing in a foreign language as OV and others none. Movies are usually only dubbed in German, so
	/// other languages are the original version, unless TMDb knows better, e.g. for "Ice Age" in Ukrainian.
	/// </summary>
	private async Task SeparateOriginalAndDubbedVersionAsync(ShowTime showTime)
	{
		if (showTime.DubType is not (ShowTimeDubType.Regular or ShowTimeDubType.OriginalVersion)
			|| showTime.Language is ShowTimeLanguage.Unknown
			|| showTime is { DubType: ShowTimeDubType.Regular, Language: ShowTimeLanguage.German })
		{
			return;
		}

		var isDubbed = showTime.Language is not ShowTimeLanguage.Other
			&& await movieService.IsDubbedAsync(showTime.Movie, showTime.Language);
		showTime.DubType = isDubbed ? ShowTimeDubType.Regular : ShowTimeDubType.OriginalVersion;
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
