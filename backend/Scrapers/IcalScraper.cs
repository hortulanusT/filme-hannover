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
		var displayName = string.IsNullOrWhiteSpace(calendarEvent.Summary) ? calendarEvent.Description : calendarEvent.Summary;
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
		DateTime? endTime;
		if (calendarEvent.End?.Value == null || calendarEvent.End.Value <= calendarEvent.Start.Value)
		{
			endTime = calendarEvent.Start.AsUtc + movie.Runtime;
		}
		else
		{
			endTime = DateTime.SpecifyKind(calendarEvent.End.Value, DateTimeKind.Local);
		}
		var startTime = DateTime.SpecifyKind(calendarEvent.Start.Value, DateTimeKind.Local);

		return new()
		{
			Movie = movie,
			StartTime = startTime.ToLocalTime(),
			EndTime = endTime?.ToLocalTime(),
			Url = calendarEvent.Url,
			Cinema = cinema,
		};
	}
}
