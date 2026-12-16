using backend.Helpers;
using backend.Models;
using backend.Services;
using HtmlAgilityPack;
using Newtonsoft.Json;
using System.Globalization;
using System.Text.RegularExpressions;

namespace backend.Scrapers.Koki;

public partial class KoKiHannoverDeScraper(MovieService movieService, ShowTimeService showTimeService, CinemaService cinemaService, Cinema cinema)
{
	private const string _eventDetailElementsSelector = ".//span[contains(@class, 'react-ical')]";

	private const string _eventElementSelector = "//div[contains(@class, 'interesting-single__content')]";

	private const string _readMoreSelector = ".//a[contains(@class, 'content__read-more')]";

	private const string _moreButtonSelector = "//button[contains(@class, 'more-items')]";

	private const string _eventPageDateSelector = ".//span[contains(@class, 'react-ical')]/../preceding-sibling::p[1]";

	private const string _eventPageTitleSelector = "//h1";

	private const string _eventPageDetailSelector = "//div[contains(@class, 'event-detail__content')]//p[contains(., 'Min.') or contains(., 'Minuten') or contains(., 'FSK') or contains(., 'OmU') or contains(., 'OmeU') or contains(., 'OmenglU') or contains(., 'OV') or contains(., 'Untertitel')]";

	private readonly Uri _baseUrl = new("https://www.hannover.de/");
	private readonly string _dataUrlString = "https://www.hannover.de/Kommunales-Kino/api/v1/view/{0}/0/100/line?identifiers=event";
	private readonly string _jsonApiUrlString = "https://www.hannover.de/api/v1/jsonld/{0}";
	private readonly string _shopLink = "https://www.hannover.de/Kommunales-Kino/Programm";

	private readonly Regex _titleRegex = TitleRegex();
	private readonly Regex _viewIdRegex = ViewIdRegex();

	public async Task ScrapeAsync()
	{
		var eventHtml = await GetEventElementsAsync()
			?? throw new InvalidOperationException("Could not load the list of events from hannover.de");

		var eventElements = eventHtml.DocumentNode.SelectNodes(_eventElementSelector);
		if (eventElements is null)
		{
			return;
		}

		foreach (var eventElement in eventElements)
		{
			var readMoreElement = eventElement?.SelectSingleNode(_readMoreSelector);
			if (eventElement is null || readMoreElement is null)
			{
				continue;
			}

			var readMoreHref = readMoreElement.GetAttributeValue("href", "");
			var eventPage = await HttpHelper.GetHtmlDocumentAsync(new Uri(_baseUrl, readMoreHref));

			// The event location id is only available on the event page, not in the list view.
			var eventDetailElement = eventPage.DocumentNode.SelectSingleNode(_eventDetailElementsSelector);
			if (eventDetailElement is null)
			{
				continue;
			}

			var eventLocationId = eventDetailElement.GetAttributeValue("data-location-id", "");
			var eventJson = await GetEventJsonAsync(eventLocationId);

			// Events that are not accessible through the JSON API fall back to
			// the date and title listed on the event page itself.
			eventJson ??= GetEventJsonFromEventPage(eventPage);
			if (eventJson is null)
			{
				continue;
			}

			// We first try to process the movie and the showtime without creating them in the database.
			// This is necessary to check if the movie and showtime already exist in the database,
			// because we have multiple scrapers for the same cinema and their data varies.
			var movieTitle = GetMovieTitle(eventJson);

			var existingShowTime = await showTimeService.FindSimilarShowTime(cinema, eventJson.StartDate, movieTitle, TimeSpan.FromMinutes(5));
			if (existingShowTime is not null)
			{
				await movieService.AddOriginalLanguageAsync(existingShowTime.Movie);
				continue;
			}

			var details = GetDetailString(eventPage);
			var (dubType, language, rating) = GetShowTimeDetails(details);
			var movie = await ProcessMovie(eventJson, details, rating);
			await ProcessShowTime(eventJson, movie, readMoreHref, dubType, language);
		}
	}

	private async Task ProcessShowTime(EventDetailJson eventDetailJson, Movie movie, string? href = null, ShowTimeDubType dubType = ShowTimeDubType.Regular, ShowTimeLanguage language = ShowTimeLanguage.German)
	{
		var showTimeUrl = cinema.Url;
		if (href is not null)
		{
			showTimeUrl = new Uri(_baseUrl, href);
		}

		var showTime = new ShowTime()
		{
			Movie = movie,
			StartTime = eventDetailJson.StartDate,
			DubType = dubType,
			Language = language,
			Url = showTimeUrl,
			Cinema = cinema,
		};
		await showTimeService.CreateAsync(showTime);
	}

