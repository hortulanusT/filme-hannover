import { Entity } from 'dexie';
import CinemaDb from '../services/CinemaDb';
import { MovieRating } from './MovieRating';

export default class Movie extends Entity<CinemaDb> {
  id!: number;
  displayName!: string;
  releaseDate!: Date | null;
  runtime!: number;
  rating!: MovieRating;
  /** ISO 639-1 code, null if it's unknown */
  originalLanguage!: string | null;
  /** null if there is no match on TMDb */
  tmdbId!: number | null;
  /** e.g. "tt0111161", null if it's unknown */
  imdbId!: string | null;
}
