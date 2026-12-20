import { Entity } from "dexie";
import CinemaDb from "../services/CinemaDb";
import { ShowTimeLanguage } from "./ShowTimeLanguage";
import { ShowTimeDubType } from "./ShowTimeDubType";

export default class ShowTime extends Entity<CinemaDb> {
  constructor(
    id: number,
    date: Date,
    startTime: Date,
    endTime: Date,
    movie: number,
    cinema: number,
    url: URL,
    language: ShowTimeLanguage,
    dubType: ShowTimeDubType,
    calendarId: string,
  ) {
    super();
    this.id = id;
    this.date = date;
    this.startTime = startTime;
    this.endTime = endTime;
    this.movie = movie;
    this.cinema = cinema;
    this.url = url;
    this.language = language;
    this.dubType = dubType;
    this.calendarId = calendarId;
  }

  id!: number;
  /** The day the showing is listed under, showings after midnight belong to the day before */
  date!: Date;
  startTime!: Date;
  endTime!: Date;
  movie!: number;
  cinema!: number;
  url!: URL;
  language!: ShowTimeLanguage;
  dubType!: ShowTimeDubType;
  /** The ID in calendar files, the same as in the ones of the backend. Missing if the browser still uses older data */
  calendarId?: string;
}
