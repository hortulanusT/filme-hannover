using backend.Models;
using System.Text.RegularExpressions;

namespace backend.Helpers
{
	/// <summary>
	/// Detects the version (OV, OmU, OmeU) and the spoken language of showtimes.
	/// </summary>
	public static class ShowTimeHelper
	{
		/// <summary>
		/// The words used for a language.
		/// </summary>
		/// <param name="Language">The language.</param>
		/// <param name="Names">Full names without inflection, in German and English. They are matched case-insensitively,
		/// the first one is also the name that is shown to the user.</param>
		/// <param name="Abbreviations">Abbreviations as used in front of OmU/OV, without the trailing dot.</param>
		/// <param name="Codes">ISO 639 language codes and other codes used by the cinemas.</param>
		private sealed record LanguageWords(ShowTimeLanguage Language, string[] Names, string[] Abbreviations, string[] Codes);

		private static readonly LanguageWords[] _languageWords =
		[
			new(ShowTimeLanguage.German, ["Deutsch", "german"], ["dt", "dtsch", "deu"], ["DE", "DEU", "GER"]),
			new(ShowTimeLanguage.English, ["Englisch", "english"], ["engl", "eng"], ["EN", "ENG"]),
			new(ShowTimeLanguage.Danish, ["Dänisch", "danish"], ["dän"], ["DA", "DAN", "DK"]),
			new(ShowTimeLanguage.French, ["Französisch", "french"], ["franz", "frz", "frnz"], ["FR", "FRA"]),
			new(ShowTimeLanguage.Spanish, ["Spanisch", "spanish"], ["span"], ["ES", "SPA", "SP"]),
			new(ShowTimeLanguage.Italian, ["Italienisch", "italian"], ["ital"], ["IT", "ITA"]),
			new(ShowTimeLanguage.Turkish, ["Türkisch", "turkish"], ["türk", "trk"], ["TR", "TUR"]),
			new(ShowTimeLanguage.Russian, ["Russisch", "russian"], ["russ", "rus"], ["RU", "RUS"]),
			new(ShowTimeLanguage.Japanese, ["Japanisch", "japanese"], ["jap", "japan"], ["JA", "JP", "JPN"]),
			new(ShowTimeLanguage.Korean, ["Koreanisch", "korean"], ["kor", "korean"], ["KO", "KR", "KOR"]),
			new(ShowTimeLanguage.Hindi, ["Hindi"], ["hind", "hin"], ["HI", "HIN"]),
			new(ShowTimeLanguage.Polish, ["Polnisch", "polish"], ["poln", "pol"], ["PL", "POL"]),
			new(ShowTimeLanguage.Arabic, ["Arabisch", "arabic"], ["arab"], ["AR", "ARA", "ARAB"]),
			new(ShowTimeLanguage.Swedish, ["Schwedisch", "swedish"], ["schwed"], ["SV", "SWE"]),
			new(ShowTimeLanguage.Catalan, ["Katalanisch", "catalan"], ["kat"], ["CA", "CAT"]),
			new(ShowTimeLanguage.Chinese, ["Chinesisch", "chinese", "kantonesisch", "cantonese", "mandarinisch", "mandarinsch", "mandarin"], ["chin", "kant", "mand"], ["ZH", "CN", "ZHO", "CHI"]),
			new(ShowTimeLanguage.Dutch, ["Niederländisch", "dutch"], ["niederl", "niedrl", "holl"], ["NL", "NLD", "DUT"]),
			// CineStar uses ISO 639, so UK is Ukrainian and not the United Kingdom.
			new(ShowTimeLanguage.Ukrainian, ["Ukrainisch", "ukrainian"], ["ukr"], ["UK", "UKR"]),
			new(ShowTimeLanguage.Norwegian, ["Norwegisch", "norwegian"], ["norw"], ["NO", "NOR", "NB", "NN"]),
			new(ShowTimeLanguage.Persian, ["Persisch", "persian", "farsi"], ["pers"], ["FA", "FAS", "PER"]),
			new(ShowTimeLanguage.Portuguese, ["Portugiesisch", "portuguese"], ["port"], ["PT", "POR"]),
			new(ShowTimeLanguage.Thai, ["Thailändisch", "thai"], [], ["TH", "THA"]),
			new(ShowTimeLanguage.Other,
				["Andere", "verschiedene", "afrikaans", "albanisch", "armenisch", "baskisch", "bengalisch", "bosnisch", "bulgarisch",
				"estnisch", "filipino", "finnisch", "flämisch", "georgisch", "griechisch", "greek", "hebräisch", "hebrew", "indonesisch", "isländisch",
				"jiddisch", "kroatisch", "kurdisch", "lettisch", "litauisch", "malayalam", "mongolisch",
				"punjabi", "rumänisch", "romanian", "schweizerdeutsch", "serbisch", "slowakisch", "slowenisch", "tagalog", "tamil", "telugu",
				"tschechisch", "czech", "ungarisch", "hungarian", "urdu", "vietnamesisch", "vietnamese", "yoruba"],
				["div", "finn", "fläm", "georg", "griech", "hebr", "isl", "kurd", "rum", "serb", "tschech", "ung", "versch", "vietn"],
				["XX"]),
		];

