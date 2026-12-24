import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import {
  INVOLVEMENT,
  LEGEND_INVOLVEMENTS,
  LEGEND_SEVERITIES,
  RISK_LEVEL,
  SEVERITY,
} from '../../entities/labels';
import type { RiskCategory } from '../../entities/radar.models';
import { RISK_RULE, RISK_RULE_TITLE } from '../../entities/risk-rule';
import { RELEVANCE_EXPLANATION } from '../../entities/relevance';
import { Pager, PagingState } from '../../shared/ui';

/** Leyenda del resultado: tres tablas (nivel de riesgo, categoría de riesgo y rol en la nota) y qué es la relevancia. */
@Component({
  selector: 'app-risk-legend',
  imports: [Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './risk-legend.html',
  styleUrl: './risk-legend.scss',
})
export class RiskLegend {
  readonly categories = input.required<readonly RiskCategory[]>();

  protected readonly relevanceExplanation = RELEVANCE_EXPLANATION;
  protected readonly ruleTitle = RISK_RULE_TITLE;
  protected readonly rule = RISK_RULE;
  protected readonly paging = new PagingState();

  protected readonly levels = [
    ...LEGEND_SEVERITIES.map((key) => ({
      key,
      label: RISK_LEVEL[key as keyof typeof RISK_LEVEL].label,
      tone: RISK_LEVEL[key as keyof typeof RISK_LEVEL].tone,
      description: SEVERITY[key].description,
    })),
    {
      key: 'None',
      label: RISK_LEVEL.None.label,
      tone: RISK_LEVEL.None.tone,
      description:
        'No hay hallazgos con severidad en las fuentes que respondieron. No descarta riesgo en las fuentes que no respondieron.',
    },
  ];

  protected readonly involvements = LEGEND_INVOLVEMENTS.map((key) => ({
    key,
    ...INVOLVEMENT[key],
  }));

  protected readonly sortedCategories = computed(() =>
    [...this.categories()].sort((a, b) => a.number - b.number),
  );
  protected readonly categoriesPage = computed(() =>
    this.paging.view('categories', this.sortedCategories(), 'categorías'),
  );
}
