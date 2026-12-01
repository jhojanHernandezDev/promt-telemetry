/**
 * Indicadores de tendencia sobre una serie diaria (los mismos del análisis técnico).
 * Los días sin actividad cuentan como 0: la serie debe venir completa, día por día.
 */

/** Media móvil exponencial: alfa = 2 / (n + 1), sembrada con el primer valor. */
export function ema(valores: number[], n: number): number[] {
  const alfa = 2 / (n + 1);
  const salida: number[] = [];
  valores.forEach((v, i) => salida.push(i === 0 ? v : alfa * v + (1 - alfa) * salida[i - 1]));
  return salida;
}

export interface Macd {
  emaCorta: number[];
  emaLarga: number[];
  /** EMA corta − EMA larga: > 0 = el uso reciente va por encima de su tendencia. */
  macd: number[];
  /** EMA del MACD. */
  senal: number[];
  /** MACD − señal: si crece, la tendencia se acelera; si decrece, se frena. */
  histograma: number[];
}

export const MACD_CORTA = 12;
export const MACD_LARGA = 26;
export const MACD_SENAL = 9;

export function calcularMacd(valores: number[], corta = MACD_CORTA, larga = MACD_LARGA, senal = MACD_SENAL): Macd {
  const emaCorta = ema(valores, corta);
  const emaLarga = ema(valores, larga);
  const macd = emaCorta.map((v, i) => v - emaLarga[i]);
  const lineaSenal = ema(macd, senal);
  return {
    emaCorta,
    emaLarga,
    macd,
    senal: lineaSenal,
    histograma: macd.map((v, i) => v - lineaSenal[i]),
  };
}

/** Recorta todas las series del MACD a partir del índice dado (para mostrar solo el periodo). */
export function recortarMacd(m: Macd, desde: number): Macd {
  return {
    emaCorta: m.emaCorta.slice(desde),
    emaLarga: m.emaLarga.slice(desde),
    macd: m.macd.slice(desde),
    senal: m.senal.slice(desde),
    histograma: m.histograma.slice(desde),
  };
}
