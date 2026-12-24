import { DestroyRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ConfirmService } from './confirm.service';
import { DirtyGuard } from './dirty-guard';

describe('DirtyGuard', () => {
  const ask = vi.fn();
  let guard: DirtyGuard;
  let destroy: () => void;
  const destroyRef = { onDestroy: (fn: () => void) => (destroy = fn) } as unknown as DestroyRef;

  beforeEach(() => {
    ask.mockReset();
    TestBed.configureTestingModule({ providers: [{ provide: ConfirmService, useValue: { ask } }] });
    guard = TestBed.inject(DirtyGuard);
  });

  it('no pregunta si no hay cambios sin guardar', async () => {
    guard.register(() => false, destroyRef);

    expect(await guard.confirmDiscard()).toBe(true);
    expect(ask).not.toHaveBeenCalled();
  });

  it('pregunta si hay cambios y respeta la respuesta', async () => {
    guard.register(() => true, destroyRef);
    ask.mockResolvedValueOnce(false).mockResolvedValueOnce(true);

    expect(await guard.confirmDiscard()).toBe(false);
    expect(await guard.confirmDiscard()).toBe(true);
    expect(ask).toHaveBeenCalledTimes(2);
  });

  it('deja de contar la página cuando se destruye', async () => {
    guard.register(() => true, destroyRef);
    destroy();

    expect(guard.isDirty()).toBe(false);
  });
});