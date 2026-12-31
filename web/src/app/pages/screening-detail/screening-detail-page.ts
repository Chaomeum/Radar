import { repeatScreening, SCOPE_LABEL } from './repeat-screening';
import { CoverageNote, coverage, identityNote } from './coverage-note';
import { HttpErrorResponse } from '@angular/common/http';
import {
  Component,
  DestroyRef,
  OnInit,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { countryName } from '../../entities/countries';
import {
  type MergedFinding,
  countBySeverity,
  mergeByNote,
  sortBySeverity,
  topSeverity,
} from './findings-priority';
import { IdempotencyKeys } from '../../core/api/idempotency-keys';
import { MAX_POLL_INTERVAL_MS, POLL_INTERVAL_MS, nextPollDelay } from '../../core/api/polling';
import {
  RadarApi,
  type UiError,
  errorMessage,
  isPermanentError,
  uiError,
} from '../../core/api/radar-api';
import { FechaPipe } from '../../core/format/radar-date';
import { ConfirmService } from '../../core/ui/confirm.service';
import { PortalFlags } from '../../core/config/portal-flags';
import { HelpTemplate } from '../../core/help/help-template';
import { HelpService } from '../../core/help/help.service';
import { RELEVANCE_HINT, formatRelevance } from '../../entities/relevance';
import { RiskLegend } from './risk-legend';
import { ApplicabilityNote } from './applicability-note';
import { ErrorBanner } from '../../core/ui/error-banner';
import { Pager, PagingState, ReportDownload } from '../../shared/ui';
import { diagnosisText, searchErrorText, stepDetail, stepName } from '../../core/api/search-text';
import type {
  Evidence,
  Finding,
  RiskCategory,
  Screening,
  ScreeningResults,
  SourceOutcome,
} from '../../entities/radar.models';
import {
  INVOLVEMENT,
  RISK_LEVEL,
  SCREENING_STATUS,
  SEARCH_STATUS,
  SEVERITY,
  SOURCE_CATEGORY,
  EXECUTION_PROFILE,
  SUBJECT_TYPE,
  evidenceFileName,
  isInProgress,
  label,
  tone,
} from '../../entities/labels';

export { MAX_POLL_INTERVAL_MS, POLL_INTERVAL_MS };

const STEP_LABELS: Record<string, string> = {
  Done: 'Listo',
  Active: 'En curso',
  Pending: 'Pendiente',
  Failed: 'Con error',
  Skipped: 'Omitida',
};
const STEP_TONES: Record<string, string> = { Done: 'success', Active: 'info', Failed: 'alert' };
const EVIDENCE_KINDS: Record<string, string> = {
  html: 'Página (HTML)',
  pdf: 'Documento PDF',
  png: 'Captura de pantalla',
  screenshot: 'Captura de pantalla',
  json: 'Datos (JSON)',
};

@Component({
  selector: 'app-screening-detail-page',
  imports: [
    RouterLink,
    FechaPipe,
    ErrorBanner,
    HelpTemplate,
    Pager,
    ReportDownload,
    RiskLegend,
    ApplicabilityNote,
    CoverageNote,
  ],
  templateUrl: './screening-detail-page.html',
  styleUrl: './screening-detail-page.scss',
})
export class ScreeningDetailPage implements OnInit {
  protected readonly countryName = countryName;
  readonly id = input.required<string>();

  private readonly api = inject(RadarApi);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly confirm = inject(ConfirmService);
  private readonly idempotency = new IdempotencyKeys();

  protected readonly requerying = signal(false);
  protected readonly screening = signal<Screening | null>(null);
  protected readonly results = signal<ScreeningResults | null>(null);
  protected readonly categories = signal<Record<string, RiskCategory>>({});
  protected readonly sourceNames = signal<Record<string, string>>({});
  protected readonly error = signal<UiError | null>(null);
  protected readonly cancelling = signal(false);
  protected readonly help = inject(HelpService);
  protected readonly downloading = signal<ReadonlySet<string>>(new Set());
  protected readonly downloadErrors = signal<Record<string, string>>({});

  protected readonly legendCategories = computed(() => Object.values(this.categories()));
  protected readonly showEvidenceAndFollowUp = inject(PortalFlags).showEvidenceAndFollowUp;
  protected readonly formatRelevance = formatRelevance;
  protected readonly relevanceHint = RELEVANCE_HINT;
  protected readonly inProgress = computed(() => isInProgress(this.screening()?.status));
  protected readonly subject = computed(() => this.results()?.subjects[0] ?? null);
  protected readonly assessment = computed(() => coverage(this.screening(), this.subject()));
  protected readonly searchesByOutcome = computed(() => this.assessment().items);
  protected readonly requiresReview = computed(() => this.assessment().requiresReview);

  protected readonly severityCounts = computed(() =>
    countBySeverity((this.subject()?.sources ?? []).flatMap((o) => this.outcomeFindings(o))),
  );
  /** Las fuentes con hallazgos más graves van primero; el resto conserva su orden. */
  protected readonly prioritised = computed(() =>
    [...this.searchesByOutcome()].sort(
      (a, b) =>
        topSeverity(this.outcomeFindings(b.outcome)) - topSeverity(this.outcomeFindings(a.outcome)),
    ),
  );
  protected readonly sortFindings = sortBySeverity;
  protected readonly paging = new PagingState();
  protected readonly sourcesPage = computed(() =>
    this.paging.view('sources', this.searchesByOutcome(), 'fuentes'),
  );

  private timer: ReturnType<typeof setTimeout> | null = null;
  private destroyed = false;
  private failures = 0;
  private pausedFor: string | null = null;

  ngOnInit(): void {
    const resume = () => {
      const id = this.pausedFor;
      if (!document.hidden && id !== null) {
        this.pausedFor = null;
        void this.refresh(id);
      }
    };
    document.addEventListener('visibilitychange', resume);
    this.destroyRef.onDestroy(() => {
      this.destroyed = true;
      this.stopTimer();
      document.removeEventListener('visibilitychange', resume);
    });
    void this.api
      .riskCategories()
      .then((list) => this.categories.set(Object.fromEntries(list.map((c) => [c.code, c]))))
      .catch(() => undefined);
    void this.api
      .sources()
      .then((list) => this.sourceNames.set(Object.fromEntries(list.map((s) => [s.code, s.name]))))
      .catch(() => undefined);
  }

  /** Nombre de la fuente; el resultado solo existe al terminar, así que se cae al catálogo y al código. */
  protected sourceLabel(item: {
    search: { source: string };
    outcome: SourceOutcome | null;
  }): string {
    return item.outcome?.sourceName ?? this.sourceNames()[item.search.source] ?? item.search.source;
  }

  constructor() {
    // El router reutiliza la página al cambiar de :id (por ejemplo tras volver a consultar).
    effect(() => {
      const id = this.id();
      untracked(() => {
        this.stopTimer();
        this.failures = 0;
        this.pausedFor = null;
        this.screening.set(null);
        this.results.set(null);
        void this.refresh(id);
      });
    });
  }

  protected async cancel(): Promise<void> {
    const id = this.id();
    if (!id || this.cancelling()) {
      return;
    }
    const confirmed = await this.confirm.ask({
      title: 'Cancelar la búsqueda',
      message: `Se dejará de consultar las fuentes pendientes de la búsqueda de ${this.screening()?.subject.name ?? 'este sujeto'}. Las que ya respondieron conservan su resultado.`,
      confirmLabel: 'Cancelar búsqueda',
      cancelLabel: 'Seguir esperando',
    });
    if (!confirmed) {
      return;
    }
    this.cancelling.set(true);
    this.error.set(null);
    try {
      const cancelled = await this.api.cancelScreening(id);
      if (id !== this.id()) return;
      this.screening.set(cancelled);
      const results = await this.api.results(id);
      if (id === this.id()) this.results.set(results);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.cancelling.set(false);
    }
  }

  protected readonly scopeLabel = SCOPE_LABEL;

  protected async requery(): Promise<void> {
    const screening = this.screening();
    const subject = screening?.subject;
    if (!screening || !subject || this.requerying()) {
      return;
    }
    this.requerying.set(true);
    this.error.set(null);
    try {
      const request = repeatScreening(screening);
      const created = await this.api.createScreening(request, this.idempotency.keyFor(request));
      this.idempotency.release();
      await this.router.navigate(['/busquedas', created.id]);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.requerying.set(false);
    }
  }

  protected statusLabel = (s: string) => label(SCREENING_STATUS, s);
  protected statusTone = (s: string) => tone(SCREENING_STATUS, s);
  protected searchLabel = (s: string) => label(SEARCH_STATUS, s);
  protected searchTone = (s: string) => tone(SEARCH_STATUS, s);
  protected subjectTypeLabel = (s: string) => (SUBJECT_TYPE as Record<string, string>)[s] ?? s;
  protected profileLabel = (s: string) => label(EXECUTION_PROFILE, s);
  protected stepLabel = (s: string) => STEP_LABELS[s] ?? s;
  protected stepName = stepName;
  protected stepDetail = stepDetail;
  protected searchError = searchErrorText;
  protected diagnosis = diagnosisText;
  protected stepTone = (s: string) => STEP_TONES[s] ?? '';
  protected riskLabel = (s: string) => label(RISK_LEVEL, s);
  protected riskTone = (s: string) => tone(RISK_LEVEL, s);
  protected severityLabel = (s: string | null) => label(SEVERITY, s);
  protected severityTone = (s: string | null) => tone(SEVERITY, s);
  protected involvementLabel = (s: string | null) => label(INVOLVEMENT, s);
  protected categoryOf = (code: string) =>
    SOURCE_CATEGORY[code as keyof typeof SOURCE_CATEGORY] ?? code;

  protected riskCategoryName(code: string | null): string {
    return code ? (this.categories()[code]?.name ?? code.replace(/([a-z])([A-Z])/g, '$1 $2')) : '—';
  }

  protected identityNote = identityNote;

  protected findingText(f: Finding): string {
    return f.description ?? f.criterion ?? f.matchedName ?? '—';
  }

  protected matchCount(item: { outcome: SourceOutcome | null }): number {
    return this.outcomeFindings(item.outcome).length;
  }

  protected outcomeFindings(outcome: SourceOutcome | null): MergedFinding[] {
    return mergeByNote(outcome?.result?.findings ?? []);
  }

  protected readonly mergeFindings = mergeByNote;

  /** Enlace a la fuente para el control de calidad manual: la evidencia o el primer hallazgo con enlace. */
  protected sourceLink(outcome: SourceOutcome | null): string | null {
    const result = outcome?.result;
    return (
      result?.evidences.find((e) => e.sourceUrl)?.sourceUrl ??
      result?.findings.find((f) => f.url)?.url ??
      null
    );
  }

  protected evidenceCount(item: { outcome: SourceOutcome | null }): number {
    return item.outcome?.result?.evidences.length ?? 0;
  }

  protected evidenceKind = (kind: string) => EVIDENCE_KINDS[kind.toLowerCase()] ?? kind;
  protected shortHash = (hash: string | null) => (hash ? hash.slice(0, 12) : '—');

  /** Descarga la evidencia con el token de la sesión (un enlace simple no lo enviaría). */
  protected async download(evidence: Evidence): Promise<void> {
    if (this.downloading().has(evidence.id)) {
      return;
    }
    this.downloading.update((set) => new Set(set).add(evidence.id));
    this.downloadErrors.update(({ [evidence.id]: _removed, ...rest }) => rest);
    try {
      const blob = await this.api.evidence(evidence.id);
      const url = URL.createObjectURL(blob);
      const anchor = document.createElement('a');
      anchor.href = url;
      anchor.download = evidenceFileName(evidence.kind, evidence.id);
      anchor.click();
      URL.revokeObjectURL(url);
    } catch (e) {
      const message =
        e instanceof HttpErrorResponse && e.status === 404
          ? 'La evidencia ya no está disponible (puede haber vencido). Vuelve a consultar la fuente para generarla de nuevo.'
          : `No se pudo descargar la evidencia. ${errorMessage(e)}`;
      this.downloadErrors.update((errors) => ({ ...errors, [evidence.id]: message }));
    } finally {
      this.downloading.update((set) => {
        const next = new Set(set);
        next.delete(evidence.id);
        return next;
      });
    }
  }

  private async refresh(id: string): Promise<void> {
    try {
      const screening = await this.api.screening(id);
      if (id !== this.id()) {
        return;
      }
      this.screening.set(screening);
      if (!isInProgress(screening.status)) {
        const results = await this.api.results(id);
        if (id !== this.id()) return;
        this.results.set(results);
      }
      this.error.set(null);
      this.failures = 0;
    } catch (e) {
      if (id !== this.id()) {
        return;
      }
      this.error.set(uiError(e));
      // Un 4xx (404, 403, 401…) no cambia solo: se deja de consultar y el usuario decide si reintenta.
      if (isPermanentError(e)) {
        return;
      }
      this.failures++;
    }
    this.schedule(id);
  }

  protected retry(): void {
    this.stopTimer();
    this.failures = 0;
    void this.refresh(this.id());
  }

  private schedule(id: string): void {
    if (this.destroyed || !(this.screening() === null || isInProgress(this.screening()?.status))) {
      return;
    }
    this.timer = setTimeout(() => this.tick(id), nextPollDelay(this.failures));
  }

  /** Una pestaña oculta no consulta; retoma al volver a verse. */
  private tick(id: string): void {
    this.timer = null;
    if (document.hidden) {
      this.pausedFor = id;
      return;
    }
    void this.refresh(id);
  }

  private stopTimer(): void {
    if (this.timer) {
      clearTimeout(this.timer);
      this.timer = null;
    }
  }
}
