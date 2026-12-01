import { Component, input } from '@angular/core';

/** Indicador (stat tile): etiqueta, valor y un detalle opcional. */
@Component({
  selector: 'app-indicador',
  standalone: true,
  template: `
    <div class="indicador">
      <span class="indicador__etiqueta">{{ etiqueta() }}</span>
      <span class="indicador__valor">{{ valor() }}</span>
      @if (detalle()) {
        <span class="indicador__detalle">{{ detalle() }}</span>
      }
    </div>
  `,
})
export class IndicadorComponent {
  readonly etiqueta = input.required<string>();
  readonly valor = input.required<string>();
  readonly detalle = input<string | null>(null);
}
