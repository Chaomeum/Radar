import { Injectable, computed, signal } from '@angular/core';
import { environment } from '../../../environments/environment';
import { REMEMBER_CONTEXT_KEY } from '../preferences/preferences.service';

const TENANT_KEY = 'radar.tenant';
const PROJECT_KEY = 'radar.project';
const PICKED_KEY = 'radar.picked';
const RECENT_KEY = 'radar.context.recent';
const RECENT_MAX = 3;

export interface TenantOption {
  code: string;
  name: string;
  /** Versión del logo del cliente; sin ella se ve su sello. */
  logoVersion?: string | null;
}

/** Un proyecto (aplicación que consume Radar) con los clientes por los que actúa. */
export interface ProjectOption {
  code: string;
  name: string;
  /** Tapa elegida por el administrador; sin ella sale del código. */
  color?: string | null;
  tenants: TenantOption[];
}

/** Un contexto de trabajo: aplicación y cliente. */
export interface ContextRef {
  project: string;
  tenant: string;
}

const isContextRef = (value: unknown): value is ContextRef =>
  typeof (value as ContextRef)?.project === 'string' &&
  typeof (value as ContextRef)?.tenant === 'string';

function readRecent(): ContextRef[] {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem(RECENT_KEY) ?? '[]');
    return Array.isArray(parsed) ? parsed.filter(isContextRef) : [];
  } catch {
    return [];
  }
}

@Injectable({ providedIn: 'root' })
export class TenantService {
  readonly devAuth = environment.devAuth;
  readonly projects = signal<ProjectOption[]>(this.seed());
  readonly project = signal<string | null>(this.initialProject(this.projects()));
  readonly tenants = computed(
    () => this.projects().find((p) => p.code === this.project())?.tenants ?? [],
  );
  readonly current = signal<string | null>(this.initialTenant(this.tenants()));
  readonly projectName = computed(
    () => this.projects().find((p) => p.code === this.project())?.name ?? this.project(),
  );
  readonly currentName = computed(
    () => this.tenants().find((t) => t.code === this.current())?.name ?? this.current(),
  );

  /**
   * El administrador de EY ya eligió con qué cliente trabajar en esta sesión del navegador. Con «Recordar el último»
   * (Configuración) vale el último cliente guardado.
   */
  readonly picked = signal(
    sessionStorage.getItem(PICKED_KEY) === '1' ||
      (localStorage.getItem(REMEMBER_CONTEXT_KEY) === '1' && !!localStorage.getItem(TENANT_KEY)),
  );

  private readonly recentRefs = signal<ContextRef[]>(readRecent());
  /** Últimos contextos usados en este navegador, sin el actual ni los que ya no están disponibles. */
  readonly recents = computed(() =>
    this.recentRefs()
      .filter(
        (r) =>
          (r.project !== this.project() || r.tenant !== this.current()) &&
          this.projects().some(
            (p) => p.code === r.project && p.tenants.some((t) => t.code === r.tenant),
          ),
      )
      .slice(0, RECENT_MAX),
  );

  /** Sube cada vez que quien usa el portal cambia de proyecto o de cliente (no al abrir un enlace ni al cargar). */
  readonly switches = signal(0);

  /** Elección explícita (landing de clientes, selector de contexto): fija proyecto y cliente a la vez. */
  pick(project: string, tenant: string, announce = true): void {
    this.change(announce, () => {
      this.project.set(project);
      localStorage.setItem(PROJECT_KEY, project);
      this.apply(tenant);
    });
  }

  select(code: string): void {
    this.change(true, () => this.apply(code));
  }

  /** Cambia de proyecto; el cliente pasa a ser uno de los de ese proyecto. */
  selectProject(code: string): void {
    this.change(true, () => {
      this.project.set(code);
      localStorage.setItem(PROJECT_KEY, code);
      this.picked.set(true);
      sessionStorage.setItem(PICKED_KEY, '1');
      this.current.set(this.initialTenant(this.tenants()));
    });
  }

  private change(announce: boolean, apply: () => void): void {
    const key = () => `${this.project()}/${this.current()}`;
    const before = key();
    this.remember();
    apply();
    if (announce && before !== key()) {
      this.switches.update((n) => n + 1);
    }
  }
  private apply(code: string): void {
    this.picked.set(true);
    sessionStorage.setItem(PICKED_KEY, '1');
    this.current.set(code);
    localStorage.setItem(TENANT_KEY, code);
  }

  /** Guarda el contexto que se deja como reciente; el que aún no se eligió (valor por defecto) no cuenta. */
  private remember(): void {
    const project = this.project();
    const tenant = this.current();
    if (!this.picked() || !project || !tenant) {
      return;
    }
    const next = [
      { project, tenant },
      ...this.recentRefs().filter((r) => r.project !== project || r.tenant !== tenant),
    ].slice(0, RECENT_MAX + 1);
    this.recentRefs.set(next);
    localStorage.setItem(RECENT_KEY, JSON.stringify(next));
  }

  /** Abre el cliente que trae un enlace (p. ej. del correo) si el usuario tiene acceso a él; si no, no cambia nada. */
  adopt(code: string | null): void {
    const has = (p: ProjectOption) => p.tenants.some((t) => t.code === code);
    const project =
      this.projects().find((p) => p.code === this.project() && has(p)) ?? this.projects().find(has);
    if (code && project) {
      this.pick(project.code, code, false);
    }
  }

  /** Reemplaza los proyectos con sus clientes (por ejemplo, tras administrarlos) y corrige las selecciones que ya no existan. */
  setProjects(projects: ProjectOption[]): void {
    this.projects.set(projects);
    if (!projects.some((p) => p.code === this.project())) {
      this.project.set(this.initialProject(projects));
    }
    if (!this.tenants().some((t) => t.code === this.current())) {
      this.current.set(this.initialTenant(this.tenants()));
    }
  }

  private seed(): ProjectOption[] {
    const dev = this.devAuth;
    return dev ? [{ code: dev.application, name: dev.application, tenants: [...dev.tenants] }] : [];
  }

  private initialProject(projects: ProjectOption[]): string | null {
    const stored = localStorage.getItem(PROJECT_KEY);
    if (stored && projects.some((p) => p.code === stored)) {
      return stored;
    }
    return (
      projects.find((p) => p.code === this.devAuth?.application)?.code ?? projects[0]?.code ?? null
    );
  }

  private initialTenant(tenants: TenantOption[]): string | null {
    const stored = localStorage.getItem(TENANT_KEY);
    if (stored && tenants.some((t) => t.code === stored)) {
      return stored;
    }
    return tenants[0]?.code ?? null;
  }
}
