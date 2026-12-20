using backend.Helpers;
using backend.Models;
using backend.Services;
using Microsoft.Extensions.Logging;

namespace backend.Scrapers.Cinemaxx;

public class CinemaxxScraper : IScraper

{
	private readonly Cinema _cinema = new()
	{
		DisplayName = "CinemaxX",
		Url = new("https://www.cinemaxx.de/"),
		ShopUrl = new("https://www.cinemaxx.de/kinoprogramm/hannover/"),
		Color = "#f032e6",
		IconClass = "triangle-up",
		HasShop = true,
	};

	public bool ReliableMetadata => true;

	private readonly Uri _baseUri = new("https://www.cinemaxx.de/");
	private readonly Uri _weeklyProgramDataUrl = new("https://www.cinemaxx.de/api/microservice/showings/cinemas/1304/films?minEmbargoLevel=0&includesSession=true&includeSessionAttributes=true");
	private readonly Uri _presaleDataUrl = new("https://www.cinemaxx.de/api/microservice/showings/cinemas/1304/films/comingSoon?minEmbargoLevel=0&includesSession=true&includeSessionAttributes=true");
	private readonly CinemaService _cinemaService;
	private readonly ShowTimeService _showTimeService;
	private readonly MovieService _movieService;
	private readonly ILogger<CinemaxxScraper> _logger;

	public CinemaxxScraper(ILogger<CinemaxxScraper> logger, MovieService movieService, ShowTimeService showTimeService, CinemaService cinemaService)
	{
		_cinemaService = cinemaService;
		_cinema = _cinemaService.Create(_cinema);
		_showTimeService = showTimeService;
		_movieService = movieService;
		_logger = logger;
	}

	public async Task ScrapeAsync()
	{


		// Make an initial request to set cookies. The program can often be read without them, so an error is only logged.
		await HttpHelper.GetHtmlDocumentAsync(_baseUri).LogErrorAsync(_logger);

		var cookies = HttpHelper.GetCookies();


		var currentWeekRoot = await HttpHelper.GetJsonAsync<CurrentWeekRoot>(_weeklyProgramDataUrl);

		if (currentWeekRoot != null)
		{
			await ProcessResultList(currentWeekRoot.result);
		}

		var presaleRoot = await HttpHelper.GetJsonAsync<PresaleRoot>(_presaleDataUrl);
		if (presaleRoot != null)
		{
			var films = presaleRoot.result.years
				.SelectMany(year => year.months)
				.SelectMany(month => month.films);
			await ProcessResultList(films);
		}
	}

	private async Task ProcessResultList(IEnumerable<Film> films)
	{
		foreach (var film in films)
		{
			var movie = await ProcessMovieAsync(film);

			// Select the schedules from the nested lists
			var sessions = film.showingGroups.SelectMany(group => group.sessions);

			foreach (var session in sessions)
			{
				if (!session.isBookingAvailable)
				{
					continue;
				}
				await ProcessShowTimeAsync(session, movie, film.filmTitle);
			}
		}
	}

	private async Task ProcessShowTimeAsync(Session session, Movie movie, string title)
	{
		var (type, language) = GetVersion(session.attributes);
		var performanceUri = new Uri(_cinema.Url, session.bookingUrl);

		var showTime = new ShowTime()
		{
			Cinema = _cinema,
			StartTime = session.startTime,
			EndTime = session.endTime,
			DubType = type,
			Language = language,
			Url = performanceUri,
			Movie = movie,
			Infos = ShowTimeInfoHelper.GetInfos([title, .. session.attributes.Select(a => a.value)]),
		};
		await _showTimeService.CreateAsync(showTime);
	}

	private static (ShowTimeDubType, ShowTimeLanguage) GetVersion(IEnumerable<Attribute> attributes)
	{
		// The type of an attribute is only its category, e.g. "Session" for OmU and "Language" for both languages and subtitles.
		var values = attributes.Select(e => e.value.Trim()).ToList();
		var languages = attributes
			.Where(e => e.attributeType.Equals("Language", StringComparison.OrdinalIgnoreCase))
			.Select(e => e.value.Trim())
			.ToList();

		var hasEnglishSubtitles = languages.Exists(e => e.StartsWith("englische-untertitel", StringComparison.OrdinalIgnoreCase));
		var language = ShowTimeHelper.GetLanguage(languages.Find(e => !e.Contains("untertitel", StringComparison.OrdinalIgnoreCase)));

		var type = ShowTimeDubType.Regular;
		if (hasEnglishSubtitles || values.Contains("ome-u", StringComparer.OrdinalIgnoreCase))
		{
			type = ShowTimeDubType.SubtitledEnglish;
		}
		else if (values.Contains("om-u", StringComparer.OrdinalIgnoreCase))
		{
			type = ShowTimeDubType.Subtitled;
			// German is the language of the subtitles in this case, the spoken language is not provided.
			language = language is ShowTimeLanguage.German ? null : language;
		}
		else if (values.Contains("ov", StringComparer.OrdinalIgnoreCase))
		{
			type = ShowTimeDubType.OriginalVersion;
		}

		return ShowTimeHelper.NormalizeVersion(type, language);
	}

	private async Task<Movie> ProcessMovieAsync(Film film)
	{
		var movie = new Movie()
		{
			DisplayName = film.filmTitle,
			Aliases = new HashSet<MovieTitleAlias>([new MovieTitleAlias() { Value = film.originalTitle }]),
			Url = Uri.TryCreate(film.filmUrl, UriKind.Absolute, out var filmUri) ? filmUri : _baseUri,
			Rating = MovieHelper.GetRatingMatch(film.certificate?.name),
			Runtime = GetRuntime(film),
		};
		movie = await _movieService.CreateAsync(movie);
		await _cinemaService.AddMovieToCinemaAsync(movie, _cinema);

		return movie;
	}

	private static TimeSpan? GetRuntime(Film film)
	{
		if (!film.isDurationUnknown && film.runningTime > 0)
		{
			return MovieHelper.ValidateRuntime(film.runningTime);
		}
		return null;
	}
}
