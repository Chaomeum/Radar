import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { stubLocalStorage } from '../../../testing/storage';
import { UsersInviteForm } from './users-invite-form';

describe('UsersInviteForm', () => {
  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  });

  afterEach(() => vi.unstubAllGlobals());

  const settle = async (fixture: { detectChanges(): void }) => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
  };

  const type = (root: HTMLElement, selector: string, value: string, event = 'input') => {
    const el = root.querySelector(selector) as HTMLInputElement | HTMLSelectElement;
    el.value = value;
    el.dispatchEvent(new Event(event));
  };

  it('invita como Cliente por defecto y exige elegir el cliente', async () => {
    const fixture = TestBed.createComponent(UsersInviteForm);
    fixture.componentRef.setInput('tenants', [{ code: 'demo-a', name: 'Cliente A' }]);
    fixture.detectChanges();
    await settle(fixture);
    const root = fixture.nativeElement as HTMLElement;

    expect((root.querySelector('#inv-role') as HTMLSelectElement).value).toBe('Client');
    type(root, '#inv-email', 'nuevo@cliente.com');
    fixture.detectChanges();
    const submit = root.querySelector('button[type=submit]') as HTMLButtonElement;
    expect(submit.disabled).toBe(true);

    type(root, '#inv-tenant', 'demo-a', 'change');
    fixture.detectChanges();
    expect(submit.disabled).toBe(false);

    type(root, '#inv-role', 'Admin', 'change');
    fixture.detectChanges();
    expect(root.querySelector('#inv-tenant')).toBeNull();
  });
});
