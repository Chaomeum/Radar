/**
 * Idempotency-Key per submit intent (UX-006, D-16: the API keeps a key for 24 h per application + tenant + key).
 * The same key is reused while the request is the same, so a retry after a lost response or a double click returns
 * the screening already created; it changes when the request changes (the API would answer IDEMPOTENCY_CONFLICT)
 * and after a successful submit.
 */
export class IdempotencyKeys {
  private fingerprint: string | null = null;
  private key: string | null = null;

  keyFor(request: unknown): string {
    const fingerprint = JSON.stringify(request);
    if (this.key === null || this.fingerprint !== fingerprint) {
      this.key = crypto.randomUUID();
      this.fingerprint = fingerprint;
    }
    return this.key;
  }

  /** Call after the API accepted the request so the next submit is a new intent. */
  release(): void {
    this.key = null;
    this.fingerprint = null;
  }
}
