import { ShowTimeLanguage } from './ShowTimeLanguage';

export enum ShowTimeDubType {
  Regular = 0,
  OriginalVersion = 1,
  Subtitled = 2,
  SubtitledEnglish = 3,
}

export function getShowTimeDubTypeAttributeString(
  showTimeDubType: ShowTimeDubType,
): string {
  switch (showTimeDubType) {
    case ShowTimeDubType.OriginalVersion:
      return 'OV';
    case ShowTimeDubType.Subtitled:
      return 'OmU';
    case ShowTimeDubType.SubtitledEnglish:
      return 'OmeU';
    default:
      return '';
  }
}

export function getShowTimeDubTypeLabelString(
  showTimeDubType: ShowTimeDubType,
): string {
  switch (showTimeDubType) {
    case ShowTimeDubType.OriginalVersion:
      return 'OV';
    case ShowTimeDubType.Subtitled:
      return 'OmU';
    case ShowTimeDubType.SubtitledEnglish:
      return 'OmeU';
    default:
      return 'Normal';
  }
}

/**
 * Gets the type a showtime is listed under in the filter. The original version
 * of a German movie can be watched like any other regular showing.
 */
export function getShowTimeFilterDubType(
  showTimeDubType: ShowTimeDubType,
  showTimeLanguage: ShowTimeLanguage,
): ShowTimeDubType {
  if (
    showTimeDubType === ShowTimeDubType.OriginalVersion &&
    showTimeLanguage === ShowTimeLanguage.German
  ) {
    return ShowTimeDubType.Regular;
  }
  return showTimeDubType;
}

export const allShowTimeDubTypes: ShowTimeDubType[] = [
  ShowTimeDubType.Regular,
  ShowTimeDubType.OriginalVersion,
  ShowTimeDubType.Subtitled,
  ShowTimeDubType.SubtitledEnglish,
];
