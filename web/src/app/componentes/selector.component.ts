import { Component, input, model } from '@angular/core';
import { Opcion } from '../graficas/metricas';

/** Control segmentado pequeño para cambiar la vista de una gráfica. */
@Component({
  selector: 'app-selector',
  standalone: true,
  template: `
    <div class="segmentado segmentado--chico" role="group" [attr.aria-label]="etiqueta()">
      @for (op of opciones(); track op.valor) {
        <button type="button" [class.activo]="valor() === op.valor" [attr.aria-pressed]="valor() === op.valor"
          (click)="valor.set(op.valor)">{{ op.etiqueta }}</button>
      }
    </div>
  `,
})
export class SelectorComponent<T extends string> {
  readonly opciones = input.required<Opcion<T>[]>();
  readonly valor = model.required<T>();
  readonly etiqueta = input('');
}
