using backend.Data;
using backend.Models;
using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Serialization;
using Microsoft.EntityFrameworkCore;

namespace backend.Renderer.CalendarRenderer;

public class CalendarRenderer(DatabaseContext context) : IRenderer
{
	private readonly List<CinemaInfo> _cinemaInfos = [];

	public void Render(string path)
	{
		var showTimes = context.ShowTime.Include(e => e.Movie).Include(e => e.Cinema).ToList();
		var allCinemas = new CinemaInfo("Alle Kinos", "#ffffff");
		_cinemaInfos.Add(allCinemas);
		WriteCalendarToFile(showTimes, Path.Combine(path, allCinemas.CalendarFile));

		foreach (var cinema in context.Cinema.OrderBy(e => e.DisplayName).ToList())
		{
			var cinemaInfo = new CinemaInfo(cinema);
			_cinemaInfos.Add(cinemaInfo);
			WriteCalendarToFile(showTimes.Where(e => e.Cinema.Id == cinema.Id), Path.Combine(path, cinemaInfo.CalendarFile));
		}
	}

	private static void WriteCalendarToFile(IEnumerable<ShowTime> showTimes, string path)
	{
		var calendar = RenderCalendar(showTimes);
		var serializer = new CalendarSerializer();
		var serializedCalendar = serializer.SerializeToString(calendar);
		File.WriteAllText(path, serializedCalendar);
	}

	private static Calendar RenderCalendar(IEnumerable<ShowTime> showTimes)
	{
		var calendar = new Calendar();
		foreach (var showTime in showTimes)
		{
			var calendarEvent = new CalendarEvent
			{
				Uid = showTime.GetCalendarId(),
				Start = new CalDateTime(showTime.StartTime, "Europe/Berlin"),
				End = new CalDateTime(showTime.GetEndTime(), "Europe/Berlin"),
				Summary = GetSummary(showTime),
				Location = showTime.Cinema.DisplayName,
				Organizer = new Organizer() { CommonName = showTime.Cinema.DisplayName, Value = showTime.Cinema.Url },
			};
			if (showTime.Url is not null)
			{
				calendarEvent.Url = showTime.Url;
			}
			calendar.Events.Add(calendarEvent);
		}
		return calendar;
	}

	/// <summary>
	/// Returns the title with the infos, e.g. "Title (OmU, Englisch, Seniorenkino)". It's the same text as in the calendar files of the frontend.
	/// </summary>
	private static string GetSummary(ShowTime showTime)
	{
		var infos = string.Join(", ", showTime.GetInfos().Select(i => i.Text));
		return infos.Length > 0 ? $"{showTime.Movie.DisplayName} ({infos})" : showTime.Movie.DisplayName;
	}

}
