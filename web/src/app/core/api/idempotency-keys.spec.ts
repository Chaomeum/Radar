import { IdempotencyKeys } from './idempotency-keys';
import { MAX_POLL_INTERVAL_MS, POLL_INTERVAL_MS, nextPollDelay } from './polling';

describe('IdempotencyKeys', () => {
  it('reutiliza la clave mientras la solicitud no cambia (reintento o doble clic)', () => {
    const keys = new IdempotencyKeys();
    const first = keys.keyFor({ name: 'ACME' });

    expect(keys.keyFor({ name: 'ACME' })).toBe(first);
  });

  it('genera otra clave si la solicitud cambia o ya se envió con éxito', () => {
    const keys = new IdempotencyKeys();
    const first = keys.keyFor({ name: 'ACME' });

    expect(keys.keyFor({ name: 'Otra' })).not.toBe(first);
    const second = keys.keyFor({ name: 'Otra' });
    keys.release();
    expect(keys.keyFor({ name: 'Otra' })).not.toBe(second);
  });
});

describe('nextPollDelay', () => {
  it('duplica el intervalo por cada fallo y respeta el tope', () => {
    expect(nextPollDelay(0)).toBe(POLL_INTERVAL_MS);
    expect(nextPollDelay(1)).toBe(POLL_INTERVAL_MS * 2);
    expect(nextPollDelay(2)).toBe(POLL_INTERVAL_MS * 4);
    expect(nextPollDelay(30)).toBe(MAX_POLL_INTERVAL_MS);
  });
});