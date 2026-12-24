import { TestBed } from '@angular/core/testing';
import { PortalFlags } from './portal-flags';

describe('PortalFlags', () => {
  const serve = (body: unknown) =>
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ json: () => Promise.resolve(body) }));

  afterEach(() => vi.unstubAllGlobals());

  it('oculta Evidencia y Seguimiento por defecto', () => {
    expect(TestBed.inject(PortalFlags).showEvidenceAndFollowUp()).toBe(false);
  });

  it('los muestra cuando config.json trae showEvidenceAndFollowUp en true', async () => {
    serve({ showEvidenceAndFollowUp: true });
    const flags = TestBed.inject(PortalFlags);
    await flags.load();
    expect(flags.showEvidenceAndFollowUp()).toBe(true);
  });

  it('acepta "true" como texto y trata cualquier otro valor o un error como apagado', async () => {
    const flags = TestBed.inject(PortalFlags);
    serve({ showEvidenceAndFollowUp: 'true' });
    await flags.load();
    expect(flags.showEvidenceAndFollowUp()).toBe(true);

    serve({ showEvidenceAndFollowUp: 'false' });
    await flags.load();
    expect(flags.showEvidenceAndFollowUp()).toBe(false);

    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('sin red')));
    await flags.load();
    expect(flags.showEvidenceAndFollowUp()).toBe(false);
  });

  it('acepta enlaces https: y mailto: para Ayuda y Comentarios y descarta el resto', async () => {
    const flags = TestBed.inject(PortalFlags);
    serve({ helpUrl: 'https://ayuda.example/radar', feedbackUrl: 'mailto:radar@example.com' });
    await flags.load();
    expect(flags.helpUrl()).toBe('https://ayuda.example/radar');
    expect(flags.feedbackUrl()).toBe('mailto:radar@example.com');

    serve({ helpUrl: 'javascript:alert(1)', feedbackUrl: '' });
    await flags.load();
    expect(flags.helpUrl()).toBeNull();
    expect(flags.feedbackUrl()).toBeNull();

    serve({ helpUrl: 'http://ayuda.example', feedbackUrl: '/relativo' });
    await flags.load();
    expect(flags.helpUrl()).toBeNull();
    expect(flags.feedbackUrl()).toBeNull();
  });
});
