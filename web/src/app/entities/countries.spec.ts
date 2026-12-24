import { COUNTRIES, countryName, isCountryCode } from './countries';

describe('COUNTRIES', () => {
  it('trae los 249 códigos ISO 3166-1 alfa-2 sin repetir', () => {
    expect(COUNTRIES.length).toBe(249);
    expect(new Set(COUNTRIES.map((c) => c.code)).size).toBe(249);
    expect(COUNTRIES.every((c) => /^[A-Z]{2}$/.test(c.code) && c.name.length > 1)).toBe(true);
  });

  it('valida códigos y traduce a español', () => {
    expect(isCountryCode('PE')).toBe(true);
    expect(isCountryCode('pe')).toBe(false);
    expect(isCountryCode('INT')).toBe(false);
    expect(countryName('pe')).toBe('Perú');
    expect(countryName('ZZ')).toBe('ZZ');
    expect(countryName(null)).toBe('');
  });
});
