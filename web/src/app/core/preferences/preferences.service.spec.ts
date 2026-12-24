import { TestBed } from '@angular/core/testing';
import { stubLocalStorage } from '../../../testing/storage';
import { PreferencesService } from './preferences.service';

function systemDark(matches: boolean) {
  vi.stubGlobal('matchMedia', () => ({
    matches,
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
  }));
}

describe('PreferencesService', () => {
  beforeEach(() => stubLocalStorage());

  afterEach(() => {
    vi.unstubAllGlobals();
    delete document.documentElement.dataset['theme'];
  });

  it('sin preferencia sigue al sistema y lo aplica en <html>', () => {
    systemDark(true);
    const prefs = TestBed.inject(PreferencesService);
    TestBed.tick();

    expect(prefs.theme()).toBe('system');
    expect(document.documentElement.dataset['theme']).toBe('dark');
  });

  it('el tema elegido se aplica y se recuerda en este navegador', () => {
    systemDark(true);
    TestBed.inject(PreferencesService).setTheme('light');
    TestBed.tick();

    expect(document.documentElement.dataset['theme']).toBe('light');
    expect(localStorage.getItem('radar.theme')).toBe('light');

    TestBed.resetTestingModule();
    expect(TestBed.inject(PreferencesService).theme()).toBe('light');
  });

  it('ignora un tema guardado que no existe', () => {
    localStorage.setItem('radar.theme', 'sepia');
    expect(TestBed.inject(PreferencesService).theme()).toBe('system');
  });

  it('«El último que usé» se guarda y al desactivarlo se borra', () => {
    const prefs = TestBed.inject(PreferencesService);

    prefs.setRememberContext(true);
    expect(localStorage.getItem('radar.context.remember')).toBe('1');

    prefs.setRememberContext(false);
    expect(localStorage.getItem('radar.context.remember')).toBeNull();
  });
});
