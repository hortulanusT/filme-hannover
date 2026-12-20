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
		var moviesAll = context.Movies.Include(e => e.Cinemas).Include(e => e.ShowTimes).ToList();
		var allCinemas = new CinemaInfo("Alle Kinos", "#ffffff");
		_cinemaInfos.Add(allCinemas);
		WriteCalendarToFile(moviesAll, Path.Combine(path, allCinemas.CalendarFile));

		foreach (var cinema in context.Cinema.OrderBy(e => e.DisplayName).ToList())
		{
			var cinemaInfo = new CinemaInfo(cinema);
			_cinemaInfos.Add(cinemaInfo);

			var movies = context.Movies.Include(e => e.ShowTimes).ThenInclude(e => e.Cinema).Where(e => e.Cinemas.Contains(cinema));
			WriteCalendarToFile(movies, Path.Combine(path, cinemaInfo.CalendarFile), cinema);
		}
	}

	private static void WriteCalendarToFile(IEnumerable<Movie> movies, string path, Cinema? cinema = null)
	{
		var calendar = RenderCalendar(movies, cinema);
		var serializer = new CalendarSerializer();
		var serializedCalendar = serializer.SerializeToString(calendar);
		File.WriteAllText(path, serializedCalendar);
	}

	private static Calendar RenderCalendar(IEnumerable<Movie> movies, Cinema? cinema = null)
	{
		var calendar = new Calendar();
		foreach (var movie in movies)
		{
			foreach (var showTime in movie.ShowTimes.Where(e => cinema is null || e.Cinema.Id == cinema.Id))
			{
				var calendarEvent = new CalendarEvent
				{
					Uid = GetUid(showTime),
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

	/// <summary>
	/// The same showing always gets the same ID, so calendar apps recognize it after an update. It's the same ID as in the
	/// calendar files of the frontend.
	/// </summary>
	private static string GetUid(ShowTime showTime)
	{
		var url = showTime.Url ?? showTime.Cinema.Url;
		return $"{showTime.StartTime.ToUniversalTime():yyyyMMdd'T'HHmmss'Z'}-{Uri.EscapeDataString(url.AbsoluteUri)}@filme-hannover.de";
	}
}
