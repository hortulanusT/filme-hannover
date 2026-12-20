export enum ShowTimeInfoKind {
  Version = 0,
}

/** Something special about a showing, e.g. the version "OmU, Englisch" */
export interface ShowTimeInfo {
  kind: ShowTimeInfoKind;
  text: string;
}
