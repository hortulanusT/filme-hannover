using backend.Helpers;

namespace backend.Models;

public class ShowTime
{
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
    /// Returns the end provided by the cinema or an estimate based on the runtime of the movie.
    /// </summary>
    public DateTime GetEndTime()
    {
        return EndTime ?? (StartTime.ToUniversalTime() + (Movie.Runtime ?? Constants.AverageMovieRuntime)).ToLocalTime();
    }

    /// <summary>
    /// Returns if the movie is shown in its original version, with or without subtitles. Cinemas usually don't mention it
    /// for German movies, so the original language of the movie decides it for regular showings.
    /// </summary>
    public bool IsOriginal()
    {
        return DubType is not ShowTimeDubType.Regular
            || (Language is ShowTimeLanguage.German or ShowTimeLanguage.Unknown
                && "de".Equals(Movie.OriginalLanguage, StringComparison.OrdinalIgnoreCase));
    }

    public string GetShowTimeSuffix()
    {
        if (DubType == ShowTimeDubType.Regular && Language == ShowTimeLanguage.German)
        {
            return string.Empty;
        }

        var typeString = ShowTimeHelper.GetTypeName(DubType);
        var languageString = ShowTimeHelper.GetLanguageName(Language);

        // Showings dubbed in another language don't have a type
        return typeString.Length == 0 ? $"({languageString})" : $"({typeString}/{languageString})";
    }

    public override string ToString()
    {
        return $"{Movie} at {StartTime:u} at {Cinema}";
    }
}
