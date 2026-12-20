using backend.Helpers;
using backend.Models;
using backend.Services;
using Ical.Net.CalendarComponents;
using Microsoft.Extensions.Logging;
using System.Text;

namespace backend.Scrapers;

public class SprengelScraper : IcalScraper, IScraper
{
	private readonly Cinema _cinema = new()
	{
		DisplayName = "Kino im Sprengel",
		Url = new("https://www.kino-im-sprengel.de/"),
		ShopUrl = new("https://www.kino-im-sprengel.de/kontakt.php"),
		Color = "#42d4f4",
		IconClass = "plus",
	};

	public bool ReliableMetadata => false;
	private readonly Uri _dataUrl = new("https://www.kino-im-sprengel.de/eventLoader.php");
	private readonly Uri _baseUri = new("https://www.kino-im-sprengel.de/");
	private readonly CinemaService _cinemaService;
	private readonly ShowTimeService _showTimeService;
	private readonly MovieService _movieService;
	private readonly ILogger<SprengelScraper> _logger;
	private const string _eventSelector = "//div[@class='veranstaltung']";
	private const string _icalLinkSelector = ".//a[contains(@href, 'merke')]";
	private const string _movieDetailsSelector = ".//dt/text()[contains(., 'Min.')]";
	private const string _postData = "t%5Badvice%5D=daterange&t%5Brange%5D=";
	private const int _maximumMonths = 12;
	private const int _maximumEmptyMonths = 3;

	public SprengelScraper(ILogger<SprengelScraper> logger, MovieService movieService, CinemaService cinemaService, ShowTimeService showTimeService)
	{
		_cinemaService = cinemaService;
		_cinema = _cinemaService.Create(_cinema);
		_showTimeService = showTimeService;
		_movieService = movieService;
		_logger = logger;
	}

	public async Task ScrapeAsync()
	{
		// The website only shows a single month, so the next ones are read until there are several without events in a row.
		// A single month can be empty, e.g. during a break or if all of its events are over.
		var emptyMonths = 0;
		for (var i = 0; i < _maximumMonths && emptyMonths < _maximumEmptyMonths; i++)
		{
			var events = await GetEventsAsync(DateTime.Today.AddMonths(i));
			emptyMonths = events.Count == 0 ? emptyMonths + 1 : 0;
			await ProcessEventsAsync(events);
		}
	}

	private async Task ProcessEventsAsync(List<(Uri ICalUri, string[] Details)> events)
	{
		foreach (var (icalUri, details) in events)
		{
			var calendar = await HttpHelper.GetCalendarAsync(icalUri).LogErrorAsync(_logger);
			if (calendar is null) continue;

			foreach (var calendarEvent in calendar.Events)
			{
				var movie = await ProcessMovieAsync(calendarEvent, details);
				if (movie is null) continue;
				await ProcessShowTimeAsync(calendarEvent, movie, details);
			}
		}
	}

	private async Task ProcessShowTimeAsync(CalendarEvent calendarEvent, Movie movie, string[] details)
	{
		var showTime = GetShowTimeFromCalendarEvent(calendarEvent, movie, _cinema);
		if (showTime is null) return;
		// The Sprengel only names the version of some showings, e.g. not "OmU" for a Bulgarian movie
		(showTime.DubType, showTime.Language) = ShowTimeHelper.GetVersionOrUnknown([calendarEvent.Summary, .. details]);
		await _showTimeService.CreateAsync(showTime);
	}

	private async Task<Movie?> ProcessMovieAsync(CalendarEvent calendarEvent, string[] details)
	{
		var movie = GetMovieFromCalendarEvent(calendarEvent);
		if (movie is null) return null;

		// An event can consist of several movies. Year and runtime of a single one don't fit in this case.
		if (details.Length == 1)
		{
			movie.Runtime = MovieHelper.GetRuntime(details[0]);
			movie.SetReleaseDateFromYear(MovieHelper.GetYear(details[0]));
		}

		movie = await _movieService.CreateAsync(movie);
		await _cinemaService.AddMovieToCinemaAsync(movie, _cinema);
		return movie;
	}

	/// <summary>
	/// Gets the links to the calendar files of all upcoming events of a month and the details of their movies.
	/// </summary>
	private async Task<List<(Uri ICalUri, string[] Details)>> GetEventsAsync(DateTime month)
	{
		var content = new StringContent($"{_postData}{month:yyyyMM}", Encoding.UTF8, "application/x-www-form-urlencoded");
		var doc = await HttpHelper.GetHtmlDocumentAsync(_dataUrl, content);

		var eventNodes = doc.DocumentNode.SelectNodes(_eventSelector);
		if (eventNodes is null) return [];
		var result = new List<(Uri, string[])>();
		foreach (var eventNode in eventNodes)
		{
			var icalLink = eventNode.SelectSingleNode(_icalLinkSelector)?.GetAttributeValue("href", "");
			if (string.IsNullOrEmpty(icalLink)) continue;

			var details = eventNode.SelectNodes(_movieDetailsSelector)?.Select(e => e.InnerText.Trim()).ToArray();
			result.Add((new Uri(_baseUri, icalLink), details ?? []));
		}

		return result;
	}
}
