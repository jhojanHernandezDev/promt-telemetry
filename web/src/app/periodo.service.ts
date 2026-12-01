import { Injectable, computed, signal } from '@angular/core';

export interface OpcionPeriodo {
  dias: number; // 0 = todo
  etiqueta: string;
}

/** Periodo elegido en la barra superior; lo comparten todas las páginas. */
@Injectable({ providedIn: 'root' })
export class PeriodoService {
  readonly opciones: OpcionPeriodo[] = [
    { dias: 7, etiqueta: '7 días' },
    { dias: 30, etiqueta: '30 días' },
    { dias: 90, etiqueta: '90 días' },
    { dias: 0, etiqueta: 'Todo' },
  ];

  readonly dias = signal(30);

  /** Primer día incluido (yyyy-MM-dd, hora local) o null si es todo. */
  readonly desde = computed(() => {
    const n = this.dias();
    if (n <= 0) return null;
    const d = new Date();
    d.setDate(d.getDate() - (n - 1));
    return fechaIso(d);
  });
}

export function fechaIso(d: Date): string {
  const m = `${d.getMonth() + 1}`.padStart(2, '0');
  const dia = `${d.getDate()}`.padStart(2, '0');
  return `${d.getFullYear()}-${m}-${dia}`;
}
