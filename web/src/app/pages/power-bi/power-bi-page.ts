import {
  Component,
  DestroyRef,
  ElementRef,
  computed,
  effect,
  inject,
  input,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { PageHeader } from '../../shared/ui';

interface MockupView {
  readonly slug: string;
  readonly file: string;
  readonly label: string;
  /** Design-only views (states, internal decisions) are hidden from the Client role. */
  readonly staffOnly: boolean;
}

const VIEWS: readonly MockupView[] = [
  {
    slug: 'terceros',
    file: 'terceros.html',
    label: 'Terceros y coincidencias',
    staffOnly: false,
  },
  { slug: 'uso', file: 'uso.html', label: 'Uso y periodicidad', staffOnly: false },
  { slug: 'estados', file: 'estados.html', label: 'Estados', staffOnly: true },
  { slug: 'calidad', file: 'calidad.html', label: 'Decisiones de calidad', staffOnly: true },
];

/**
 * Power BI dashboards. Until the integration exists (ADR 0010) it frames the static mockups in
 * `public/maquetas/power-bi` in embedded mode: without their own chrome and with the portal user's role.
 */
@Component({
  selector: 'app-power-bi-page',
  imports: [PageHeader, RouterLink],
  templateUrl: './power-bi-page.html',
  styleUrl: './power-bi-page.scss',
})
export class PowerBiPage {
  /** Route segment `:vista`. */
  readonly vista = input<string>();

  private readonly auth = inject(AuthService);
  private readonly frame = viewChild<ElementRef<HTMLIFrameElement>>('frame');
  private observer: ResizeObserver | null = null;

  protected readonly views = computed(() =>
    VIEWS.filter((view) => !view.staffOnly || !this.auth.isClient()),
  );
  protected readonly current = computed(
    () => this.views().find((view) => view.slug === this.vista()) ?? this.views()[0],
  );

  constructor() {
    // The URL comes only from the fixed VIEWS list, never from the route. Setting it on the element (instead
    // of a [src] binding) avoids Angular's resource-URL sanitiser, which would add ~7 kB to the initial bundle.
    // Each view gets a new iframe (@for … track), so switching tabs adds no extra history entries.
    effect(() => {
      const frame = this.frame()?.nativeElement;
      const role = this.auth.isClient() ? 'client' : 'staff';
      frame?.setAttribute('src', `maquetas/power-bi/${this.current().file}?embed=1&rol=${role}`);
    });
    inject(DestroyRef).onDestroy(() => this.observer?.disconnect());
  }

  /** Sizes the iframe to its content so the page has a single scrollbar. */
  protected fit(frame: HTMLIFrameElement): void {
    this.observer?.disconnect();
    const doc = frame.contentDocument;
    // A new iframe first fires load for its initial about:blank; observing that document while it is replaced
    // raises "ResizeObserver loop" errors.
    const body = doc && doc.URL !== 'about:blank' ? doc.body : null;
    if (!body) {
      return;
    }
    const resize = () => {
      const height = `${Math.ceil(body.scrollHeight)}px`;
      if (frame.style.height !== height) {
        frame.style.height = height;
      }
    };
    resize();
    if (typeof ResizeObserver !== 'undefined') {
      // Deferred to the next frame: resizing inside the callback re-triggers it ("ResizeObserver loop" error).
      this.observer = new ResizeObserver(() => requestAnimationFrame(resize));
      this.observer.observe(body);
    }
  }
}
