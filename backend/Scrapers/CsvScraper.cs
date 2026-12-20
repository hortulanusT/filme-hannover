using backend.Helpers;
using backend.Models;
using backend.Services;
using CsvHelper;
using CsvHelper.Configuration.Attributes;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace backend.Scrapers;

/// <summary>
/// Entry in a CSV file
/// </summary>
public sealed class CsvEntry
{
	public required DateTime Time { get; init; }
	public required string Title { get; init; }

	[Optional]
	public string? Url { get; init; }

	[Optional]
	public MovieRating? Rating { get; init; } = MovieRating.Unknown;

	[Optional]
	public ShowTimeLanguage? Language { get; init; }

	[Optional]
	public ShowTimeDubType? DubType { get; init; } = ShowTimeDubType.Regular;

	[Optional]
	public double? Runtime { get; init; }
}

/// <summary>
/// A scraper that reads showtimes from a CSV file
/// </summary>
public abstract class CsvScraper(
	string fileName,
	ILogger logger,
	MovieService movieService,
	ShowTimeService showTimeService,
	CinemaService cinemaService)
{

	/// <summary>
	/// The cinema this scraper is for
	/// </summary>
	protected Cinema? Cinema { get; set; }

	public async Task ScrapeAsync()
	{
		ArgumentNullException.ThrowIfNull(Cinema);
		fileName = Path.Combine("csv", fileName);

		if (!File.Exists(fileName))
		{
			logger.LogError("File {FileName} does not exist", fileName);
			return;
		}

		using StreamReader reader = new(fileName);
		using CsvReader csv = new(reader, CultureInfo.InvariantCulture);

		var records = csv.GetRecords<CsvEntry>().ToList();
		if (records.Count == 0)
		{
			logger.LogError("Failed to read records from {FileName}", fileName);
			return;
		}

		Cinema = await cinemaService.CreateAsync(Cinema);

		foreach (var record in records)
		{
			var movie = new Movie()
			{
				DisplayName = record.Title,
				Rating = record.Rating ?? MovieRating.Unknown,
				Runtime = record.Runtime.HasValue ? TimeSpan.FromMinutes(record.Runtime.Value) : null,
			};

			movie = await movieService.CreateAsync(movie);
			await cinemaService.AddMovieToCinemaAsync(movie, Cinema);

			var url = Cinema.Url;
			if (record.Url is not null)
			{
				url = new Uri(record.Url);
			}

			var (dubType, language) = ShowTimeHelper.NormalizeVersion(record.DubType ?? ShowTimeDubType.Regular, record.Language);
			var showTime = new ShowTime()
			{
				Movie = movie,
				StartTime = record.Time,
				Url = url,
				Cinema = Cinema,
				DubType = dubType,
				Language = language,
				Infos = ShowTimeInfoHelper.GetInfos(record.Title),
			};

			await showTimeService.CreateAsync(showTime);
		}
	}
}
