using backend.Helpers;
using Xunit;

namespace backend.Tests;

/// <summary>
/// Titles as the cinemas in Hanover wrote them in December 2026 and the movies TMDb has for them.
/// </summary>
public class MovieMatcherTests
{
	private static readonly DateTime _today = new(2026, 12, 15);

	private static readonly MovieCandidate[] _tmdb =
	[
		Candidate(1356484, "2026-01-29", 135, 1.9, "Ach, diese Lücke, diese entsetzliche Lücke"),
		Candidate(1492574, "2026-09-24", 91, 0.9, "Bibi Blocksberg - Die total verhexte Zeitreise"),
		Candidate(9259, "2002-09-25", 105, 2, "Bibi Blocksberg"),
		Candidate(14231, "2006-10-05", 85, 0.7, "Wholetrain"),
		Candidate(1650016, "2026-09-03", 82, 0.2, "Same Sun - Mit dem Fahrrad durch Afrika"),
		Candidate(1854843, "2027-01-07", 120, 0.7, "Der große Wurf"),
		Candidate(1571904, "2027-01-14", 129, 0.6, "Die Jahre mit dir"),
		Candidate(391752, "2005-09-23", 47, 0.3, "Unter den Strassen von Hannover"),
		Candidate(1477576, "2026-10-08", 111, 0.4, "Alte Liebe"),
		Candidate(1525072, "2026-10-22", 126, 1.7, "Der perfekte Urlaub"),
		Candidate(1301421, "2026-04-30", 110, 18.5, "Glennkill: Ein Schafskrimi", "The Sheep Detectives"),
		Candidate(598, "2002-08-30", 130, 15.6, "City of God", "Cidade de Deus"),
		Candidate(1596275, "2026-10-27", null, 1, "Drive – The Pretenders"),
		Candidate(64690, "2011-09-15", 100, 15.3, "Drive"),
		Candidate(276907, "2015-09-09", 132, 9.1, "Legend"),
		Candidate(11976, "1985-08-28", 94, 5, "Legende", "Legend"),
		Candidate(1170608, "2026-12-15", 150, 444.4, "Dune: Part Three"),
		Candidate(11454, "1986-08-15", 119, 0.4, "Blutmond", "Manhunter", "Roter Drache", "Manhunter - Roter Drache"),
		Candidate(9533, "2002-10-02", 124, 10, "Roter Drache", "Red Dragon"),
		Candidate(1426809, "2027-01-21", 113, 1.0, "Komplizinnen - Vernunft ist keine Lösung"),
		Candidate(492580, "1987-10-26", 111, 0.1, "Komplizinnen"),
		Candidate(8587, "1994-06-15", 89, 22.3, "Der König der Löwen", "The Lion King"),
		Candidate(1145110, "2026-12-24", 160, 11, "King", "किंग"),
		Candidate(148034, "1984-01-30", 91, 1.9, "Varljivo leto '68"),
		Candidate(502897, "2018-06-07", 128, 1.5, "Leto - Rock, Love & Perestroika", "Лето", "leto"),
		Candidate(839862, "1957-01-01", null, 0.2, "Léto"),
		Candidate(320605, "1932-12-10", 16, 0.2, "Sneak Easily"),
		Candidate(12155, "2010-03-03", 108, 12, "Alice im Wunderland", "Alice in Wonderland"),
		Candidate(1599073, "2027-02-11", 122, 1.1, "Roland"),
		Candidate(157403, "1978-10-04", 110, 0.9, "Roland", "La Chanson de Roland"),
		Candidate(913, "1999-08-06", 113, 6.7, "Die Thomas Crown Affäre", "The Thomas Crown Affair"),
		Candidate(615121, "2027-03-03", 130, 3.8, "The Thomas Crown Affair"),
		Candidate(797, "1966-10-18", 84, 6.2, "Persona"),
		Candidate(1750263, "2026-08-21", 25, 0.2, "Persona"),
		Candidate(788385, "2021-01-20", 65, 1.1, "Lieblingsmenschen"),
		Candidate(1185542, "2026-11-19", 108, 2.2, "Lieblingsmenschen - Die außergewöhnliche Freundschaft von Agnes & Amir", "Lieblingsmenschen"),
		Candidate(1517994, "2026-11-27", 8, 0.4, "The Fence"),
		new(763312, new MovieIdentity(["The Fence"], null, null)),
		Candidate(1500036, "2025-12-31", 120, 0.4, "Berliner Philharmoniker: Silvesterkonzert 2025"),
		Candidate(1778086, "2027-05-12", 90, 0.4, "Exhibition on Screen: Monet"),
		Candidate(153518, "2016-05-11", 97, 8, "Angry Birds - Der Film", "The Angry Birds Movie"),
	];

