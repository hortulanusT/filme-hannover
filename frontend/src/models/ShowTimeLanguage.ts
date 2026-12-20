export enum ShowTimeLanguage {
  German = 0,
  English = 1,
  Danish = 2,
  French = 3,
  Spanish = 4,
  Italian = 5,
  Russian = 6,
  Turkish = 7,
  Japanese = 8,
  Korean = 9,
  Hindi = 10,
  Polish = 11,
  Arabic = 12,
  Swedish = 13,
  Catalan = 14,
  Chinese = 15,
  Dutch = 16,
  Ukrainian = 17,
  Norwegian = 18,
  Persian = 19,
  Portuguese = 20,
  Thai = 21,
  Other = 254,
  Unknown = -1,
}

export function getShowTimeLanguageString(
  showTimeLanguage: ShowTimeLanguage,
): string {
  switch (showTimeLanguage) {
    case ShowTimeLanguage.German:
      return 'Deutsch';
    case ShowTimeLanguage.English:
      return 'Englisch';
    case ShowTimeLanguage.Danish:
      return 'Dänisch';
    case ShowTimeLanguage.French:
      return 'Französisch';
    case ShowTimeLanguage.Spanish:
      return 'Spanisch';
    case ShowTimeLanguage.Italian:
      return 'Italienisch';
    case ShowTimeLanguage.Russian:
      return 'Russisch';
    case ShowTimeLanguage.Turkish:
      return 'Türkisch';
    case ShowTimeLanguage.Japanese:
      return 'Japanisch';
    case ShowTimeLanguage.Korean:
      return 'Koreanisch';
    case ShowTimeLanguage.Hindi:
      return 'Hindi';
    case ShowTimeLanguage.Polish:
      return 'Polnisch';
    case ShowTimeLanguage.Arabic:
      return 'Arabisch';
    case ShowTimeLanguage.Swedish:
      return 'Schwedisch';
    case ShowTimeLanguage.Catalan:
      return 'Katalanisch';
    case ShowTimeLanguage.Chinese:
      return 'Chinesisch';
    case ShowTimeLanguage.Dutch:
      return 'Niederländisch';
    case ShowTimeLanguage.Ukrainian:
      return 'Ukrainisch';
    case ShowTimeLanguage.Norwegian:
      return 'Norwegisch';
    case ShowTimeLanguage.Persian:
      return 'Persisch';
    case ShowTimeLanguage.Portuguese:
      return 'Portugiesisch';
    case ShowTimeLanguage.Thai:
      return 'Thailändisch';
    case ShowTimeLanguage.Other:
      return 'Andere';
  }
  return '';
}
