import { TestBed } from '@angular/core/testing';
import { stubLocalStorage } from '../../../testing/storage';
import { toProjects } from './to-projects';
import { TenantService } from './tenant.service';

describe('TenantService', () => {
  beforeEach(() => stubLocalStorage());

  afterEach(() => vi.unstubAllGlobals());

  it('arranca con el primer cliente y recuerda la selección', () => {
    const first = TestBed.inject(TenantService);
    expect(first.current()).toBe('demo-a');

    first.select('demo-b');
    expect(first.current()).toBe('demo-b');
    expect(localStorage.getItem('radar.tenant')).toBe('demo-b');
  });

  it('ignora un cliente guardado que ya no existe', () => {
    localStorage.setItem('radar.tenant', 'desconocido');
    expect(TestBed.inject(TenantService).current()).toBe('demo-a');
  });

  it('al cambiar de proyecto, el cliente pasa a ser uno de ese proyecto', () => {
    const service = TestBed.inject(TenantService);
    service.setProjects([
      { code: 'radar-dev-local', name: 'Radar', tenants: [{ code: 'demo-a', name: 'A' }] },
      { code: 'ihub-ai', name: 'iHub AI', tenants: [{ code: 'aenza', name: 'Aenza' }] },
    ]);

    service.selectProject('ihub-ai');

    expect(service.project()).toBe('ihub-ai');
    expect(service.current()).toBe('aenza');
    expect(service.tenants().map((t) => t.code)).toEqual(['aenza']);
    expect(localStorage.getItem('radar.project')).toBe('ihub-ai');
  });

  it('corrige la selección cuando el proyecto elegido ya no existe', () => {
    const service = TestBed.inject(TenantService);
    service.setProjects([
      { code: 'radar-dev-local', name: 'Radar', tenants: [{ code: 'demo-a', name: 'A' }] },
      { code: 'spots', name: 'Spots', tenants: [] },
    ]);
    service.selectProject('spots');
    expect(service.current()).toBeNull();

    service.setProjects([
      { code: 'radar-dev-local', name: 'Radar', tenants: [{ code: 'demo-a', name: 'A' }] },
    ]);

    expect(service.project()).toBe('radar-dev-local');
    expect(service.current()).toBe('demo-a');
  });

  it('con «El último que usé» el cliente guardado cuenta como elegido; sin él, se elige cada vez', () => {
    sessionStorage.clear();
    localStorage.setItem('radar.tenant', 'demo-a');
    expect(TestBed.inject(TenantService).picked()).toBe(false);

    TestBed.resetTestingModule();
    localStorage.setItem('radar.context.remember', '1');
    expect(TestBed.inject(TenantService).picked()).toBe(true);
  });

  it('abre el cliente de un enlace solo si el usuario tiene acceso a él', () => {
    sessionStorage.clear();
    const service = TestBed.inject(TenantService);
    service.setProjects([
      { code: 'radar-dev-local', name: 'Radar', tenants: [{ code: 'demo-a', name: 'A' }] },
      { code: 'ihub-ai', name: 'iHub AI', tenants: [{ code: 'aenza', name: 'Aenza' }] },
    ]);

    service.adopt('ajeno');
    expect(service.current()).toBe('demo-a');
    expect(service.picked()).toBe(false);

    service.adopt('aenza');
    expect(service.project()).toBe('ihub-ai');
    expect(service.current()).toBe('aenza');
    expect(service.picked()).toBe(true);
  });

  it('recuerda los contextos elegidos antes, sin el actual ni los que ya no existen', () => {
    sessionStorage.clear();
    const service = TestBed.inject(TenantService);
    service.setProjects([
      {
        code: 'radar-dev-local',
        name: 'Radar',
        tenants: [
          { code: 'demo-a', name: 'A' },
          { code: 'demo-b', name: 'B' },
        ],
      },
      { code: 'ihub-ai', name: 'iHub AI', tenants: [{ code: 'aenza', name: 'Aenza' }] },
    ]);

    service.pick('radar-dev-local', 'demo-a');
    expect(service.recents()).toEqual([]);
    service.pick('ihub-ai', 'aenza');
    service.pick('radar-dev-local', 'demo-b');

    expect(service.recents()).toEqual([
      { project: 'ihub-ai', tenant: 'aenza' },
      { project: 'radar-dev-local', tenant: 'demo-a' },
    ]);
    service.setProjects([
      { code: 'radar-dev-local', name: 'Radar', tenants: [{ code: 'demo-b', name: 'B' }] },
    ]);
    expect(service.recents()).toEqual([]);

    TestBed.resetTestingModule();
    expect(JSON.parse(localStorage.getItem('radar.context.recent')!)).toHaveLength(2);
  });

  it('ignora recientes guardados con otro formato', () => {
    localStorage.setItem('radar.context.recent', '{"x":1}');
    expect(TestBed.inject(TenantService).recents()).toEqual([]);
  });

  it('de la administración salen solo lo activo, con el color de la aplicación y el logo del cliente', () => {
    const link = (code: string, isActive = true) => ({
      code,
      name: code.toUpperCase(),
      isActive,
      sources: [],
    });
    const projects = toProjects(
      [
        {
          id: '1',
          code: 'ihub-ai',
          name: 'iHub AI',
          color: 'plum',
          isActive: true,
          tenants: [link('aenza'), link('old', false)],
        },
        { id: '2', code: 'spots', name: 'Spots', isActive: false, tenants: [] },
      ],
      [
        {
          id: 't',
          code: 'aenza',
          name: 'AENZA',
          isActive: true,
          applications: ['ihub-ai'],
          logoVersion: 'v1',
        },
      ],
    );

    expect(projects).toEqual([
      {
        code: 'ihub-ai',
        name: 'iHub AI',
        color: 'plum',
        tenants: [{ code: 'aenza', name: 'AENZA', logoVersion: 'v1' }],
      },
    ]);
  });
});
