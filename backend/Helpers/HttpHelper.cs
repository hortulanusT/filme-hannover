using backend.Exceptions;
using HtmlAgilityPack;
using Ical.Net;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using System.Net;

namespace backend.Helpers;

public static class HttpHelper
{
	private const string _uaListUrl = "https://cdn.jsdelivr.net/gh/microlinkhq/top-user-agents@master/src/desktop.json";
	private static readonly CookieContainer _cookieContainer = new();

	private static readonly HttpClientHandler _httpClientHandler = new()
	{
		CookieContainer = _cookieContainer,
		AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
	};

	private static readonly HttpClient _httpClient = new(_httpClientHandler)
	{
		Timeout = TimeSpan.FromSeconds(30),
	};

	public static CookieCollection GetCookies()
	{
		return _cookieContainer.GetAllCookies();
	}


	static HttpHelper()
	{
		// Set the default user agent for all HttpClient instances
		// Some cinemas block requests from unknown user agents or
		// break if no user agent is set
		var userAgent = GetRandomUserAgentAsync().Result;
		_httpClient.DefaultRequestHeaders.Add("User-Agent", userAgent);
	}

	private static async Task<string> GetRandomUserAgentAsync()
	{
		using var client = new HttpClient();
		var response = await client.GetAsync(_uaListUrl);

		var json = await response.Content.ReadAsStringAsync();
		var userAgents = JsonConvert.DeserializeObject<List<string>>(json);
		if (userAgents is null || userAgents.Count == 0)
		{
			throw new OperationCanceledException("Failed to load user agents");
		}

		var random = new Random();
		var randomIndex = random.Next(userAgents.Count);
		return userAgents[randomIndex];
	}

	public static async Task<HtmlDocument> PostFormAsync(Uri uri, Dictionary<string, string> formValues)
	{
		var content = new FormUrlEncodedContent(formValues);
		string? html = await LoadHttpContentAsync(uri, content);
		var doc = new HtmlDocument();
		doc.LoadHtml(html ?? "");
		return doc;
	}
	public static async Task<HtmlDocument> GetHtmlDocumentAsync(Uri uri, StringContent? content = null)
	{
		string? html = await GetHttpContentAsync(uri, content);
		var doc = new HtmlDocument();
		doc.LoadHtml(html ?? "");
		return doc;
	}

	public static async Task<string?> GetHttpContentAsync(Uri uri, StringContent? content = null)
	{
		return await LoadHttpContentAsync(uri, content);
	}

	private static async Task<string?> LoadHttpContentAsync(Uri uri, ByteArrayContent? content = null)
	{
		// If not in debug mode, add a delay to prevent spamming the server
		if (!System.Diagnostics.Debugger.IsAttached)
		{
			// Delay to prevent spamming the server, as this may trigger anti-spam measures
			var randomDelay = new Random().Next(50, 1000);
			Task.Delay(randomDelay).Wait();
		}

		try
		{
			// If content is null, send a GET request, otherwise send a POST request
			using var response = content is null ? await _httpClient.GetAsync(uri) : await _httpClient.PostAsync(uri, content);
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync();
		}
		// A timeout is reported as a canceled task
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
		{
			throw new ScrapingException($"Error fetching data from {uri}: {ex.Message}", ex);
		}
	}

	/// <summary>
	/// Only logs the error, if something can't be loaded. This is for the pages of single movies or showings, so that
	/// all other ones of the cinema can still be read.
	/// </summary>
	/// <returns>The result or null if it couldn't be loaded.</returns>
	public static async Task<T?> LogErrorAsync<T>(this Task<T> request, ILogger logger) where T : class?
	{
		try
		{
			return await request;
		}
		catch (ScrapingException ex)
		{
			logger.LogError(ex, "Skipping a single page that can't be read.");
			return null;
		}
	}

	public static async Task<T?> GetJsonAsync<T>(Uri uri)
	{
		var jsonString = await GetHttpContentAsync(uri);
		if (jsonString is null)
		{
			return default;
		}

		var result = JsonConvert.DeserializeObject<T>(jsonString);
		return result;
	}

	public static async Task<Calendar?> GetCalendarAsync(Uri icalUri)
	{
		var icalText = await GetHttpContentAsync(icalUri);
		if (icalText is null)
		{
			return null;
		}

		try
		{
			return Calendar.Load(icalText);
		}
		catch (Exception ex)
		{
			throw new ScrapingException($"Invalid calendar file at {icalUri}", ex);
		}
	}
}
