using backend.Models;
using backend.Services;

namespace backend.Scrapers.Koki;

public class KokiScraper : IScraper
{
    private readonly CinemaService _cinemaService;
    private readonly MovieService _movieService;
    private readonly ShowTimeService _showTimeService;
    public bool ReliableMetadata => false;

    private readonly Cinema _cinema = new()
    {
        DisplayName = "Kino im Künstlerhaus",
        Url = new("https://www.hannover.de/Kommunales-Kino/"),
        ShopUrl = new("https://www.hannover.de/Kommunales-Kino/"),
        Color = "#000000",
        IconClass = "hexagon",
        HasShop = false,
    };

    public KokiScraper(MovieService movieService, ShowTimeService showTimeService, CinemaService cinemaService)
    {
        _cinemaService = cinemaService;
        _cinema = _cinemaService.Create(_cinema);
        _movieService = movieService;
        _showTimeService = showTimeService;
    }

    public async Task ScrapeAsync()
    {
        var hannoverDeScraper = new KoKiHannoverDeScraper(_movieService, _showTimeService, _cinemaService, _cinema);
        await hannoverDeScraper.ScrapeAsync();
    }
}
