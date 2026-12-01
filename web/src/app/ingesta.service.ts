import { Injectable, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { ResultadoIngesta } from './modelos';
import { TelemetriaService } from './telemetria.service';

/** Importación manual y aviso a las páginas para recargar sus datos. */
@Injectable({ providedIn: 'root' })
export class IngestaService {
  private readonly api = inject(TelemetriaService);

  /** Cambia cada vez que termina una importación: las páginas lo escuchan para recargar. */
  readonly version = signal(0);
  readonly ejecutando = signal(false);
  readonly ultimo = signal<ResultadoIngesta | null>(null);
  readonly mensaje = signal<string | null>(null);

  constructor() {
    this.api.estadoIngesta().subscribe({ next: e => this.ultimo.set(e.ultimo), error: () => {} });
  }

  importar(): void {
    if (this.ejecutando()) return;
    this.ejecutando.set(true);
    this.mensaje.set(null);
    this.api.importar().subscribe({
      next: r => {
        this.ultimo.set(r);
        this.mensaje.set(r.errores.length ? `Importado con ${r.errores.length} error(es).` : 'Datos actualizados.');
        this.ejecutando.set(false);
        this.version.update(v => v + 1);
      },
      error: (e: HttpErrorResponse) => {
        this.mensaje.set(e.status === 409 ? 'Ya hay una importación en curso; intenta en unos segundos.' : 'No se pudo importar. ¿Está corriendo el API?');
        this.ejecutando.set(false);
      },
    });
  }
}
