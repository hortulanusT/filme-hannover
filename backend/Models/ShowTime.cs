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
    public string? SpecialEvent { get; set; }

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
        return EndTime ?? (StartTime.ToUniversalTime() + Movie.Runtime).ToLocalTime();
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

    public string GetShowTimeSuffix()
    {
        if (DubType == ShowTimeDubType.Regular && Language == ShowTimeLanguage.German)
        {
            return string.Empty;
        }

        var typeString = ShowTimeHelper.GetTypeName(DubType);
        var languageString = ShowTimeHelper.GetLanguageName(Language);

        return $"({typeString}/{languageString})";
    }

    public override string ToString()
    {
        return $"{Movie} at {StartTime:u} at {Cinema}";
    }
}
