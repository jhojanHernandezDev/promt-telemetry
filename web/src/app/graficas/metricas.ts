import type { EChartsOption } from 'echarts';
import { fmt } from '../formato';
import { Actividad, DiaProyecto } from '../modelos';
import { calcularMacd, recortarMacd } from './indicadores';
import { CeldaCalor, graficaMacd, rangoDias, SerieColumnas } from './opciones';
import { TemaGrafica } from './tema.service';

export interface Opcion<T extends string> {
  valor: T;
  etiqueta: string;
}

// ---------- Evolución: qué métrica y cómo verla ----------

export type MetricaDiaria = 'costo' | 'salida' | 'prompts' | 'respuestas';

export interface DefMetrica extends Opcion<MetricaDiaria> {
  formato: (n: number) => string;
  eje: (n: number) => string;
  leer: (f: DiaProyecto) => number;
}

export const METRICAS: DefMetrica[] = [
  { valor: 'costo', etiqueta: 'Costo', formato: fmt.usd, eje: v => `$${v}`, leer: f => f.costoUsd },
  { valor: 'salida', etiqueta: 'Tokens de salida', formato: fmt.compacto, eje: fmt.compacto, leer: f => f.tokensSalida },
  { valor: 'prompts', etiqueta: 'Prompts', formato: fmt.entero, eje: fmt.entero, leer: f => f.prompts },
  { valor: 'respuestas', etiqueta: 'Respuestas', formato: fmt.entero, eje: fmt.entero, leer: f => f.llamadas },
];

export function metrica(valor: MetricaDiaria): DefMetrica {
  return METRICAS.find(m => m.valor === valor) ?? METRICAS[0];
}

export type VistaEvolucion = 'diario' | 'acumulado';

export const VISTAS: Opcion<VistaEvolucion>[] = [
  { valor: 'diario', etiqueta: 'Por día' },
  { valor: 'acumulado', etiqueta: 'Acumulado' },
];

export function acumular(valores: number[]): number[] {
  let suma = 0;
  return valores.map(v => (suma += v));
}

/** Valores por día de una métrica, con ceros en los días sin actividad. */
export function valoresPorDia<T extends { dia: string }>(dias: string[], filas: T[], leer: (f: T) => number): number[] {
  const indice = new Map(dias.map((dia, i) => [dia, i]));
  const valores = dias.map(() => 0);
  for (const f of filas) {
    const i = indice.get(f.dia);
    if (i !== undefined) valores[i] += leer(f);
  }
  return valores;
}

/**
 * Una serie por proyecto con color propio y una "Otros" para el resto.
 * Las series vacías en el periodo se omiten; el color sigue al proyecto, no a su posición.
 */
export function seriesPorProyecto(
  dias: string[],
  filas: DiaProyecto[],
  colores: Map<number, string>,
  nombres: Map<number, string>,
  colorOtros: string,
  leer: (f: DiaProyecto) => number,
): SerieColumnas[] {
  const propias = [...colores].map(([id, color]) => ({
    nombre: nombres.get(id) ?? `Proyecto ${id}`,
    color,
    valores: valoresPorDia(dias, filas.filter(f => f.proyectoId === id), leer),
  }));
  const otros: SerieColumnas = {
    nombre: 'Otros',
    color: colorOtros,
    valores: valoresPorDia(dias, filas.filter(f => !colores.has(f.proyectoId)), leer),
  };
  return [...propias, otros].filter(s => s.valores.some(v => v > 0));
}

// ---------- Composición de tokens ----------

export type ModoComposicion = 'absoluto' | 'porcentaje';

export const MODOS_COMPOSICION: Opcion<ModoComposicion>[] = [
  { valor: 'absoluto', etiqueta: 'Tokens' },
  { valor: 'porcentaje', etiqueta: '%' },
];

const TIPOS_TOKEN: { nombre: string; leer: (f: DiaProyecto) => number }[] = [
  { nombre: 'Lectura de caché', leer: f => f.cacheLectura },
  { nombre: 'Escritura de caché', leer: f => f.cacheEscritura },
  { nombre: 'Entrada sin caché', leer: f => f.tokensEntrada },
  { nombre: 'Salida', leer: f => f.tokensSalida },
];

/** Tokens por tipo y día; en porcentaje cada día suma 1. */
export function seriesComposicion(dias: string[], filas: DiaProyecto[], t: TemaGrafica, modo: ModoComposicion): SerieColumnas[] {
  const series = TIPOS_TOKEN.map((tipo, i) => ({
    nombre: tipo.nombre,
    color: t.series[i],
    valores: valoresPorDia(dias, filas, tipo.leer),
  }));
  if (modo === 'porcentaje') {
    dias.forEach((_, d) => {
      const total = series.reduce((s, serie) => s + serie.valores[d], 0);
      if (total > 0) series.forEach(serie => (serie.valores[d] /= total));
    });
  }
  return series;
}

// ---------- Actividad por hora ----------

export type CampoActividad = 'prompts' | 'respuestas';

export const CAMPOS_ACTIVIDAD: Opcion<CampoActividad>[] = [
  { valor: 'prompts', etiqueta: 'Prompts' },
  { valor: 'respuestas', etiqueta: 'Respuestas' },
];

export const DIAS_SEMANA = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom'];
export const HORAS = Array.from({ length: 24 }, (_, h) => `${h}`);

/** x = hora, y = día con lunes primero (el API usa 0 = domingo). */
export function celdasActividad(filas: Actividad[], campo: CampoActividad): CeldaCalor[] {
  return filas.map(a => ({ x: a.hora, y: (a.diaSemana + 6) % 7, valor: a[campo] }));
}

// ---------- Tendencia (MACD) ----------

/**
 * MACD de una métrica. Se calcula sobre todo el historial (las medias necesitan días previos para
 * "calentar") y luego se muestra solo desde el inicio del periodo elegido.
 */
export function opcionesMacd(historico: DiaProyecto[], def: DefMetrica, desde: string | null, hasta: string, t: TemaGrafica): EChartsOption | null {
  if (historico.length === 0) return null;
  const primero = historico.reduce((min, f) => (f.dia < min ? f.dia : min), historico[0].dia);
  const dias = rangoDias(primero, hasta);
  const valores = valoresPorDia(dias, historico, def.leer);
  const indicadores = calcularMacd(valores);

  let inicio = desde ? dias.findIndex(d => d >= desde) : 0;
  if (inicio < 0) inicio = dias.length;
  return graficaMacd(dias.slice(inicio), valores.slice(inicio), recortarMacd(indicadores, inicio), t, def.etiqueta, def.formato, def.eje);
}
