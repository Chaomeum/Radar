export function sameSet(a: ReadonlySet<string>, b: readonly string[]): boolean {
  return a.size === b.length && b.every((item) => a.has(item));
}

export function toggled(set: ReadonlySet<string>, code: string): Set<string> {
  const next = new Set(set);
  if (!next.delete(code)) {
    next.add(code);
  }
  return next;
}
