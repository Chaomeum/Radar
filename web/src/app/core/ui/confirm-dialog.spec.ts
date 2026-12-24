import { TestBed } from '@angular/core/testing';
import { ConfirmDialog } from './confirm-dialog';
import { ConfirmService } from './confirm.service';

describe('ConfirmDialog', () => {
  const open = () => {
    const fixture = TestBed.createComponent(ConfirmDialog);
    const service = TestBed.inject(ConfirmService);
    const answer = service.ask({ title: 'Eliminar', message: 'Se borrará X', confirmLabel: 'Eliminar' });
    document.body.appendChild(fixture.nativeElement);
    fixture.detectChanges();
    return { fixture, answer, root: fixture.nativeElement as HTMLElement };
  };

  it('es un alertdialog y el foco inicial es el botón seguro (Cancelar)', () => {
    const { root } = open();

    const dialog = root.querySelector('[role="alertdialog"]');
    expect(dialog?.getAttribute('aria-modal')).toBe('true');
    const initial = root.querySelector('[cdkFocusInitial]');
    expect(initial?.textContent?.trim()).toBe('Cancelar');
  });

  it('Escape cancela y el botón de confirmar acepta', async () => {
    const escaped = open();
    escaped.root
      .querySelector('[role="alertdialog"]')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(await escaped.answer).toBe(false);

    const accepted = open();
    (accepted.root.querySelector('.btn.danger') as HTMLButtonElement).click();
    expect(await accepted.answer).toBe(true);
  });
});