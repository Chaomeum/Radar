import { Pipe, PipeTransform } from '@angular/core';
import { countryName } from '../../entities/countries';

/** Muestra el nombre en español de un país a partir de su código ISO (`{{ code | countryName }}`). */
@Pipe({ name: 'countryName' })
export class CountryNamePipe implements PipeTransform {
  transform(code: string | null | undefined): string {
    return countryName(code);
  }
}
