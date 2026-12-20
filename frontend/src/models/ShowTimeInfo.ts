export enum ShowTimeInfoKind {
  /** The version and language, e.g. "OmU, Englisch" */
  Version = 0,
  /** A showing before the release, e.g. "CineLady Preview" */
  Preview = 1,
  /** The type of a sneak preview, e.g. "Horror-Sneak" */
  Sneak = 2,
  /** Any other special screening, e.g. "Seniorenkino" */
  Special = 3,
}

/** Something special about a showing. The texts are provided by the backend. */
export interface ShowTimeInfo {
  kind: ShowTimeInfoKind;
  text: string;
}
