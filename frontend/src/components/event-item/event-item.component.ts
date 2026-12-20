import html from './event-item.component.tpl';
import css from './event-item.component.css?inline';
import CalendarIcon from '@material-symbols/svg-400/outlined/calendar_add_on.svg?raw';
import { createCalendarFile } from '../../services/CalendarFile';
import { EventData } from '../../models/EventData';
import { ShowTimeInfoKind } from '../../models/ShowTimeInfo';
const styleSheet = new CSSStyleSheet();
styleSheet.replaceSync(css);
// Part of the template, so the icon only has to be parsed once
html.content
  .querySelector('.calendar')
  ?.insertAdjacentHTML('afterbegin', CalendarIcon);

export default class EventItemElement extends HTMLElement {
  public static observedAttributes = [
    'href',
    'color',
    'icon',
    'time',
    'title',
    'suffix',
    'labels',
  ];

  private shadow: ShadowRoot;

  constructor() {
    super();
    this.shadow = this.attachShadow({ mode: 'open' });
    this.shadow.adoptedStyleSheets = [styleSheet];
    this.shadow.appendChild(html.content.cloneNode(true));
  }

  attributeChangedCallback(name: string, oldValue: string, newValue: string) {
    if (oldValue === newValue) return;

    switch (name) {
      case 'title': {
        const titleEl = this.shadow.safeQuerySelector('.title');
        if (titleEl.textContent !== newValue) {
          titleEl.textContent = newValue;
        }
        break;
      }
      case 'href': {
        const linkEl = this.shadow.safeQuerySelector('.link');
        if (!newValue || newValue === '') {
          if (!linkEl.classList.contains('disabled')) {
            linkEl.classList.add('disabled');
          }
          linkEl.removeAttribute('href');
        } else {
          if (linkEl.classList.contains('disabled')) {
            linkEl.classList.remove('disabled');
          }
          if (linkEl.getAttribute('href') !== newValue) {
            linkEl.setAttribute('href', newValue);
          }
        }
        break;
      }
      case 'color': {
        const iconEl = this.shadow.safeQuerySelector('.icon');
        if (iconEl.style.backgroundColor !== newValue) {
          iconEl.style.backgroundColor = newValue;
        }
        break;
      }
      case 'icon': {
        const iconEl = this.shadow.safeQuerySelector('.icon');
        const className = 'cinema-icon-' + newValue;
        if (!iconEl.classList.contains(className)) {
          iconEl.classList.add(className);
        }
        break;
      }
      case 'time': {
        const date = new Date(newValue);
        const dateString = date.toLocaleTimeString([], { timeStyle: 'short' });
        const timeEl = this.shadow.safeQuerySelector('.time');
        if (timeEl.textContent !== dateString) {
          timeEl.textContent = dateString;
        }
        break;
      }
      case 'suffix': {
        const suffixEl = this.shadow.safeQuerySelector('.suffix');
        if (suffixEl.textContent !== newValue) {
          suffixEl.textContent = newValue;
        }
        break;
      }
      case 'labels': {
        const labelsEl = this.shadow.safeQuerySelector('.labels');
        if (labelsEl.textContent !== newValue) {
          labelsEl.textContent = newValue;
        }
        break;
      }
    }
  }

  /**
   * Shows the button that adds the showing to a calendar.
   */
  private addCalendarButton(event: EventData) {
    const buttonEl = this.shadow.safeQuerySelector('.calendar');
    buttonEl.setAttribute(
      'aria-label',
      `${event.title} in den Kalender eintragen`,
    );
    buttonEl.hidden = false;
    buttonEl.addEventListener('click', (clickEvent) => {
      // The swiper cancels the click if the list was dragged.
      if (!clickEvent.defaultPrevented) {
        this.downloadCalendarFile(event);
      }
    });
  }

  private downloadCalendarFile(event: EventData) {
    const file = createCalendarFile(event);
    const url = URL.createObjectURL(file);
    const linkEl = document.createElement('a');
    linkEl.href = url;
    linkEl.download = file.name;
    linkEl.click();
    // Some browsers need the file a bit longer than the click.
    setTimeout(() => {
      URL.revokeObjectURL(url);
    }, 10_000);
  }

  /**
   * Returns the version in brackets, e.g. "(OmU, Englisch)". It's shown next to the title.
   */
  private static GetSuffix(event: EventData) {
    const version = event.infos.find(
      (info) => info.kind === ShowTimeInfoKind.Version,
    );
    return version ? `(${version.text})` : '';
  }

  /**
   * Returns everything else that is special about the showing, e.g. "CineLady Preview". It's shown below the title.
   */
  private static GetLabels(event: EventData) {
    return event.infos
      .filter((info) => info.kind !== ShowTimeInfoKind.Version)
      .map((info) => info.text)
      .join(', ');
  }

  static BuildElement(event: EventData) {
    const item = new EventItemElement();
    item.setAttribute('href', event.url.toString());
    item.setAttribute('color', event.color);
    item.setAttribute('icon', event.iconClass);
    item.setAttribute('time', event.startTime.toISOString());
    item.setAttribute('title', event.title);
    item.setAttribute('suffix', EventItemElement.GetSuffix(event));
    item.setAttribute('labels', EventItemElement.GetLabels(event));
    item.addCalendarButton(event);
    return item;
  }
}

customElements.define('event-item', EventItemElement);
