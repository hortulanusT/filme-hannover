import { ShowTimeInfo } from "./ShowTimeInfo";
import ShowTime from "./ShowTime";
import Movie from "./Movie";
import Cinema from "./Cinema";

export class EventData {
  constructor(showTime: ShowTime, movie: Movie, cinema: Cinema) {
    this.date = showTime.date;
    this.startTime = showTime.startTime;
    this.endTime = showTime.endTime;
    this.title = movie.displayName;
    this.runtime = movie.runtime;
    this.cinema = cinema.displayName;
    this.color = cinema.color;
    this.iconClass = cinema.iconClass;
    this.url = showTime.url;
    this.infos = showTime.infos ?? [];
    this.calendarId = showTime.calendarId;
  }

  startTime: Date;
  date: Date;
  endTime: Date;
  title: string;
  runtime: number;
  cinema: string;
  color: string;
  iconClass: string;
  url: URL;
  infos: ShowTimeInfo[];
  calendarId?: string;
}