	private async Task<Movie> ProcessMovie(EventDetailJson eventJson, string details, MovieRating rating = MovieRating.Unknown)
	{
		var movieTitle = GetMovieTitle(eventJson);
		var movie = new Movie()
		{
			DisplayName = movieTitle,
			// hannover.de does not provide the actual end time of a screening, so no
			// meaningful runtime can be derived from the event dates. It's only part of
			// the details, e.g. "Spike Jonze, USA 2013, 126 Min.". If it's missing there,
			// the runtime is taken from TMDb, if a match is found.
			Runtime = MovieHelper.GetRuntime(details),
			Rating = rating,
		};
		if (int.TryParse(YearRegex().Match(details).Groups[1].Value, out var year))
		{
			movie.SetReleaseDateFromYear(year);
		}
		movie = await movieService.CreateAsync(movie);
		await cinemaService.AddMovieToCinemaAsync(movie, cinema);
		return movie;
	}

	private string GetMovieTitle(EventDetailJson eventJson)
	{
		return _titleRegex.Match(eventJson.Name).Groups[1].Value;
	}

	/// <summary>
	/// Fetches the event details from the JSON-LD API. Events that are not accessible
	/// through this API respond with a redirect to the login page instead of JSON.
	/// </summary>
	private async Task<EventDetailJson?> GetEventJsonAsync(string eventLocationId)
	{
		var eventUrl = new Uri(string.Format(_jsonApiUrlString, eventLocationId));
		try
		{
			return await HttpHelper.GetJsonAsync<EventDetailJson>(eventUrl);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	/// <summary>
	/// Builds the event details from the event page, based on the title and the
	/// date and time listed next to the calendar link, e.g. "01.02.2027 ab 19:30 Uhr".
	/// </summary>
	private static EventDetailJson? GetEventJsonFromEventPage(HtmlDocument eventPage)
	{
		var dateString = eventPage.DocumentNode.SelectSingleNode(_eventPageDateSelector)?.InnerText.Replace(" ab ", " ").Replace("Uhr", "").Trim();
		var name = eventPage.DocumentNode.SelectSingleNode(_eventPageTitleSelector) is { } titleElement ? HtmlEntity.DeEntitize(titleElement.InnerText).Trim() : null;

		if (string.IsNullOrWhiteSpace(dateString) ||
			string.IsNullOrWhiteSpace(name) ||
			!DateTime.TryParse(dateString, CultureInfo.GetCultureInfo("de-DE"), DateTimeStyles.None, out var startDate))
		{
			return null;
		}

		return new EventDetailJson
		{
			Name = name,
			StartDate = startDate,
			EndDate = startDate.Add(Constants.AverageMovieRuntime),
		};
	}

	private static string GetDetailString(HtmlDocument eventPage)
	{
		var detailString = eventPage.DocumentNode.SelectSingleNode(_eventPageDetailSelector)?.InnerText ?? string.Empty;
		// Sanitize the string
		return HtmlEntity.DeEntitize(detailString).ReplaceLineEndings().Replace("\t", "").Trim();
	}

	private static (ShowTimeDubType, ShowTimeLanguage, MovieRating) GetShowTimeDetails(string detailString)
	{
		if (!string.IsNullOrWhiteSpace(detailString))
		{
			var (dubType, language) = ShowTimeHelper.GetVersion(detailString);
			var rating = MovieHelper.GetRatingMatch(detailString);

			return (dubType, language, rating);
		}
		return (ShowTimeDubType.Regular, ShowTimeLanguage.German, MovieRating.Unknown);
	}

	[GeneratedRegex(@"\d{1,2}.\d{2}\s*Uhr:\s*(.*)")]
	private static partial Regex TitleRegex();

	[GeneratedRegex(@"\b(19\d{2}|20\d{2})\s*,")]
	private static partial Regex YearRegex();

	private async Task<HtmlDocument?> GetEventElementsAsync()
	{
		var viewId = await GetViewIdAsync();

		var dataUrl = new Uri(string.Format(_dataUrlString, viewId));
		var eventHtmlJson = await HttpHelper.GetJsonAsync<EventHtmlJson>(dataUrl);

		if (eventHtmlJson?.Success == true)
		{
			var eventHtml = string.Concat(eventHtmlJson.Items);
			var doc = new HtmlDocument();
			doc.LoadHtml(eventHtml);
			return doc;
		}

		return null;
	}

	private async Task<string> GetViewIdAsync()
	{
		var pageHtml = await HttpHelper.GetHtmlDocumentAsync(new Uri(_shopLink));

		var moreButton = pageHtml.DocumentNode.SelectNodes(_moreButtonSelector)?.FirstOrDefault() ?? throw new InvalidOperationException("Could not find the more button to get the view id");
		var viewQuery = moreButton.GetAttributeValue("data-tile_query", "");

		return _viewIdRegex.Match(viewQuery).Groups[1].Value;
	}

	/// <summary>
	/// The JSON object returned by the event detail API.
	/// </summary>
	public sealed record EventDetailJson()
	{
		public required DateTime EndDate { get; set; } = DateTime.MinValue;
		public required string Name { get; set; } = "";
		public required DateTime StartDate { get; set; } = DateTime.MinValue;
	}

	/// <summary>
	/// The JSON object returned by the event HTML API.
	/// </summary>
	public sealed record EventHtmlJson
	{
		public required string[] Items { get; set; } = [];
		public bool Success { get; set; }
		public required int TotalItems { get; set; }
	}

	[GeneratedRegex(@"view/(\d*)")]
	private static partial Regex ViewIdRegex();
}
