import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { fmt } from './formato';
import { IngestaService } from './ingesta.service';
import { PeriodoService } from './periodo.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header class="barra">
      <a routerLink="/" class="marca">Telemetría IA</a>
      <nav class="navegacion">
        <a routerLink="/" routerLinkActive="activo" [routerLinkActiveOptions]="{ exact: true }">Resumen</a>
        <a routerLink="/agentica" routerLinkActive="activo">Uso agéntico</a>
      </nav>

      <div class="barra__acciones">
        <div class="segmentado" role="group" aria-label="Periodo">
          @for (op of periodo.opciones; track op.dias) {
            <button type="button" [class.activo]="periodo.dias() === op.dias" [attr.aria-pressed]="periodo.dias() === op.dias"
              (click)="periodo.dias.set(op.dias)">{{ op.etiqueta }}</button>
          }
        </div>
        <button type="button" class="boton" [disabled]="ingesta.ejecutando()" (click)="ingesta.importar()">
          {{ ingesta.ejecutando() ? 'Importando…' : 'Importar ahora' }}
        </button>
      </div>
    </header>

    @if (ingesta.mensaje(); as mensaje) {
      <p class="aviso">{{ mensaje }}</p>
    }
    @if (ingesta.ultimo(); as u) {
      <p class="estado-ingesta">
        Última importación: {{ fmt.fechaHora(u.fin) }}
        @if (u.modelosSinPrecio.length) { · Modelos sin precio (costo 0): {{ u.modelosSinPrecio.join(', ') }} }
        @if (u.errores.length) { · {{ u.errores.length }} error(es), revisa el log del API }
      </p>
    }

    <main class="contenido">
      <router-outlet />
    </main>
  `,
})
export class AppComponent {
  protected readonly periodo = inject(PeriodoService);
  protected readonly ingesta = inject(IngestaService);
  protected readonly fmt = fmt;
}