		private static readonly TimeSpan _regexTimeout = TimeSpan.FromSeconds(1);
		private const RegexOptions _regexOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

		private const string _letterBefore = @"(?<!\p{L})";
		private const string _letterAfter = @"(?!\p{L})";

		private const string _subtitles = @"(?:Untertitel\p{L}*|UT)";
		private const string _original = @"(?:Original(?:version|fassung|ton)?|OV|(?-i:OF))";
		private const string _german = @"(?:deutsch\p{L}*|dt\.?)";
		private const string _english = @"engl\p{L}*\.?";
		private const string _and = @"\s*(?:und|[&/,+])\s*";

		// Showings with German and English subtitles count as OmU, because the German ones are more relevant here.
		private const string _withSubtitles =
			@"mit\s+(?:(?:" + _german + "(?:" + _and + _english + ")?|" + _english + _and + _german + @")\s+)?" + _subtitles;

		private const string _subtitledEnglishPattern =
			@"Om(?:e|en|engl?)\.?\s?U|OmU\s+engl\.?\s*UT|(?:" + _original + @"\s+)?mit\s+" + _english + @"\s+" + _subtitles;

		// "Originalfassung, deutsche Untertitel". German subtitles alone aren't enough, they are also used for German movies.
		private const string _germanSubtitles = _german + @"\s+" + _subtitles;

		private const string _subtitledPattern =
			@"Omd?U|" + _original + @"(?:\s+|\s*,\s*)(?:" + _withSubtitles + "|" + _germanSubtitles + ")";

		private const string _originalVersionPattern =
			@"Original\s?(?:version|fassung)|(?-i:OV)";

		/// <summary>
		/// Matches a single word that names a language.
		/// </summary>
		private static readonly string _languagePattern = BuildLanguagePattern();

		/// <summary>
		/// Only a part of the movie is subtitled, so this is not an OmU showing, e.g. "tlw. OmU" or "teilw. franz./engl. OmU".
		/// </summary>
		private static readonly string _notPartial =
			$@"(?<!\bt(?:ei)?l?w(?:eise\b|\.|\b)\s*(?:(?:{_languagePattern})(?:\s*(?:[-/&+,]|und)\s*(?:{_languagePattern}))*(?:\s*(?:[-/&+,]|und))?\s*)?)";

		/// <summary>
		/// One or more languages directly in front of a version marker, e.g. "engl.", "franz/engl/poln." or "kat.-dt.".
		/// Other abbreviations are accepted as well, to be able to handle languages that are not listed above.
		/// </summary>
		private static readonly string _languagesPattern =
			$@"{_letterBefore}(?<lang>{_languagePattern}|(?!(?:ca|evtl|inkl|min|t(?:ei)?l?w)\.)(?-i:\p{{Ll}}{{3,8}}\.))(?:\s*(?:[-/&+,]|und)\s*(?<lang>{_languagePattern}))*";

		/// <summary>
		/// Matches the version marker with the optional languages in front of it. "OF" (Originalfassung) and "Original" are
		/// only valid in combination with a language, as they are regular words that are also used in movie titles.
		/// "Original" has to stand on its own as well, e.g. "107 Min., englisches Original, FSK 12". Otherwise it's just a part
		/// of the description, e.g. "nach dem französischen Original von 2011".
		/// </summary>
		private static readonly string _versionPattern =
			$@"{_notPartial}(?:(?:{_languagesPattern}[\s-]*|{_letterBefore})"
			+ $@"(?:(?<omeu>{_subtitledEnglishPattern})|(?<omu>{_subtitledPattern})|(?<ov>{_originalVersionPattern})){_letterAfter}"
			+ $@"|{_languagesPattern}(?:\s*,)?\s*(?<omu>{_withSubtitles}|{_germanSubtitles}){_letterAfter}"
			+ $@"|{_languagesPattern}\s*(?<ov>(?-i:OF)){_letterAfter}"
			+ $@"|(?<=(?:^|[,;:.|/(\[\r\n\-–—\u0096])\s*){_languagesPattern}\s*(?<ov>Original)(?=\s*(?:$|[,;:.|/()\[\]\r\n])))";

