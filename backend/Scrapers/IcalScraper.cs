using backend.Helpers;
using backend.Models;
using Ical.Net.CalendarComponents;

namespace backend.Scrapers;

public abstract class IcalScraper
{
	/// <summary>
	/// Creates a movie from a calendar event. It has no runtime, because the event can be longer than the movie,
	/// e.g. because of a discussion afterwards. The length of the event is only part of the showtime.
	/// </summary>
	protected static Movie? GetMovieFromCalendarEvent(CalendarEvent calendarEvent)
	{
		var displayName = GetTitle(calendarEvent);
		if (string.IsNullOrWhiteSpace(displayName))
		{
			return null;
		}
		displayName = displayName.Trim();

		return new()
		{
			DisplayName = displayName,
			Url = calendarEvent.Url,
		};
	}

	protected static ShowTime? GetShowTimeFromCalendarEvent(CalendarEvent calendarEvent, Movie movie, Cinema cinema)
	{
		if (calendarEvent.Start is null) return null;
		var startTime = DateTime.SpecifyKind(calendarEvent.Start.Value, DateTimeKind.Local);
		// Some calendar files contain the length instead of the end
		var end = calendarEvent.End ?? (calendarEvent.Duration is { } duration ? calendarEvent.Start.Add(duration) : null);
		DateTime? endTime = end is null ? null : DateTime.SpecifyKind(end.Value, DateTimeKind.Local);
		// The version is only part of the title, e.g. "Vaterland - OmU". The description can't be used, it could be about
		// another version, e.g. "nach dem französischen Original".
		var (dubType, language) = ShowTimeHelper.GetVersion(GetTitle(calendarEvent));

		return new()
		{
			Movie = movie,
			StartTime = startTime,
			EndTime = endTime,
			Url = calendarEvent.Url,
			Cinema = cinema,
			DubType = dubType,
			Language = language,
			Infos = ShowTimeInfoHelper.GetInfos(GetTitle(calendarEvent)),
		};
	}

	private static string? GetTitle(CalendarEvent calendarEvent)
	{
		return string.IsNullOrWhiteSpace(calendarEvent.Summary) ? calendarEvent.Description : calendarEvent.Summary;
	}
}
