using backend.Models;
using HtmlAgilityPack;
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
		/// <param name="Names">Full names without inflection, in German and English. They are matched case-insensitively.</param>
		/// <param name="Abbreviations">Abbreviations as used in front of OmU/OV, without the trailing dot.</param>
		/// <param name="Codes">ISO 639 language codes and other codes used by the cinemas.</param>
		private sealed record LanguageWords(ShowTimeLanguage Language, string[] Names, string[] Abbreviations, string[] Codes);

		private static readonly LanguageWords[] _languageWords =
		[
			new(ShowTimeLanguage.German, ["deutsch", "german"], ["dt", "dtsch", "deu"], ["DE", "DEU", "GER"]),
			new(ShowTimeLanguage.English, ["englisch", "english"], ["engl", "eng"], ["EN", "ENG"]),
			new(ShowTimeLanguage.Danish, ["dänisch", "danish"], ["dän"], ["DA", "DAN", "DK"]),
			new(ShowTimeLanguage.French, ["französisch", "french"], ["franz", "frz", "frnz"], ["FR", "FRA"]),
			new(ShowTimeLanguage.Spanish, ["spanisch", "spanish"], ["span"], ["ES", "SPA", "SP"]),
			new(ShowTimeLanguage.Italian, ["italienisch", "italian"], ["ital"], ["IT", "ITA"]),
			new(ShowTimeLanguage.Turkish, ["türkisch", "turkish"], ["türk", "trk"], ["TR", "TUR"]),
			new(ShowTimeLanguage.Russian, ["russisch", "russian"], ["russ", "rus"], ["RU", "RUS"]),
			new(ShowTimeLanguage.Japanese, ["japanisch", "japanese"], ["jap", "japan"], ["JA", "JP", "JPN"]),
			new(ShowTimeLanguage.Korean, ["koreanisch", "korean"], ["kor", "korean"], ["KO", "KR", "KOR"]),
			new(ShowTimeLanguage.Hindi, ["hindi"], ["hind", "hin"], ["HI", "HIN"]),
			new(ShowTimeLanguage.Polish, ["polnisch", "polish"], ["poln", "pol"], ["PL", "POL"]),
			new(ShowTimeLanguage.Arabic, ["arabisch", "arabic"], ["arab"], ["AR", "ARA", "ARAB"]),
			new(ShowTimeLanguage.Swedish, ["schwedisch", "swedish"], ["schwed"], ["SV", "SWE"]),
			new(ShowTimeLanguage.Catalan, ["katalanisch", "catalan"], ["kat"], ["CA", "CAT"]),
			new(ShowTimeLanguage.Chinese, ["chinesisch", "chinese", "kantonesisch", "cantonese", "mandarinisch", "mandarinsch", "mandarin"], ["chin", "kant", "mand"], ["ZH", "CN", "ZHO", "CHI"]),
			new(ShowTimeLanguage.Dutch, ["niederländisch", "dutch"], ["niederl", "niedrl", "holl"], ["NL", "NLD", "DUT"]),
			// CineStar uses ISO 639, so UK is Ukrainian and not the United Kingdom.
			new(ShowTimeLanguage.Ukrainian, ["ukrainisch", "ukrainian"], ["ukr"], ["UK", "UKR"]),
			new(ShowTimeLanguage.Other,
				["andere", "verschiedene", "afrikaans", "albanisch", "armenisch", "baskisch", "bengalisch", "bosnisch", "bulgarisch",
				"estnisch", "farsi", "filipino", "finnisch", "flämisch", "georgisch", "griechisch", "greek", "hebräisch", "hebrew", "indonesisch", "isländisch",
				"jiddisch", "kroatisch", "kurdisch", "lettisch", "litauisch", "malayalam", "mongolisch",
				"norwegisch", "norwegian", "persisch", "persian", "portugiesisch", "portuguese", "punjabi", "rumänisch", "romanian",
				"schweizerdeutsch", "serbisch", "slowakisch", "slowenisch", "tagalog", "tamil", "telugu", "thailändisch", "thai",
				"tschechisch", "czech", "ungarisch", "hungarian", "urdu", "vietnamesisch", "vietnamese", "yoruba"],
				["div", "finn", "fläm", "georg", "griech", "hebr", "isl", "kurd", "norw", "pers", "port",
				"rum", "serb", "tschech", "ung", "versch", "vietn"],
				["XX"]),
		];

		private static readonly TimeSpan _regexTimeout = TimeSpan.FromSeconds(1);
		private const RegexOptions _regexOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

		private const string _letterBefore = @"(?<!\p{L})";
		private const string _letterAfter = @"(?!\p{L})";

		// Only a part of the movie is subtitled, so this is not an OmU showing.
		private const string _notPartial = @"(?<!\bteil?w(?:eise|\.)?\s*(?:\p{L}+\.?\s*)?)";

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

		private const string _subtitledPattern =
			@"Omd?U|" + _original + @"\s+" + _withSubtitles;

		private const string _originalVersionPattern =
			@"Original\s?(?:version|fassung)|(?-i:OV)";

		/// <summary>
		/// Matches a single word that names a language.
		/// </summary>
		private static readonly string _languagePattern = BuildLanguagePattern();

		/// <summary>
		/// One or more languages directly in front of a version marker, e.g. "engl.", "franz/engl/poln." or "kat.-dt.".
		/// Other abbreviations are accepted as well, to be able to handle languages that are not listed above.
		/// </summary>
		private static readonly string _languagesPattern =
			$@"{_letterBefore}(?<lang>{_languagePattern}|(?!(?:ca|evtl|inkl|min|teil?w)\.)(?-i:\p{{Ll}}{{3,8}}\.))(?:\s*(?:[-/&+,]|und)\s*(?<lang>{_languagePattern}))*";

		/// <summary>
		/// Matches the version marker with the optional languages in front of it. "OF" (Originalfassung) and "Original" are
		/// only valid in combination with a language, as they are regular words that are also used in movie titles.
		/// "Original" has to stand on its own as well, e.g. "107 Min., englisches Original, FSK 12". Otherwise it's just a part
		/// of the description, e.g. "nach dem französischen Original von 2011".
		/// </summary>
		private static readonly string _versionPattern =
			$@"{_notPartial}(?:(?:{_languagesPattern}[\s-]*|{_letterBefore})"
			+ $@"(?:(?<omeu>{_subtitledEnglishPattern})|(?<omu>{_subtitledPattern})|(?<ov>{_originalVersionPattern})){_letterAfter}"
			+ $@"|{_languagesPattern}\s*(?<omu>{_withSubtitles}){_letterAfter}"
			+ $@"|{_languagesPattern}\s*(?<ov>(?-i:OF)){_letterAfter}"
			+ $@"|(?<=(?:^|[,;:.|/(\[\r\n\-–—\u0096])\s*){_languagesPattern}\s*(?<ov>Original)(?=\s*(?:$|[,;:.|/()\[\]\r\n])))";

		private static readonly Regex _languageRegex = new($"{_letterBefore}(?:{_languagePattern}){_letterAfter}", _regexOptions, _regexTimeout);

		private static readonly Regex _versionRegex = new(_versionPattern, _regexOptions, _regexTimeout);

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
			return language switch
			{
				ShowTimeLanguage.German => "Deutsch",
				ShowTimeLanguage.English => "Englisch",
				ShowTimeLanguage.Danish => "Dänisch",
				ShowTimeLanguage.French => "Französisch",
				ShowTimeLanguage.Spanish => "Spanisch",
				ShowTimeLanguage.Italian => "Italienisch",
				ShowTimeLanguage.Turkish => "Türkisch",
				ShowTimeLanguage.Russian => "Russisch",
				ShowTimeLanguage.Japanese => "Japanisch",
				ShowTimeLanguage.Korean => "Koreanisch",
				ShowTimeLanguage.Hindi => "Hindi",
				ShowTimeLanguage.Polish => "Polnisch",
				ShowTimeLanguage.Arabic => "Arabisch",
				ShowTimeLanguage.Swedish => "Schwedisch",
				ShowTimeLanguage.Catalan => "Katalanisch",
				ShowTimeLanguage.Chinese => "Chinesisch",
				ShowTimeLanguage.Dutch => "Niederländisch",
				ShowTimeLanguage.Ukrainian => "Ukrainisch",
				ShowTimeLanguage.Other => "Andere",
				_ => "Unbekannt",
			};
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
		/// Gets the version and language of a showtime from texts such as the title, notes or the description of a movie.
		/// </summary>
		/// <param name="texts">The texts to search, the most specific one first.</param>
		/// <returns>
		/// The most specific version found in all texts and the first language named directly in front of a version marker.
		/// Without any version marker a regular showing in German is assumed.
		/// </returns>
		public static (ShowTimeDubType DubType, ShowTimeLanguage Language) GetVersion(params string?[] texts)
		{
			var dubType = ShowTimeDubType.Regular;
			ShowTimeLanguage? language = null;

			foreach (var text in texts)
			{
				// The texts are often taken from HTML as they are, e.g. "d&auml;n.OmU"
				foreach (Match match in _versionRegex.Matches(HtmlEntity.DeEntitize(text ?? string.Empty)))
				{
					var matchType = GetDubType(match);
					// The enum values are ordered from the least to the most specific type
					dubType = matchType > dubType ? matchType : dubType;

					// Unknown abbreviations like "restaur." are skipped, they are most likely not a language
					language ??= match.Groups["lang"].Captures.Select(c => GetLanguageFromWord(c.Value)).FirstOrDefault(l => l is not null);
				}
			}

			return NormalizeVersion(dubType, language);
		}

		/// <summary>
		/// Makes sure that the version and language of a showtime are consistent. An original version in German is kept as it
		/// is, to be able to tell German movies from dubbed ones. The frontend lists them with the regular showings.
		/// </summary>
		/// <param name="dubType">The detected type.</param>
		/// <param name="language">The detected language, null if there is none.</param>
		public static (ShowTimeDubType DubType, ShowTimeLanguage Language) NormalizeVersion(ShowTimeDubType dubType, ShowTimeLanguage? language)
		{
			return (dubType, language) switch
			{
				// Without any further information a showing is in German
				(ShowTimeDubType.Regular, null) => (ShowTimeDubType.Regular, ShowTimeLanguage.German),
				// Movies are usually only dubbed in German, so everything else should be the original version.
				// The ShowTimeService checks this again, once the movie is known.
				(ShowTimeDubType.Regular, not ShowTimeLanguage.German and not ShowTimeLanguage.Unknown) => (ShowTimeDubType.OriginalVersion, language.Value),
				// It's an original version, but we don't know the language. It's most likely not German.
				_ => (dubType, language ?? ShowTimeLanguage.Unknown),
			};
		}

		/// <summary>
		/// Removes version markers like "- engl. OmU" from a movie title.
		/// </summary>
		public static string RemoveVersion(string title)
		{
			var result = _titleBracketRegex.Replace(title, string.Empty);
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
