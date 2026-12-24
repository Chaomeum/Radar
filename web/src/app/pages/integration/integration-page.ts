import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { ErrorBanner } from '../../core/ui/error-banner';
import type { ApplicationAdmin, LinkedTenant } from '../../entities/radar.models';
import { environment } from '../../../environments/environment';
import { Pager, PagingState } from '../../shared/ui';

type SampleKey = 'create' | 'status' | 'results' | 'webhook' | 'verify';

interface Sample {
  key: SampleKey;
  tab: string;
  title: string;
  text: string;
  request: string;
  response: string;
}

interface Endpoint {
  method: 'GET' | 'POST' | 'PUT';
  path: string;
  purpose: string;
  permission: string;
  essential: boolean;
}

export const ENDPOINTS: readonly Endpoint[] = [
  {
    method: 'POST',
    path: '/api/v1/screenings',
    purpose: 'Crea una búsqueda del sujeto en las fuentes del cliente.',
    permission: 'Crear búsquedas',
    essential: true,
  },
  {
    method: 'GET',
    path: '/api/v1/screenings',
    purpose: 'Lista las búsquedas del cliente (filtra por externalReference o status).',
    permission: 'Leer búsquedas',
    essential: false,
  },
  {
    method: 'GET',
    path: '/api/v1/screenings/{id}',
    purpose: 'Estado de la búsqueda y de cada fuente.',
    permission: 'Leer búsquedas',
    essential: false,
  },
  {
    method: 'GET',
    path: '/api/v1/screenings/{id}/results',
    purpose: 'Resultados por fuente: hallazgos normalizados y evidencias.',
    permission: 'Leer búsquedas',
    essential: true,
  },
  {
    method: 'GET',
    path: '/api/v1/evidences/{id}/content',
    purpose: 'Descarga la evidencia (captura o documento) de un hallazgo.',
    permission: 'Leer búsquedas',
    essential: false,
  },
  {
    method: 'POST',
    path: '/api/v1/screenings/{id}/cancel',
    purpose: 'Cancela una búsqueda que sigue en curso.',
    permission: 'Crear búsquedas',
    essential: false,
  },
  {
    method: 'GET',
    path: '/api/v1/sources',
    purpose: 'Catálogo de fuentes disponibles.',
    permission: 'Leer catálogo',
    essential: false,
  },
  {
    method: 'PUT',
    path: '/api/v1/tenant/sources',
    purpose: 'Elige las fuentes que se consultan para el cliente.',
    permission: 'Elegir fuentes',
    essential: false,
  },
];

const STEPS: readonly { title: string; text: string }[] = [
  { title: 'Envías la solicitud', text: 'POST /screenings con nombre, tipo, país y documento.' },
  { title: 'Radar responde 201', text: 'Devuelve el id y deja cada fuente en cola.' },
  { title: 'Se consultan las fuentes', text: 'En segundo plano; cada una avanza por su cuenta.' },
  { title: 'Te avisamos o consultas', text: 'Webhook firmado al terminar, o GET del estado.' },
  { title: 'Lees los resultados', text: 'GET /results con hallazgos y evidencias.' },
];

@Component({
  selector: 'app-integration-page',
  imports: [ErrorBanner, Pager, RouterLink],
  templateUrl: './integration-page.html',
  styleUrl: './integration-page.scss',
})
export class IntegrationPage implements OnInit {
  private readonly api = inject(RadarApi);

  protected readonly baseUrl = `${location.origin}${environment.apiBaseUrl}`;
  protected readonly steps = STEPS;
  protected readonly endpoints = ENDPOINTS;
  protected readonly docsUrl = environment.apiDocsUrl;

  protected readonly apps = signal<ApplicationAdmin[]>([]);
  protected readonly error = signal<UiError | null>(null);
  protected readonly open = signal<'app' | 'tenant' | null>(null);
  protected readonly copied = signal<string | null>(null);
  protected readonly sampleKey = signal<SampleKey>('create');

  private readonly appCode = signal<string | null>(null);
  private readonly tenantCode = signal<string | null>(null);

