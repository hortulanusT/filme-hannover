using System.Globalization;

namespace backend.Helpers;

public static class DateHelper
{
	/// <summary>
	/// Parses a date without a year, e.g. "03.01.", and picks the year that is closest to the reference date.
	/// This way a date in January is in the next year, if it's read in December.
	/// </summary>
	/// <param name="dateString">The date string, in the format "dd.MM.".</param>
	/// <param name="reference">The reference date, usually today.</param>
	/// <returns>The date in the year closest to the reference date.</returns>
	/// <exception cref="FormatException">The string is not a valid date.</exception>
	public static DateOnly ParseDateWithoutYear(string dateString, DateOnly reference)
	{
		var dates = new List<DateOnly>();
		for (var year = reference.Year - 1; year <= reference.Year + 1; year++)
		{
			// February 29th is only valid in some of the years
			if (DateOnly.TryParseExact($"{dateString}{year}", "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
			{
				dates.Add(date);
			}
		}

		if (dates.Count == 0)
		{
			throw new FormatException($"'{dateString}' is not a valid date.");
		}
		return dates.MinBy(e => Math.Abs(e.DayNumber - reference.DayNumber));
	}
}
