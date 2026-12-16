import html from './event-item.component.tpl';
import css from './event-item.component.css?inline';
import CalendarIcon from '@material-symbols/svg-400/outlined/calendar_add_on.svg?raw';
import { createCalendarFile } from '../../services/CalendarFile';
import { EventData } from '../../models/EventData';
import {
  getShowTimeDubTypeAttributeString,
  getShowTimeFilterDubType,
  ShowTimeDubType,
} from '../../models/ShowTimeDubType';
import {
  getShowTimeLanguageString,
  ShowTimeLanguage,
} from '../../models/ShowTimeLanguage';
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
    const file = createCalendarFile(event, this.getAttribute('suffix') ?? '');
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

  private static BuildSuffixString(dubType: string, language: string) {
    if (!dubType && !language) {
      return '';
    }
    let suffix = dubType;
    if (suffix && language) {
      suffix += ',\xa0';
    }
    if (language) {
      suffix += language;
    }
    return '(' + suffix + ')';
  }

  private static GetSuffix(event: EventData) {
    const isRegular =
      getShowTimeFilterDubType(event.dubType, event.language) ===
      ShowTimeDubType.Regular;
    if (isRegular && event.language === ShowTimeLanguage.German) {
      // Either the cinema or TMDb says that this is a German movie. This is only
      // a hint, the showing is still filtered like any other regular one.
      const isGermanMovie =
        event.dubType === ShowTimeDubType.OriginalVersion ||
        event.originalLanguage === 'de';
      return isGermanMovie ? '(dt.\xa0Original)' : '';
    }

    return EventItemElement.BuildSuffixString(
      getShowTimeDubTypeAttributeString(event.dubType),
      getShowTimeLanguageString(event.language),
    );
  }

  static BuildElement(event: EventData) {
    const item = new EventItemElement();
    item.setAttribute('href', event.url.toString());
    item.setAttribute('color', event.color);
    item.setAttribute('icon', event.iconClass);
    item.setAttribute('time', event.startTime.toISOString());
    item.setAttribute('title', event.title);
    item.setAttribute('suffix', EventItemElement.GetSuffix(event));
    item.addCalendarButton(event);
    return item;
  }
}

customElements.define('event-item', EventItemElement);
