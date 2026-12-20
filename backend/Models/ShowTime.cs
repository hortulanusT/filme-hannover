using backend.Helpers;

namespace backend.Models;

public class ShowTime
{
    /// <summary>
    /// The time a new day starts in the programme. Showings before belong to the evening of the day before.
    /// </summary>
    private static readonly TimeSpan _startOfDay = TimeSpan.FromHours(3);

    public int Id { get; set; }
    public required DateTime StartTime { get; set; }

    /// <summary>
    /// The end provided by the cinema, which includes the commercials. Null if it's unknown.
    /// </summary>
    public DateTime? EndTime { get; set; }

    public required Movie Movie { get; set; }
    public required Cinema Cinema { get; set; }
    public ShowTimeDubType DubType { get; set; } = ShowTimeDubType.Regular;
    public ShowTimeLanguage Language { get; set; } = ShowTimeLanguage.German;
    public Uri? Url { get; set; }

    /// <summary>
    /// The kind of a special screening, e.g. "Preview". It's empty for regular showings. The version isn't part of it.
    /// </summary>
    public List<ShowTimeInfo> Infos { get; set; } = [];

    /// <summary>
    /// Returns the day the showing is listed under, e.g. Friday for a showing on Saturday at 00:30. The day is marked as
    /// UTC to export it without a conversion.
    /// </summary>
    public DateTime GetDay()
    {
        return DateTime.SpecifyKind((StartTime - _startOfDay).Date, DateTimeKind.Utc);
    }

    /// <summary>
    /// Returns the end provided by the cinema or an estimate based on the runtime of the movie.
    /// </summary>
    public DateTime GetEndTime()
    {
        return EndTime ?? (StartTime.ToUniversalTime() + (Movie.Runtime ?? Constants.AverageMovieRuntime)).ToLocalTime();
    }

    /// <summary>
    /// Returns the ID of the showing in calendar files. The same showing always gets the same ID, so calendar apps
    /// recognize it after an update. The frontend uses it as well, so a showing added from both isn't there twice.
    /// </summary>
    public string GetCalendarId()
    {
        var url = Url ?? Cinema.Url;
        return $"{StartTime.ToUniversalTime():yyyyMMdd'T'HHmmss'Z'}-{Uri.EscapeDataString(url.AbsoluteUri)}@filme-hannover.de";
    }

    /// <summary>
    /// Returns if the movie is shown in its original version, with or without subtitles. Cinemas usually don't mention it
    /// for German movies, so the original language of the movie decides it for regular showings.
    /// </summary>
    /// <returns>Null if the cinema doesn't say which version it shows, unless it's a German movie.</returns>
    public bool? IsOriginal()
    {
        if (DubType is not ShowTimeDubType.Regular)
        {
            return true;
        }

        var isGermanMovie = "de".Equals(Movie.OriginalLanguage, StringComparison.OrdinalIgnoreCase);
        return Language switch
        {
            ShowTimeLanguage.German => isGermanMovie,
            ShowTimeLanguage.Unknown => isGermanMovie ? true : null,
            _ => false,
        };
    }

    /// <summary>
    /// Returns the type the showing is listed under in the filter. The original version of a German movie can be watched
    /// like any other regular showing.
    /// </summary>
    public ShowTimeDubType GetFilterDubType()
    {
        return (DubType, Language) is (ShowTimeDubType.OriginalVersion, ShowTimeLanguage.German) ? ShowTimeDubType.Regular : DubType;
    }

    /// <summary>
    /// Returns everything that is special about the showing, as shown to the user. A regular showing has no infos.
    /// </summary>
    public List<ShowTimeInfo> GetInfos()
    {
        var infos = new List<ShowTimeInfo>();
        var version = GetVersionText();
        if (version.Length > 0)
        {
            infos.Add(new ShowTimeInfo(ShowTimeInfoKind.Version, version));
        }
        infos.AddRange(Infos);
        return infos;
    }

    /// <summary>
    /// Returns the version and the language, e.g. "OmU, Englisch". It's empty for movies dubbed in German.
    /// </summary>
    private string GetVersionText()
    {
        if ((DubType, Language) is (ShowTimeDubType.Regular or ShowTimeDubType.OriginalVersion, ShowTimeLanguage.German)
            or (ShowTimeDubType.Regular, ShowTimeLanguage.Unknown))
        {
            return IsOriginal() switch
            {
                true => "dt. Original",
                null => "Fassung unbekannt",
                false => string.Empty,
            };
        }

        // Showings dubbed in another language don't have a type and the language of an original version might be unknown
        string[] parts = [ShowTimeHelper.GetTypeName(DubType), ShowTimeHelper.GetLanguageName(Language)];
        return string.Join(", ", parts.Where(p => p.Length > 0));
    }

    public override string ToString()
    {
        return $"{Movie} at {StartTime:u} at {Cinema}";
    }
}
