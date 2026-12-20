import { EventData } from '../models/EventData';

const maxLineLength = 75;

/**
 * Creates a calendar file (RFC 5545) with a single showing.
 * @param event The showing.
 */
export function createCalendarFile(event: EventData): File {
  const start = formatDate(event.startTime);
  // The links of some cinemas contain spaces and umlauts, which are not allowed in a calendar file.
  const url = new URL(event.url).href;
  const lines = [
    'BEGIN:VCALENDAR',
    'VERSION:2.0',
    'PRODID:-//filme-hannover.de//Kinoprogramm//DE',
    'BEGIN:VEVENT',
    // The ID comes from the backend, so adding a showing from both doesn't create duplicates.
    `UID:${event.calendarId ?? `${start}-${encodeURIComponent(url)}@filme-hannover.de`}`,
    `DTSTAMP:${formatDate(new Date())}`,
    `DTSTART:${start}`,
    `DTEND:${formatDate(event.endTime)}`,
    `SUMMARY:${escapeText(getSummary(event))}`,
    `LOCATION:${escapeText(event.cinema)}`,
    `URL:${url}`,
    'END:VEVENT',
    'END:VCALENDAR',
  ];
  const content = lines.map((line) => foldLine(line) + '\r\n').join('');
  return new File([content], getFileName(event.title), {
    type: 'text/calendar;charset=utf-8',
  });
}

/**
 * Returns the title with all infos, e.g. "Title (OmU, Englisch, Seniorenkino)". It's the same text as in the calendar
 * files of the backend.
 */
function getSummary(event: EventData): string {
  const infos = event.infos.map((info) => info.text).join(', ');
  return infos ? `${event.title} (${infos})` : event.title;
}

/**
 * Formats a date in UTC, e.g. "20261224T180000Z".
 */
function formatDate(date: Date): string {
  return date.toISOString().replace(/[-:]|\.\d+/g, '');
}

function escapeText(text: string): string {
  return text
    .replace(/\s+/g, ' ')
    .trim()
    .replace(/[\\;,]/g, '\\$&');
}

/**
 * Lines must not be longer than 75 bytes. Longer ones are continued in the next line after a space.
 */
function foldLine(line: string): string {
  const encoder = new TextEncoder();
  let result = '';
  let length = 0;
  for (const character of line) {
    const characterLength = encoder.encode(character).length;
    if (length + characterLength > maxLineLength) {
      result += '\r\n ';
      length = 1;
    }
    result += character;
    length += characterLength;
  }
  return result;
}

function getFileName(title: string): string {
  const name = title
    .replace(/[\\/:*?"<>|]+/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();
  return `${name || 'Film'}.ics`;
}
