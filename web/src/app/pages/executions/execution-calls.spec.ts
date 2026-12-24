import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { stubLocalStorage } from '../../../testing/storage';
import { ExecutionCalls } from './execution-calls';

describe('ExecutionCalls', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  const open = async (calls: unknown[]) => {
    const fixture = TestBed.createComponent(ExecutionCalls);
    fixture.componentRef.setInput('executionId', 'e1');
    fixture.detectChanges();
    controller.expectOne('/api/v1/admin/executions/e1/calls').flush(calls);
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  it('lists every attempt with its host, status and redacted detail', async () => {
    const root = await open([
      {
        sourceCode: 'OFAC',
        attempt: 1,
        outcome: 'Failed',
        errorCode: 'SOURCE_UNAVAILABLE',
        retryable: true,
        host: 'api.example.org',
        httpStatus: 503,
        durationMs: 40,
        retryAfterSeconds: null,
        backoffMs: 500,
        detail: 'GET api.example.org failed',
        at: '2026-01-01T00:00:00Z',
      },
      {
        sourceCode: 'OFAC',
        attempt: 2,
        outcome: 'Succeeded',
        errorCode: null,
        retryable: false,
        host: 'api.example.org',
        httpStatus: 200,
        durationMs: 60,
        retryAfterSeconds: null,
        backoffMs: null,
        detail: null,
        at: '2026-01-01T00:00:01Z',
      },
    ]);

    const items = root.querySelectorAll('li');
    expect(items.length).toBe(2);
    expect(items[0].textContent).toContain('HTTP 503');
    expect(items[0].textContent).toContain('GET api.example.org failed');
    expect(items[1].textContent).toContain('Correcta');
  });

  it('shows whose fault a failed call was, with its phase and a hint', async () => {
    const root = await open([
      {
        sourceCode: 'OFAC',
        attempt: 1,
        outcome: 'Failed',
        errorCode: 'SourceUnavailable',
        retryable: false,
        host: 'api.example.org',
        httpStatus: null,
        durationMs: 40,
        retryAfterSeconds: null,
        backoffMs: null,
        detail: null,
        faultKind: 'Network',
        phase: 'Dns',
        exceptionType: 'SocketException:HostNotFound',
        at: '2026-01-01T00:00:00Z',
      },
    ]);

    const item = root.querySelector('li')!;
    expect(item.querySelector('.badge.warning')?.textContent).toContain('Red');
    expect(item.querySelector('.badge.warning')?.getAttribute('title')).toContain('DNS');
    expect(item.textContent).toContain('fase Dns');
    expect(item.textContent).toContain('SocketException:HostNotFound');
  });

  it('explains that there is nothing to show when the log is empty', async () => {
    const root = await open([]);

    expect(root.textContent).toContain('No hay llamadas registradas');
  });
});
