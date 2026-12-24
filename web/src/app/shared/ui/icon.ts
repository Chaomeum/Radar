import { ChangeDetectionStrategy, Component, input } from '@angular/core';

export type GlyphName =
  | 'search'
  | 'filter'
  | 'add'
  | 'upload'
  | 'download'
  | 'refresh'
  | 'scan'
  | 'check'
  | 'save'
  | 'play'
  | 'mail'
  | 'view'
  | 'key'
  | 'edit'
  | 'enable'
  | 'disable'
  | 'delete'
  | 'result'
  | 'history'
  | 'more';

/** Icono decorativo (se oculta a lectores de pantalla) para botones con texto. Hereda el color del texto. */
@Component({
  selector: 'ui-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg viewBox="0 0 24 24" aria-hidden="true" focusable="false">
      @switch (name()) {
        @case ('search') {
          <circle cx="11" cy="11" r="7" />
          <path d="m20 20-3.5-3.5" />
        }
        @case ('filter') {
          <path d="M3 5h18l-7 8v6l-4-2v-4Z" />
        }
        @case ('add') {
          <path d="M12 5v14M5 12h14" />
        }
        @case ('upload') {
          <path d="M12 16V4" />
          <path d="m7 9 5-5 5 5" />
          <path d="M5 20h14" />
        }
        @case ('download') {
          <path d="M12 4v12" />
          <path d="m7 11 5 5 5-5" />
          <path d="M5 20h14" />
        }
        @case ('refresh') {
          <path d="M20 12a8 8 0 1 1-2.3-5.7" />
          <path d="M20 4v5h-5" />
        }
        @case ('scan') {
          <path d="M4 8V5a1 1 0 0 1 1-1h3M16 4h3a1 1 0 0 1 1 1v3M20 16v3a1 1 0 0 1-1 1h-3M8 20H5a1 1 0 0 1-1-1v-3" />
          <path d="M4 12h16" />
        }
        @case ('check') {
          <path d="m5 12 5 5 9-10" />
        }
        @case ('save') {
          <path d="M5 4h11l3 3v13H5Z" />
          <path d="M8 4v5h7V4M8 20v-6h8v6" />
        }
        @case ('play') {
          <path d="m7 4 13 8-13 8Z" />
        }
        @case ('mail') {
          <rect x="3" y="5" width="18" height="14" rx="2" />
          <path d="m3 7 9 6 9-6" />
        }
        @case ('view') {
          <path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12Z" />
          <circle cx="12" cy="12" r="3" />
        }
        @case ('key') {
          <circle cx="8" cy="15" r="4" />
          <path d="m11 12 9-9" />
          <path d="m16 7 3 3M14 9l2 2" />
        }
        @case ('edit') {
          <path d="M12 20h9" />
          <path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z" />
        }
        @case ('enable') {
          <path d="M12 2v10" />
          <path d="M18.4 6.6a9 9 0 1 1-12.8 0" />
        }
        @case ('disable') {
          <circle cx="12" cy="12" r="9" />
          <path d="m5.6 5.6 12.8 12.8" />
        }
        @case ('delete') {
          <path d="M3 6h18" />
          <path d="M8 6V4h8v2" />
          <path d="m6 6 1 14h10l1-14" />
          <path d="M10 11v5M14 11v5" />
        }
        @case ('result') {
          <path d="M14 3H6a1 1 0 0 0-1 1v16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V8Z" />
          <path d="M14 3v5h5" />
          <path d="m9 14 2 2 4-4" />
        }
        @case ('history') {
          <path d="M3 12a9 9 0 1 0 3-6.7L3 8" />
          <path d="M3 3v5h5" />
          <path d="M12 7v5l3 2" />
        }
        @case ('more') {
          <circle cx="12" cy="5" r="1" />
          <circle cx="12" cy="12" r="1" />
          <circle cx="12" cy="19" r="1" />
        }
      }
    </svg>
  `,
  styles: `
    :host {
      display: inline-flex;
      flex: none;
    }
    svg {
      width: 18px;
      height: 18px;
      fill: none;
      stroke: currentColor;
      stroke-width: 1.8;
      stroke-linecap: round;
      stroke-linejoin: round;
    }
  `,
})
export class Icon {
  readonly name = input.required<GlyphName>();
}