		private static readonly Regex _languageRegex = new($"{_letterBefore}(?:{_languagePattern}){_letterAfter}", _regexOptions, _regexTimeout);

		private static readonly Regex _versionRegex = new(_versionPattern, _regexOptions, _regexTimeout);

		private static readonly Regex _whitespaceRegex = new(@"\s+", RegexOptions.None, _regexTimeout);

		/// <summary>
		/// Matches a version marker at the end of a title, including the separator in front of it.
		/// </summary>
		private static readonly Regex _titleSuffixRegex = new($@"(?:^|[\s\-–—\u0096(\[,]+)(?:{_versionPattern})[\s.)\]]*$", _regexOptions, _regexTimeout);

		/// <summary>
		/// Matches brackets that contain a version marker, e.g. "(versch. Sprachen OmU)".
		/// </summary>
		private static readonly Regex _titleBracketRegex = new($@"\s*(?:\([^()]*(?:{_versionPattern})[^()]*\)|\[[^\[\]]*(?:{_versionPattern})[^\[\]]*\])", _regexOptions, _regexTimeout);

		/// <summary>
		/// Matches a version marker after a dash, including everything behind it, e.g. "- engl. OmU mit Einführung".
		/// </summary>
		private static readonly Regex _titleNoteRegex = new($@"\s+[\-–—\u0096]\s+(?:{_versionPattern})(?:[\s,;:].*)?$", _regexOptions, _regexTimeout);

		/// <summary>
		/// Matches a version marker that is used as a prefix inside a title, e.g. "OmU-Sneak-Preview" or "OmU: Title".
		/// </summary>
		private static readonly Regex _titlePrefixRegex = new($@"{_letterBefore}(?:Om(?:d|e|engl)?U|(?-i:OV))(?:\s*:\s*|-)(?=\p{{L}})", _regexOptions, _regexTimeout);

		public static string GetLanguageName(ShowTimeLanguage language)
		{
			return Array.Find(_languageWords, e => e.Language == language)?.Names[0] ?? string.Empty;
		}

		public static string GetTypeName(ShowTimeDubType type)
		{
			return type switch
			{
				ShowTimeDubType.OriginalVersion => "OV",
				ShowTimeDubType.Subtitled => "OmU",
				ShowTimeDubType.SubtitledEnglish => "OmeU",
				_ => string.Empty,
			};
		}

		/// <summary>
		/// Gets the language from a text that only contains the name of a language, e.g. "Englisch" or "german".
		/// If there are multiple languages, the first one is returned.
		/// </summary>
		/// <returns>The language, <see cref="ShowTimeLanguage.Other"/> for languages that are not supported, or null if the text is empty.</returns>
		public static ShowTimeLanguage? GetLanguage(string? text)
		{
			if (string.IsNullOrWhiteSpace(text))
			{
				return null;
			}
			var match = _languageRegex.Match(text);
			return match.Success ? GetLanguageFromWord(match.Value) : ShowTimeLanguage.Other;
		}

		/// <summary>
		/// Gets the language from a language code, e.g. "EN".
		/// </summary>
		/// <returns>The language or <see cref="ShowTimeLanguage.Other"/> for languages that are not supported.</returns>
		public static ShowTimeLanguage GetLanguageFromCode(string code)
		{
			return Array.Find(_languageWords, e => e.Codes.Contains(code.Trim(), StringComparer.OrdinalIgnoreCase))?.Language ?? ShowTimeLanguage.Other;
		}

		/// <summary>
		/// Gets the ISO 639-1 code of a language, e.g. "en".
		/// </summary>
		/// <returns>The code or null for <see cref="ShowTimeLanguage.Other"/> and <see cref="ShowTimeLanguage.Unknown"/>.</returns>
		public static string? GetLanguageCode(ShowTimeLanguage language)
		{
			return language is ShowTimeLanguage.Other ? null : Array.Find(_languageWords, e => e.Language == language)?.Codes[0].ToLowerInvariant();
		}

		/// <summary>
		/// Gets the version and language of a showtime from texts such as the title, notes or the description of a movie.
		/// </summary>
		/// <param name="texts">The texts to search, the most specific one first.</param>
		/// <returns>
		/// The most specific version found in all texts and the first language named directly in front of a version marker.
		/// Without any version marker a regular showing in German is assumed.
		/// </returns>
		public static (ShowTimeDubType DubType, ShowTimeLanguage Language) GetVersion(params string?[] texts)
		{
			var (dubType, language) = FindVersion(texts);
			return NormalizeVersion(dubType, language);
		}

