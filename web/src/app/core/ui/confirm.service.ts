import { Injectable, signal } from '@angular/core';

export interface ConfirmRequest {
  title: string;
  /** What will happen and to which object; name the object so the user can tell what they are about to change. */
  message: string;
  confirmLabel: string;
  cancelLabel?: string;
}

export interface PendingConfirm extends ConfirmRequest {
  resolve: (confirmed: boolean) => void;
}

/** One confirmation dialog for the whole portal; `ConfirmDialog` (in the shell) shows the pending request. */
@Injectable({ providedIn: 'root' })
export class ConfirmService {
  readonly pending = signal<PendingConfirm | null>(null);

  ask(request: ConfirmRequest): Promise<boolean> {
    this.pending()?.resolve(false);
    return new Promise<boolean>((resolve) => this.pending.set({ ...request, resolve }));
  }

  answer(confirmed: boolean): void {
    const current = this.pending();
    this.pending.set(null);
    current?.resolve(confirmed);
  }
}
