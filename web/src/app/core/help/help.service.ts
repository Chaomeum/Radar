import { Injectable, type Signal, type TemplateRef, signal } from '@angular/core';

/** Contextual help a page contributes to the «Ayuda» panel. */
export interface HelpTopic {
  readonly title: Signal<string>;
  readonly template: TemplateRef<unknown>;
}

/**
 * State of the «Ayuda» panel: whether it is open and the help of the current page. The shell loads and shows the
 * panel; pages register their help with `ng-template[appHelp]`.
 */
@Injectable({ providedIn: 'root' })
export class HelpService {
  private readonly current = signal<HelpTopic | null>(null);
  private readonly visible = signal(false);

  readonly topic = this.current.asReadonly();
  readonly opened = this.visible.asReadonly();

  show(): void {
    this.visible.set(true);
  }

  hide(): void {
    this.visible.set(false);
  }

  register(topic: HelpTopic): void {
    this.current.set(topic);
  }

  /** Only clears the topic if it is still the current one (a newer page may have replaced it). */
  unregister(topic: HelpTopic): void {
    if (this.current() === topic) {
      this.current.set(null);
    }
  }
}