	[Theory]
	[InlineData("Ach, diese Lücke, diese entsetzliche Lücke", null, 135, 1356484)]
	[InlineData("Bibi Blocksberg 2 - Die Total Verhexte Zeitreise", null, 90, 1492574)]
	[InlineData("Whole Train", null, 90, 14231)]
	[InlineData("Same Sun - Mit Dem Fahrrad Nach/Durch Afrika", null, null, 1650016)]
	[InlineData("Der große Wurf", 2026, 120, 1854843)]
	[InlineData("Die Jahre mit dir", 2026, 129, 1571904)]
	[InlineData("Unter den Straßen von Hannover - Eine unterirdische Geschichte", null, 45, 391752)]
	[InlineData("Alte Liebe - Seniorenkino", null, null, 1477576)]
	[InlineData("Zum Knallerpreis: Der perfekte Urlaub", null, 125, 1525072)]
	[InlineData("Glennkill: Ein Schafskrimi – Seniorenkino", null, null, 1301421)]
	[InlineData("City of God - Best of Cinema", null, null, 598)]
	[InlineData("Drive - Best of Cinema", null, null, 64690)]
	[InlineData("Legend - Best of Cinema", null, null, 276907)]
	[InlineData("Dune: Part Three 'Early Fan Preview'", null, null, 1170608)]
	[InlineData("Manhunter - Roter Drache - Best Of Cinema", null, null, 11454)]
	[InlineData("Manhunter - Roter Drache: Final Cut", 1987, 119, 11454)]
	// The "auch" is a mistake of the cinema, the runtime fits
	[InlineData("Komplizinnen - Vernunft ist auch keine Lösung", null, 112, 1426809)]
	[InlineData("King", null, 180, 1145110)]
	[InlineData("Leto", null, 180, 502897)]
	[InlineData(": Roland", null, null, 1599073)]
	[InlineData("The Thomas Crown Affair", null, null, 615121)]
	[InlineData("Persona", null, null, 797)]
	[InlineData("Lieblingsmenschen", null, 108, 1185542)]
	public void FindsMovie(string title, int? year, int? runtime, int expectedId)
	{
		Assert.Equal(expectedId, Find(title, year, runtime)?.Id);
	}

	[Theory]
	// An additional word needs a fitting runtime and must not contradict the year
	[InlineData("Komplizinnen - Vernunft ist auch keine Lösung", null, null)]
	[InlineData("Komplizinnen - Vernunft ist auch keine Lösung", null, 90)]
	[InlineData("Komplizinnen - Vernunft ist auch keine Lösung", 2031, 112)]
	// Sequels
	[InlineData("Komplizinnen 2 - Vernunft ist keine Lösung", null, 90)]
	[InlineData("Angry Birds 3 - Der Film", 2027, 98)]
	[InlineData("Berliner Philharmoniker: Silvesterkonzert 2026", null, null)]
	// Other movies of a series
	[InlineData("Exhibition On Screen: James Mcneill Whistler", null, 90)]
	// The movie by Claire Denis isn't on TMDb with this title
	[InlineData("The Fence", 2025, 107)]
	[InlineData("Alice im Wunderland - Wheeldon", 2024, 170)]
	[InlineData("Sneak", null, null)]
	public void DoesNotFindWrongMovie(string title, int? year, int? runtime)
	{
		Assert.Null(Find(title, year, runtime));
	}

	[Theory]
	[InlineData("Sneak")]
	[InlineData("Sneak Preview (OV)")]
	[InlineData("sneaky friday -  Die SNEAK-PREVIEW")]
	[InlineData("Alice im Wunderland - Wheeldon (Royal Ballet & Opera 2026/27)")]
	[InlineData("Parsifal - Wagner (MET 2026/27)")]
	[InlineData("Live aus der MET: Verdi: Otello")]
	[InlineData("Met Opera 2026-27: Manon")]
	[InlineData("RBO Cinema Season 2026-27: Swan Lake")]
	public void RecognizesEvents(string title) => Assert.True(MovieTitleComparer.IsEvent(title));

	[Theory]
	[InlineData("Sneakers")]
	[InlineData("A Night at the Opera")]
	[InlineData("How I Met Your Father")]
	[InlineData("The Final Cut")]
	public void KeepsMovies(string title)
	{
		Assert.False(MovieTitleComparer.IsEvent(title));
		Assert.Equal(title, MovieTitleComparer.Clean(title));
	}

	[Fact]
	public void KeepsSequelsSeparate()
	{
		var first = Identity("Angry Birds 2 - Der Film", null, 97);
		var second = Identity("Angry Birds 3 - Der Film", 2027, 98);

		Assert.False(MovieMatcher.IsSameMovie(first, second));
	}

	private static MovieCandidate? Find(string title, int? year, int? runtime)
	{
		return MovieMatcher.FindBest(Identity(title, year, runtime), _tmdb, _today);
	}

	private static MovieIdentity Identity(string title, int? year, int? runtime)
	{
		return new MovieIdentity([MovieTitleComparer.Clean(title), title], year, runtime);
	}

	private static MovieCandidate Candidate(int id, string releaseDate, int? runtime, double popularity, params string[] titles)
	{
		var date = DateTime.Parse(releaseDate, System.Globalization.CultureInfo.InvariantCulture);
		return new MovieCandidate(id, new MovieIdentity(titles, date.Year, runtime), date, popularity);
	}
}
