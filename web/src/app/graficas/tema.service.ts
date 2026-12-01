import { DestroyRef, Injectable, inject, signal } from '@angular/core';

/** Colores de las gráficas, leídos de las variables CSS de styles.scss (claro u oscuro). */
export interface TemaGrafica {
  superficie: string;
  texto: string;
  textoSecundario: string;
  grilla: string;
  eje: string;
  borde: string;
  hover: string;
  /** Paleta categórica en orden fijo (nunca se recorre en ciclo). */
  series: string[];
  /** Neutro para "Otros". */
  otros: string;
  /** Rampa secuencial azul, de "casi nada" a "mucho" (en oscuro va de oscuro a claro). */
  secuencial: string[];
}

@Injectable({ providedIn: 'root' })
export class TemaService {
  readonly tema = signal<TemaGrafica>(leerTema());

  constructor() {
    const mq = window.matchMedia('(prefers-color-scheme: dark)');
    const alCambiar = () => this.tema.set(leerTema());
    mq.addEventListener('change', alCambiar);
    inject(DestroyRef).onDestroy(() => mq.removeEventListener('change', alCambiar));
  }
}

function leerTema(): TemaGrafica {
  const css = getComputedStyle(document.documentElement);
  const v = (nombre: string) => css.getPropertyValue(nombre).trim();
  return {
    superficie: v('--superficie'),
    texto: v('--texto'),
    textoSecundario: v('--texto-secundario'),
    grilla: v('--grilla'),
    eje: v('--eje'),
    borde: v('--borde'),
    hover: v('--hover'),
    series: [1, 2, 3, 4, 5, 6, 7, 8].map(i => v(`--serie-${i}`)),
    otros: v('--serie-otros'),
    secuencial: [1, 2, 3, 4, 5].map(i => v(`--secuencial-${i}`)),
  };
}
