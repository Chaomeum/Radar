import { FechaPipe } from '../../core/format/radar-date';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import '../../core/api/admin-error-messages';
import { AuthService } from '../../core/auth/auth.service';
import { DirtyGuard } from '../../core/ui/dirty-guard';
import { ErrorBanner } from '../../core/ui/error-banner';
import { Dialog, EmptyState, FilterBar, FilterDrawer, FilterField, Icon } from '../../shared/ui';
import {
  PageHeader,
  Pager,
  SearchBox,
  Toolbar,
  activeFilters,
  rangeLabel as formatRange,
} from '../../shared/ui';
import type { SourceAdmin, SourceInfo, SubjectType } from '../../entities/radar.models';
import { SOURCE_CATEGORY } from '../../entities/labels';
import { countryName } from '../../entities/countries';
import { sourceParameters } from '../../entities/source-parameters';
import { appliesTo } from '../../entities/source-applicability';
import { fromAdmin, isInternational } from './sources-catalogue';
import { SourcePanel } from './source-panel';

type SortKey = 'name' | 'scope' | 'category' | 'cache' | 'updatedAt';

/** Catálogo de fuentes: elegir las del cliente; el detalle y sus acciones se abren en el panel lateral. */
@Component({
  selector: 'app-sources-page',
  imports: [
    FechaPipe,
    ErrorBanner,
    PageHeader,
    EmptyState,
    FilterBar,
    FilterDrawer,
    FilterField,
    Icon,
    Pager,
    Dialog,
    SearchBox,
    Toolbar,
    SourcePanel,
  ],
  templateUrl: './sources-page.html',
  styleUrl: './sources-page.scss',
})
export class SourcesPage implements OnInit {
  private readonly api = inject(RadarApi);
  /** Editar, deshabilitar y eliminar del catálogo exige Sources.Manage: el operador solo elige fuentes. */
  protected readonly canManage = !inject(AuthService).isOperator();

  protected readonly columns: { key: SortKey; label: string }[] = [
    { key: 'name', label: 'Fuente' },
    { key: 'scope', label: 'Ámbito y datos de consulta' },
    { key: 'category', label: 'Categoría' },
    { key: 'cache', label: 'Caché' },
    { key: 'updatedAt', label: 'Actualizada' },
  ];
  protected readonly sources = signal<SourceInfo[]>([]);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly query = signal('');
  protected readonly scope = signal('');
  protected readonly categoryFilter = signal('');
  protected readonly selection = signal('');
  protected readonly subjectFilter = signal('');
  protected readonly sortKey = signal<SortKey>('name');
  protected readonly sortAsc = signal(true);
  protected readonly page = signal(0);
  protected readonly pageSize = signal(20);
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly error = signal<UiError | null>(null);
  private readonly openCode = signal<string | null>(null);
  protected readonly opened = computed(
    () => this.sources().find((s) => s.code === this.openCode()) ?? null,
  );
  private readonly original = signal<ReadonlySet<string>>(new Set());

  constructor() {
    inject(DirtyGuard).register(() => this.dirty(), inject(DestroyRef));
  }

  protected readonly dirty = computed(() => {
    const a = this.selected();
    const b = this.original();
    return a.size !== b.size || [...a].some((code) => !b.has(code));
  });

  protected readonly categories = computed(() =>
    [...new Set(this.sources().map((s) => s.category))].sort(),
  );

  protected readonly filtered = computed(() => {
    const q = this.query().trim().toLowerCase();
    const scope = this.scope();
    const category = this.categoryFilter();
    const selection = this.selection();
    const subject = this.subjectFilter();
    const chosen = this.selected();
    const key = this.sortKey();
    const direction = this.sortAsc() ? 1 : -1;
    const rows = this.sources().filter(
      (s) =>
        (!q ||
          `${s.name} ${s.code} ${s.description} ${sourceParameters(s).key}`
            .toLowerCase()
            .includes(q)) &&
        (!scope || (scope === 'international') === isInternational(s)) &&
        (!category || s.category === category) &&
        (!subject || s.subjectTypes.includes(subject as SubjectType)) &&
        (!selection || (selection === 'chosen') === chosen.has(s.code)),
    );
    return rows.sort((a, b) => direction * this.compare(a, b, key));
  });

  protected readonly pageCount = computed(() =>
    Math.max(1, Math.ceil(this.filtered().length / this.pageSize())),
  );
  protected readonly pageRows = computed(() => {
    const start = Math.min(this.page(), this.pageCount() - 1) * this.pageSize();
    return this.filtered().slice(start, start + this.pageSize());
  });
  protected readonly allPageSelected = computed(
    () =>
      this.pageRows().some((s) => s.isActive !== false) &&
      this.pageRows().every((s) => s.isActive === false || this.selected().has(s.code)),
  );
  protected readonly rangeLabel = computed(() =>
    formatRange(
      Math.min(this.page(), this.pageCount() - 1) * this.pageSize(),
      this.pageSize(),
      this.filtered().length,
      'resultados',
    ),
  );
  ngOnInit(): void {
    void this.load();
  }