		/// <summary>
		/// Like <see cref="GetVersion"/>, but without any version marker the version stays unknown. It's for cinemas that
		/// only name the version of some showings, so a showing without one isn't necessarily in German.
		/// </summary>
		public static (ShowTimeDubType DubType, ShowTimeLanguage Language) GetVersionOrUnknown(params string?[] texts)
		{
			var (dubType, language) = FindVersion(texts);
			return dubType is ShowTimeDubType.Regular && language is null
				? (ShowTimeDubType.Regular, ShowTimeLanguage.Unknown)
				: NormalizeVersion(dubType, language);
		}

		private static (ShowTimeDubType DubType, ShowTimeLanguage? Language) FindVersion(string?[] texts)
		{
			var dubType = ShowTimeDubType.Regular;
			ShowTimeLanguage? language = null;

			foreach (var text in texts)
			{
				foreach (Match match in _versionRegex.Matches(text ?? string.Empty))
				{
					var matchType = GetDubType(match);
					// The enum values are ordered from the least to the most specific type
					dubType = matchType > dubType ? matchType : dubType;

					// Unknown abbreviations like "restaur." are skipped, they are most likely not a language
					language ??= match.Groups["lang"].Captures.Select(c => GetLanguageFromWord(c.Value)).FirstOrDefault(l => l is not null);
				}
			}

			return (dubType, language);
		}

		/// <summary>
		/// Adds the language if there is none. The ShowTimeService checks if the showing is dubbed, once the movie is known.
		/// An original version in German is kept as it is, to be able to tell German movies from dubbed ones. They are
		/// published as regular showings.
		/// </summary>
		/// <param name="dubType">The detected type.</param>
		/// <param name="language">The detected language, null if there is none.</param>
		public static (ShowTimeDubType DubType, ShowTimeLanguage Language) NormalizeVersion(ShowTimeDubType dubType, ShowTimeLanguage? language)
		{
			// Without any further information a showing is in German. The language of an original version is most likely not German.
			var defaultLanguage = dubType is ShowTimeDubType.Regular ? ShowTimeLanguage.German : ShowTimeLanguage.Unknown;
			return (dubType, language ?? defaultLanguage);
		}

		/// <summary>
		/// Removes all version markers from a text, also in the middle of it, e.g. "Horror OmU Sneak". Unlike
		/// <see cref="RemoveVersion"/> it doesn't remove what belongs to them, e.g. other words in the same brackets.
		/// </summary>
		public static string RemoveVersionMarkers(string text) => _versionRegex.Replace(text, " ");

		/// <summary>
		/// Removes version markers like "- engl. OmU" from a movie title.
		/// </summary>
		public static string RemoveVersion(string title)
		{
			// Titles from web pages can contain line breaks and long runs of spaces, which make the patterns far too slow
			var result = _whitespaceRegex.Replace(title, " ").Trim();
			result = _titleBracketRegex.Replace(result, string.Empty);
			result = _titleNoteRegex.Replace(result, string.Empty);
			result = _titleSuffixRegex.Replace(result, string.Empty);
			result = _titlePrefixRegex.Replace(result, string.Empty).Trim();
			return result.Length > 0 ? result : title.Trim();
		}

		private static ShowTimeDubType GetDubType(Match match)
		{
			if (match.Groups["omeu"].Success)
			{
				return ShowTimeDubType.SubtitledEnglish;
			}
			return match.Groups["omu"].Success ? ShowTimeDubType.Subtitled : ShowTimeDubType.OriginalVersion;
		}

		private static ShowTimeLanguage? GetLanguageFromWord(string word)
		{
			word = word.TrimEnd('.');
			var languageWords = Array.Find(_languageWords, e => e.Abbreviations.Contains(word, StringComparer.OrdinalIgnoreCase))
				?? Array.Find(_languageWords, e => Array.Exists(e.Names, n => word.StartsWith(n, StringComparison.OrdinalIgnoreCase)));
			return languageWords?.Language;
		}

		private static string BuildLanguagePattern()
		{
			var names = string.Join('|', _languageWords.SelectMany(e => e.Names));
			var abbreviations = string.Join('|', _languageWords.SelectMany(e => e.Abbreviations).OrderByDescending(e => e.Length));
			// Names may be inflected, e.g. "englisches Original". Abbreviations without a dot have to be
			// lowercase, to avoid confusing them with a part of the title.
			return $@"(?:{names})(?:e[nrms]?)?|(?:{abbreviations})\.|(?-i:{abbreviations})";
		}
	}
}
