import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import type {
  AdminPage,
  PageInfo,
  SubjectTypeAlias,
  SubjectTypeAliasInput,
} from '../../entities/radar.models';

const url = `${environment.apiBaseUrl}/admin/subject-type-aliases`;

/**
 * Alias administrables del `type` del sujeto (`/admin/subject-type-aliases`). Vive aparte de `RadarApi` para que
 * solo lo cargue la página de mapeo de tipos y no engorde el paquete inicial.
 */
@Injectable({ providedIn: 'root' })
export class SubjectTypeAliasesApi {
  private readonly http = inject(HttpClient);

  async list(): Promise<SubjectTypeAlias[]> {
    const content: SubjectTypeAlias[] = [];
    for (let page = 0; ; page++) {
      const params = new HttpParams().set('size', 100).set('page', page);
      const response = await firstValueFrom(
        this.http.get<AdminPage<SubjectTypeAlias> & { page?: Partial<PageInfo> }>(url, { params }),
      );
      content.push(...response.content);
      if (!response.page?.hasNext) {
        return content;
      }
    }
  }

  create(input: SubjectTypeAliasInput): Promise<SubjectTypeAlias> {
    return firstValueFrom(this.http.post<SubjectTypeAlias>(url, input));
  }

  update(id: string, input: SubjectTypeAliasInput): Promise<SubjectTypeAlias> {
    return firstValueFrom(this.http.put<SubjectTypeAlias>(`${url}/${id}`, input));
  }

  remove(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${url}/${id}`));
  }
}