  protected setQuery(value: string): void {
    this.query.set(value);
    this.page.set(0);
  }

  protected setScope(value: string): void {
    this.scope.set(value);
    this.page.set(0);
  }

  protected setCategory(value: string): void {
    this.categoryFilter.set(value);
    this.page.set(0);
  }

  protected setSelection(value: string): void {
    this.selection.set(value);
    this.page.set(0);
  }

  protected setSubject(value: string): void {
    this.subjectFilter.set(value);
    this.page.set(0);
  }

  protected readonly activeCount = computed(() =>
    activeFilters([this.scope(), this.categoryFilter(), this.selection(), this.subjectFilter()]),
  );

  protected clear(): void {
    this.scope.set('');
    this.categoryFilter.set('');
    this.selection.set('');
    this.subjectFilter.set('');
    this.page.set(0);
  }

  protected setPageSize(value: number): void {
    this.pageSize.set(value);
    this.page.set(0);
  }

  protected goTo(page: number): void {
    this.page.set(Math.min(Math.max(page, 0), this.pageCount() - 1));
  }

  protected sortBy(key: SortKey): void {
    if (this.sortKey() === key) {
      this.sortAsc.update((asc) => !asc);
    } else {
      this.sortKey.set(key);
      this.sortAsc.set(true);
    }
    this.page.set(0);
  }

  protected ariaSort(key: SortKey): 'ascending' | 'descending' | 'none' {
    return this.sortKey() !== key ? 'none' : this.sortAsc() ? 'ascending' : 'descending';
  }

  protected toggle(code: string): void {
    const next = new Set(this.selected());
    if (!next.delete(code)) {
      next.add(code);
    }
    this.selected.set(next);
    this.saved.set(false);
  }

  protected togglePage(): void {
    const next = new Set(this.selected());
    const all = this.allPageSelected();
    for (const s of this.pageRows()) {
      if (s.isActive === false) {
        continue;
      }
      if (all) {
        next.delete(s.code);
      } else {
        next.add(s.code);
      }
    }
    this.selected.set(next);
    this.saved.set(false);
  }

  protected async save(): Promise<void> {
    this.saving.set(true);
    this.error.set(null);
    try {
      this.apply(await this.api.saveTenantSources([...this.selected()]));
      this.saved.set(true);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.saving.set(false);
    }
  }

  protected scopeLabel(source: SourceInfo): string {
    return isInternational(source) ? 'Internacional' : countryName(source.country);
  }

  protected readonly appliesTo = appliesTo;
  protected readonly parameters = sourceParameters;

  protected categoryLabel(category: SourceInfo['category']): string {
    return SOURCE_CATEGORY[category] ?? category;
  }

  private compare(a: SourceInfo, b: SourceInfo, key: SortKey): number {
    switch (key) {
      case 'cache':
        return a.cacheTtlHours - b.cacheTtlHours;
      case 'updatedAt':
        return a.updatedAt.localeCompare(b.updatedAt);
      case 'scope':
        return (
          Number(isInternational(a)) - Number(isInternational(b)) ||
          this.scopeLabel(a).localeCompare(this.scopeLabel(b)) ||
          a.name.localeCompare(b.name)
        );
      case 'category':
        return (
          this.categoryLabel(a.category).localeCompare(this.categoryLabel(b.category)) ||
          a.name.localeCompare(b.name)
        );
      default:
        return a.name.localeCompare(b.name);
    }
  }

  protected open(source: SourceInfo): void {
    this.openCode.set(source.code);
  }

  protected close(): void {
    this.openCode.set(null);
  }

  /** The panel changed the source: refresh its row; a disabled source can no longer be chosen. */
  protected changed(source: SourceInfo): void {
    this.sources.update((all) => all.map((s) => (s.code === source.code ? source : s)));
    if (source.isActive === false) {
      this.forget(source.code);
    }
  }

  protected removed(code: string): void {
    this.openCode.set(null);
    this.sources.update((all) => all.filter((s) => s.code !== code));
    this.forget(code);
  }

  private forget(code: string): void {
    const without = (chosen: ReadonlySet<string>) => new Set([...chosen].filter((c) => c !== code));
    this.selected.update(without);
    this.original.update(without);
  }
  protected retry(): void {
    this.error.set(null);
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      const active = await this.api.sources();
      this.apply(active);
      const admin = this.canManage
        ? await this.api.adminSources().catch(() => [] as SourceAdmin[])
        : [];
      const known = new Set(active.map((s) => s.code));
      const inactive = admin
        .filter((s) => !s.isActive && !known.has(s.code))
        .map((s) => fromAdmin(s));
      if (inactive.length) {
        this.sources.update((all) => [...all, ...inactive]);
      }
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }

  private apply(sources: SourceInfo[]): void {
    const chosen = new Set(sources.filter((s) => s.selected).map((s) => s.code));
    this.sources.set(sources);
    this.selected.set(chosen);
    this.original.set(chosen);
  }
}
