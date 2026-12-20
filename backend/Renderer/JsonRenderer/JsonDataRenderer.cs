using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace backend.Renderer.JsonRenderer;

public record CinemaDto
{
	public required int Id { get; init; }
	public required string DisplayName { get; init; }

	public required Uri Url { get; init; }
	public required Uri ShopUrl { get; init; }

	public required string Color { get; init; }

	public required string IconClass { get; init; }

	public IEnumerable<int> Movies { get; init; } = [];
}
public record MovieDto
{
	public required int Id { get; init; }
	public required string DisplayName { get; init; }
	public DateTime? ReleaseDate { get; init; }
	public IEnumerable<int> Cinemas { get; init; } = [];

	public double Runtime { get; init; } = 120;

	public MovieRating Rating { get; init; } = MovieRating.Unknown;

	public string? OriginalLanguage { get; init; }

	public int? TmdbId { get; init; }

	public string? ImdbId { get; init; }
}

public record ShowTimeDto
{
	public required int Id { get; init; }
	public DateTime Date { get; init; }
	public DateTime StartTime { get; init; }
	public DateTime EndTime { get; init; }
	public int Movie { get; init; }
	public int Cinema { get; init; }
	public ShowTimeLanguage Language { get; init; }
	public ShowTimeDubType DubType { get; init; }
	/// <summary>Null if the cinema doesn't say which version it shows.</summary>
	public bool? IsOriginal { get; init; }
	public IEnumerable<ShowTimeInfo> Infos { get; init; } = [];
	public required Uri Url { get; init; }

	/// <summary>
	/// The ID in calendar files.
	/// </summary>
	public required string CalendarId { get; init; }
}

public class JsonDataRenderer(DatabaseContext context) : IRenderer
{
	private sealed class JsonData
	{
		public IEnumerable<CinemaDto> Cinemas { get; set; } = [];
		public IEnumerable<MovieDto> Movies { get; set; } = [];
		public IEnumerable<ShowTimeDto> ShowTimes { get; set; } = [];
	}

	public void Render(string path)
	{
		path = Path.Combine(path, "data.json");

		// Some cinemas list movies before there are any showings, so only the showings tell which cinema shows which movie
		var shown = context.ShowTime.Select(s => new { CinemaId = s.Cinema.Id, MovieId = s.Movie.Id }).Distinct().ToList();

		var cinemas = context.Cinema
			.OrderBy(e => e.DisplayName)
			.AsEnumerable()
			.Select(c => new CinemaDto
			{
				Id = c.Id,
				DisplayName = c.DisplayName,
				Url = c.Url,
				ShopUrl = c.ShopUrl,
				Color = c.Color,
				IconClass = c.IconClass,
				Movies = shown.Where(s => s.CinemaId == c.Id).Select(s => s.MovieId).ToList(),
			})
			.ToList();

		var movies = context.Movies
			.Where(m => m.ShowTimes.Count > 0)
			.OrderBy(e => e.DisplayName)
			.AsEnumerable()
			.Select(m => new MovieDto
			{
				Id = m.Id,
				DisplayName = m.DisplayName,
				ReleaseDate = m.ReleaseDate,
				Cinemas = shown.Where(s => s.MovieId == m.Id).Select(s => s.CinemaId).ToList(),
				Runtime = (m.Runtime ?? Constants.AverageMovieRuntime).TotalMinutes,
				Rating = m.Rating,
				OriginalLanguage = m.OriginalLanguage,
				TmdbId = m.TmdbId,
				ImdbId = m.ImdbId,
			})
			.ToList();

		var showTimes = context.ShowTime
			.Include(e => e.Movie)
			.Include(e => e.Cinema)
			.OrderBy(e => e.StartTime)
			.AsEnumerable()
			.Select(s => new ShowTimeDto
			{
				Id = s.Id,
				Date = s.GetDay(),
				StartTime = s.StartTime.ToUniversalTime(),
				EndTime = s.GetEndTime().ToUniversalTime(),
				Movie = s.Movie.Id,
				Cinema = s.Cinema.Id,
				Language = s.Language,
				DubType = s.GetFilterDubType(),
				IsOriginal = s.IsOriginal(),
				Infos = s.GetInfos(),
				Url = s.Url ?? s.Cinema.Url,
				CalendarId = s.GetCalendarId(),
			})
			.ToList();

		var data = new JsonData
		{
			Cinemas = cinemas,
			Movies = movies,
			ShowTimes = showTimes,
		};

		WriteJsonToFile(data, path);
		File.WriteAllText(path + ".update", DateTime.UtcNow.ToString("O"));
	}

	private static void WriteJsonToFile(JsonData jsonData, string path)
	{
		DefaultContractResolver contractResolver = new()
		{
			NamingStrategy = new CamelCaseNamingStrategy(),
		};

		var serializedEventSources = JsonConvert.SerializeObject(jsonData, new JsonSerializerSettings
		{
			ContractResolver = contractResolver,
			Formatting = Formatting.None,
			DateTimeZoneHandling = DateTimeZoneHandling.Utc,
		});
		File.WriteAllText(path, serializedEventSources);
	}
}
