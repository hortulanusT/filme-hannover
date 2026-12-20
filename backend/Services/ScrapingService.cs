using backend.Data;
using backend.Exceptions;
using backend.Scrapers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Polly;

namespace backend.Services;

public class ScraperManager(ILogger<ScraperManager> logger, IServiceScopeFactory serviceScopeFactory)

{
	private async Task ExecuteScrapers(CancellationToken cancellationToken)
	{
		using var scope = serviceScopeFactory.CreateScope();
		var scrapers = scope.ServiceProvider.GetServices<IScraper>().OrderByDescending(e => e.ReliableMetadata).ThenBy(e => e.GetType().Name);
		// Build a retry policy that retries 3 times with an exponential backoff
		var retryPolicy = Policy.Handle<Exception>().WaitAndRetryAsync(
			3,
			retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
			(exception, _, __, ___) => logger.LogWarning(exception, "Retrying due to exception.")
			);

		// Execute the scrapers in order. If one fails, the error is logged and the other cinemas are still published.
		foreach (var scraper in scrapers)
		{
			if (cancellationToken.IsCancellationRequested)
			{
				break;
			}
			logger.LogInformation("Executing scraper {Scraper}", scraper.GetType().Name);
			try
			{
				await retryPolicy.ExecuteAsync(scraper.ScrapeAsync);
			}
			catch (Exception ex)
			{
				logger.LogError(ex, "{Scraper} failed, the showings of this cinema are missing or incomplete.", scraper.GetType().Name);
			}
		}

		await CheckShowTimesAsync(scope.ServiceProvider.GetRequiredService<DatabaseContext>(), cancellationToken);
	}

	/// <summary>
	/// Logs all cinemas without showings, because a scraper doesn't necessarily fail if a website has changed.
	/// If there are no showings at all, the program exits with an error code, so that GitHub Actions keeps the old release.
	/// </summary>
	private async Task CheckShowTimesAsync(DatabaseContext context, CancellationToken cancellationToken)
	{
		if (!await context.ShowTime.AnyAsync(cancellationToken))
		{
			throw new ScrapingException("There are no showings of any cinema.");
		}

		foreach (var cinema in await context.Cinema.Where(c => c.ShowTimes.Count == 0).ToListAsync(cancellationToken))
		{
			logger.LogWarning("There are no showings of {Cinema}. It's either closed or its website has changed.", cinema);
		}
	}

	public async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		try
		{
			await ExecuteScrapers(stoppingToken);
		}
		catch (Exception)
		{
			Environment.ExitCode = (int)Constants.ExitCodes.ScrapingError;
			throw;
		}
	}
}
