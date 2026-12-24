import { describe, expect, it } from 'vitest';
import { diagnosisText, searchErrorText, stepDetail, stepName } from './search-text';

describe('search-text', () => {
  it('muestra el errorCode de una búsqueda en español aunque el servidor devuelva inglés', () => {
    expect(searchErrorText('Cancelled', 'Search cancelled by the user.')).toBe(
      'Búsqueda cancelada por el usuario.',
    );
  });

  it('usa el mensaje del servidor cuando el errorCode es desconocido y el código cuando no hay mensaje', () => {
    expect(searchErrorText('Other', 'Something failed.')).toBe('Something failed.');
    expect(searchErrorText('Other', null)).toBe('Other');
    expect(searchErrorText(null, null)).toBe('');
  });

  it('traduce las etapas de la línea de tiempo', () => {
    expect(stepName('Published to Kafka')).toBe('Publicada en Kafka');
    expect(stepName('Execution on Http worker')).toBe('Ejecución en worker Http');
    expect(stepName('Unknown stage')).toBe('Unknown stage');
  });

  it('traduce el detalle de una etapa y deja intacto el texto desconocido', () => {
    expect(stepDetail('Source OFAC · profile Http')).toBe('Fuente OFAC · perfil Http');
    expect(stepDetail('3 attempts: boom')).toBe('3 intentos: boom');
    expect(stepDetail('MissingTaxId')).toBe(searchErrorText('MissingTaxId', null));
    expect(stepDetail('Anything else')).toBe('Anything else');
    expect(stepDetail(null)).toBe('');
  });

  it('traduce el diagnóstico de una búsqueda lenta', () => {
    const text =
      'No answer for 2 min 3 s (the source allows 60 s). Check that the Http worker is running and that radar.search.requested.http has a consumer. It will be marked as expired after 15 min.';
    expect(diagnosisText(text)).toContain('Sin respuesta desde hace 2 min 3 s');
    expect(diagnosisText('Other')).toBe('Other');
  });
});
