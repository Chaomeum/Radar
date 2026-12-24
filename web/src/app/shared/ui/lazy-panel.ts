import {
  type Binding,
  type ComponentRef,
  DestroyRef,
  PendingTasks,
  type Type,
  type ViewContainerRef,
  inject,
  inputBinding,
  outputBinding,
  signal,
} from '@angular/core';

/** What `lazyPanel` needs from its trigger. */
export interface LazyPanelOptions<T> {
  /** Imports the panel's chunk; the module loader caches it, so prefetching and opening share one request. */
  load: () => Promise<Type<T>>;
  outlet: () => ViewContainerRef;
  origin: () => HTMLElement;
  rail: () => boolean;
  /** Inputs and outputs of the panel besides `origin`, `rail` and `closed`. */
  bindings?: () => Binding[];
}

/**
 * Non-modal panel that ships in its own chunk and opens next to a trigger (the sidebar account menu and notification
 * bell). The panel receives `origin` and `rail`, places itself and emits `closed` with whether focus returns to the
 * trigger. A function rather than a base class because it adds less to the initial bundle. Call it in an injection
 * context.
 */
export function lazyPanel<T>({ load, outlet, origin, rail, bindings }: LazyPanelOptions<T>) {
  const tasks = inject(PendingTasks);
  const destroyRef = inject(DestroyRef);
  const open = signal(false);
  let panel: ComponentRef<T> | null = null;

  const close = (focusTrigger: boolean) => {
    open.set(false);
    panel?.destroy();
    panel = null;
    if (focusTrigger) {
      origin().focus();
    }
  };

  return {
    open: open.asReadonly(),
    close,
    prefetch: () => void load(),
    toggle: () => {
      if (open()) {
        close(false);
        return;
      }
      open.set(true);
      void tasks.run(async () => {
        const component = await load();
        // The trigger may have gone while the chunk loaded (logout, client change).
        if (!destroyRef.destroyed && open() && !panel) {
          panel = outlet().createComponent(component, {
            bindings: [
              inputBinding('origin', origin),
              inputBinding('rail', rail),
              outputBinding<boolean>('closed', close),
              ...(bindings?.() ?? []),
            ],
          });
        }
      });
    },
  };
}
