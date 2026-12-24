import { describe, expect, it } from 'vitest';
import type { SourceAdmin } from '../../entities/radar.models';
import { fromAdmin, isInternational } from './sources-catalogue';

describe('sources-catalogue', () => {
  it('trata la ausencia de país y el ámbito INT como internacional', () => {
    expect(isInternational({ country: null })).toBe(true);
    expect(isInternational({ country: 'INT' })).toBe(true);
    expect(isInternational({ country: 'PE' })).toBe(false);
  });

  it('convierte una fuente de administración en inactiva y no seleccionada con valores por defecto', () => {
    const admin = {
      code: 'x',
      name: 'X',
      description: 'd',
      country: 'PE',
      category: 'Sanctions',
      isActive: false,
    } as SourceAdmin;
    expect(fromAdmin(admin)).toMatchObject({
      code: 'x',
      isActive: false,
      selected: false,
      subjectTypes: [],
      cacheTtlHours: 0,
      executionProfile: '',
    });
  });
});