  protected readonly app = computed(
    () => this.apps().find((a) => a.code === this.appCode()) ?? this.apps()[0] ?? null,
  );
  protected readonly tenants = computed(() => this.app()?.tenants ?? []);
  protected readonly tenant = computed<LinkedTenant | null>(
    () => this.tenants().find((t) => t.code === this.tenantCode()) ?? this.tenants()[0] ?? null,
  );

  protected readonly paging = new PagingState();
  protected readonly tenantsPage = computed(() =>
    this.paging.view('tenants', this.tenants(), 'clientes'),
  );
  protected readonly endpointsPage = computed(() =>
    this.paging.view('endpoints', this.endpoints, 'endpoints'),
  );

  protected readonly samples = computed<Sample[]>(() => this.buildSamples());
  protected readonly sample = computed(
    () => this.samples().find((s) => s.key === this.sampleKey()) ?? null,
  );

  ngOnInit(): void {
    this.retry();
  }

  protected retry(): void {
    this.error.set(null);
    this.api
      .adminApplications()
      .then((all) => this.apps.set(all.filter((a) => a.isActive)))
      .catch((e) => this.error.set(uiError(e)));
  }

  protected closeMenu(event: Event): void {
    if (this.open() === null) {
      return;
    }
    this.open.set(null);
    (event.currentTarget as HTMLElement).querySelector<HTMLElement>('.dd-trigger')?.focus();
  }

  protected onTabKey(event: KeyboardEvent): void {
    const keys = this.samples().map((s) => s.key);
    const at = keys.indexOf(this.sampleKey());
    const next = { ArrowRight: at + 1, ArrowLeft: at - 1, Home: 0, End: keys.length - 1 }[
      event.key
    ];
    if (next === undefined || !keys.length) {
      return;
    }
    event.preventDefault();
    const key = keys[(next + keys.length) % keys.length];
    this.sampleKey.set(key);
    setTimeout(() =>
      (event.currentTarget as HTMLElement).querySelector<HTMLElement>(`#tab-${key}`)?.focus(),
    );
  }

  protected toggle(which: 'app' | 'tenant'): void {
    this.open.update((current) => (current === which ? null : which));
  }

  protected pickApp(a: ApplicationAdmin): void {
    this.appCode.set(a.code);
    this.tenantCode.set(null);
    this.open.set(null);
  }

  protected pickTenant(t: LinkedTenant): void {
    this.tenantCode.set(t.code);
    this.open.set(null);
  }

  protected copy(text: string): void {
    void navigator.clipboard?.writeText(text).then(() => {
      this.copied.set(text);
      setTimeout(() => this.copied.set(null), 1500);
    });
  }

  private buildSamples(): Sample[] {
    const base = this.baseUrl;
    const current = this.tenant();
    const tenant = current?.code ?? 'mi-cliente';
    const sources = current?.sources.length ? current.sources : ['OFAC', 'ONU'];
    const id = '01a233d6-05f6-791d-a333-6fcbb41a1300';
    const headers = `-H "Authorization: Bearer $TOKEN" \\\n  -H "X-Radar-Tenant: ${tenant}"`;
    const json = (value: unknown) => JSON.stringify(value, null, 2);

    const created = {
      id,
      status: 'Running',
      externalReference: 'caso-1042',
      subject: {
        type: 'Company',
        name: 'Empresa Ejemplo S.A.C.',
        country: 'PE',
        taxId: '20123456789',
      },
      searches: sources.map((source) => ({ source, status: 'Pending' })),
      links: { self: `/api/v1/screenings/${id}`, results: `/api/v1/screenings/${id}/results` },
    };
    const done = {
      ...created,
      status: 'Completed',
      searches: sources.map((source) => ({ source, status: 'Completed' })),
    };
    const results = {
      screeningId: id,
      externalReference: 'caso-1042',
      subjects: [
        {
          name: 'Empresa Ejemplo S.A.C.',
          riskLevel: 'None',
          sources: sources.map((source) => ({
            source,
            status: 'Completed',
            findings: [],
            evidences: [],
          })),
        },
      ],
    };
    const event = {
      id: 'b6f0c3a2-9d41-4b8e-8f3a-0d1c2e3f4a5b',
      type: 'screening.completed',
      occurredAt: '2026-12-01T18:30:12Z',
      tenant,
      data: {
        screeningId: id,
        externalReference: 'caso-1042',
        status: 'Completed',
        summary: {
          searches: sources.length,
          completed: sources.length,
          failed: 0,
          skipped: 0,
          expired: 0,
          withMatches: 0,
          riskLevel: 'None',
        },
        links: created.links,
      },
    };

    return [
      {
        key: 'create',
        tab: '1 · Crear búsqueda',
        title: 'Crear una búsqueda',
        text: 'Solo se piden nombre, tipo (Company o Person), país y documento. Una fuente que necesita un dato que no mandaste queda Skipped con su motivo y no bloquea a las demás. Usa Idempotency-Key para reintentar sin duplicar.',
        request: `curl -X POST "${base}/screenings" \\\n  ${headers} \\\n  -H "Idempotency-Key: caso-1042" \\\n  -H "Content-Type: application/json" \\\n  -d '${json(
          {
            externalReference: 'caso-1042',
            subject: {
              name: 'Empresa Ejemplo S.A.C.',
              type: 'Company',
              country: 'PE',
              taxId: '20123456789',
            },
          },
        )}'`,
        response: `201 Created\n${json(created)}`,
      },
      {
        key: 'status',
        tab: '2 · Consultar estado',
        title: 'Consultar el estado',
        text: 'Si no usas webhook, consulta cada pocos segundos hasta que el estado sea Completed o CompletedWithErrors. Cada fuente trae su propio estado.',
        request: `curl "${base}/screenings/${id}" \\\n  ${headers}`,
        response: `200 OK\n${json(done)}`,
      },
      {
        key: 'results',
        tab: '3 · Obtener resultados',
        title: 'Obtener los resultados',
        text: 'Devuelve, por fuente, el detalle original (payload), los hallazgos normalizados con su severidad y las evidencias descargables.',
        request: `curl "${base}/screenings/${id}/results" \\\n  ${headers}`,
        response: `200 OK\n${json(results)}`,
      },
      {
        key: 'webhook',
        tab: '4 · Webhook',
        title: 'Recibir el aviso por webhook',
        text: 'Cuando termina la búsqueda, Radar hace un POST a la URL de webhook de tu aplicación. No lleva resultados: usa los links para leerlos. Reintenta con espera creciente si no respondes 2xx, y el id del evento es el mismo en cada reintento.',
        request: json(event),
        response:
          'Content-Type: application/json\nX-Radar-Event: screening.completed\nX-Radar-Delivery: b6f0c3a2-9d41-4b8e-8f3a-0d1c2e3f4a5b\nX-Radar-Timestamp: 1796167812\nX-Radar-Signature: sha256=3f5a…c91e',
      },
      {
        key: 'verify',
        tab: '5 · Verificar la firma',
        title: 'Verificar que el webhook es de Radar',
        text: 'La firma es el HMAC-SHA256 de "{timestamp}.{cuerpo}" con el secreto de tu aplicación. Calcúlala sobre el cuerpo sin modificar, compárala en tiempo constante y rechaza los timestamps muy antiguos.',
        request:
          "const crypto = require('crypto');\n\nfunction isValid(rawBody, headers, secret) {\n  const ts = headers['x-radar-timestamp'];\n  if (Math.abs(Date.now() / 1000 - Number(ts)) > 300) return false;\n  const expected = 'sha256=' + crypto\n    .createHmac('sha256', secret)\n    .update(`${ts}.${rawBody}`)\n    .digest('hex');\n  const given = headers['x-radar-signature'] ?? '';\n  return given.length === expected.length &&\n    crypto.timingSafeEqual(Buffer.from(given), Buffer.from(expected));\n}",
        response: '',
      },
    ];
  }
}
