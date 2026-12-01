import type { EChartsOption } from 'echarts';
import { fmt } from '../formato';
import { Macd, MACD_CORTA, MACD_LARGA, MACD_SENAL } from './indicadores';
import { TemaGrafica } from './tema.service';

export interface SerieColumnas {
  nombre: string;
  color: string;
  valores: number[];
}

export interface ItemBarra {
  nombre: string;
  valor: number;
}

const FUENTE = 'system-ui, -apple-system, "Segoe UI", sans-serif';

function tooltipBase(t: TemaGrafica) {
  return {
    backgroundColor: t.superficie,
    borderColor: t.borde,
    borderWidth: 1,
    textStyle: { color: t.texto, fontFamily: FUENTE, fontSize: 12 },
    extraCssText: 'box-shadow: 0 4px 16px rgba(0,0,0,.12); border-radius: 8px;',
  };
}

/**
 * Columnas por día. Una serie: columnas simples con punta redondeada.
 * Varias: apiladas, separadas por 2px del color de la superficie, con leyenda.
 */
export function columnasPorDia(
  dias: string[],
  series: SerieColumnas[],
  t: TemaGrafica,
  formato: (n: number) => string,
  formatoEje: (n: number) => string = formato,
): EChartsOption {
  const apilado = series.length > 1;
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    grid: { left: 4, right: 12, top: apilado ? 40 : 12, bottom: 4, containLabel: true },
    legend: apilado
      ? { top: 0, left: 0, icon: 'roundRect', itemWidth: 10, itemHeight: 10, itemGap: 16, textStyle: { color: t.textoSecundario, fontSize: 12 } }
      : { show: false },
    tooltip: {
      ...tooltipBase(t),
      trigger: 'axis',
      axisPointer: { type: 'shadow', shadowStyle: { color: t.hover } },
      valueFormatter: (v: unknown) => formato(Number(v)),
    },
    xAxis: {
      type: 'category',
      data: dias.map(fmt.dia),
      axisLine: { lineStyle: { color: t.eje } },
      axisTick: { show: false },
      axisLabel: { color: t.textoSecundario, fontSize: 11, hideOverlap: true },
    },
    yAxis: {
      type: 'value',
      splitLine: { lineStyle: { color: t.grilla, width: 1, type: 'solid' } },
      axisLabel: { color: t.textoSecundario, fontSize: 11, formatter: (v: number) => formatoEje(v) },
    },
    series: series.map(s => ({
      name: s.nombre,
      type: 'bar' as const,
      stack: apilado ? 'total' : undefined,
      data: s.valores,
      barMaxWidth: 24,
      itemStyle: {
        color: s.color,
        borderColor: t.superficie,
        borderWidth: apilado ? 1 : 0,
        borderRadius: apilado ? 0 : [4, 4, 0, 0],
      },
      emphasis: { focus: 'series' as const },
    })),
  };
}

/** Barras horizontales ordenadas de mayor a menor, con el valor en la punta. */
export function barrasHorizontales(
  items: ItemBarra[],
  t: TemaGrafica,
  formato: (n: number) => string,
  color: string = t.series[0],
): EChartsOption {
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    grid: { left: 4, right: 72, top: 4, bottom: 4, containLabel: true },
    tooltip: {
      ...tooltipBase(t),
      trigger: 'axis',
      axisPointer: { type: 'shadow', shadowStyle: { color: t.hover } },
      valueFormatter: (v: unknown) => formato(Number(v)),
    },
    xAxis: { type: 'value', show: false },
    yAxis: {
      type: 'category',
      inverse: true,
      data: items.map(i => i.nombre),
      axisLine: { lineStyle: { color: t.eje } },
      axisTick: { show: false },
      axisLabel: { color: t.texto, fontSize: 12, width: 160, overflow: 'truncate' },
    },
    series: [
      {
        type: 'bar',
        data: items.map(i => i.valor),
        barMaxWidth: 18,
        itemStyle: { color, borderRadius: [0, 4, 4, 0] },
        label: { show: true, position: 'right', color: t.textoSecundario, fontSize: 11, formatter: (p: { value?: unknown }) => formato(Number(p.value)) },
      },
    ],
  };
}

/** Lista de días yyyy-MM-dd de desde a hasta (inclusive). */
export function rangoDias(desde: string, hasta: string): string[] {
  const dias: string[] = [];
  const [a, m, d] = desde.split('-').map(Number);
  const actual = new Date(a, m - 1, d);
  for (let i = 0; i < 3660; i++) {
    const iso = `${actual.getFullYear()}-${`${actual.getMonth() + 1}`.padStart(2, '0')}-${`${actual.getDate()}`.padStart(2, '0')}`;
    if (iso > hasta) break;
    dias.push(iso);
    actual.setDate(actual.getDate() + 1);
  }
  return dias;
}

/** Líneas por día (2px, marcador solo al pasar el mouse). Una serie lleva un lavado de área al 10 %. */
export function lineasPorDia(
  dias: string[],
  series: SerieColumnas[],
  t: TemaGrafica,
  formato: (n: number) => string,
  formatoEje: (n: number) => string = formato,
): EChartsOption {
  const varias = series.length > 1;
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    grid: { left: 4, right: 12, top: varias ? 40 : 12, bottom: 4, containLabel: true },
    legend: varias
      ? { top: 0, left: 0, icon: 'roundRect', itemWidth: 10, itemHeight: 10, itemGap: 16, textStyle: { color: t.textoSecundario, fontSize: 12 } }
      : { show: false },
    tooltip: {
      ...tooltipBase(t),
      trigger: 'axis',
      axisPointer: { type: 'line', lineStyle: { color: t.eje, width: 1 } },
      valueFormatter: (v: unknown) => formato(Number(v)),
    },
    xAxis: {
      type: 'category',
      boundaryGap: false,
      data: dias.map(fmt.dia),
      axisLine: { lineStyle: { color: t.eje } },
      axisTick: { show: false },
      axisLabel: { color: t.textoSecundario, fontSize: 11, hideOverlap: true },
    },
    yAxis: {
      type: 'value',
      splitLine: { lineStyle: { color: t.grilla, width: 1, type: 'solid' } },
      axisLabel: { color: t.textoSecundario, fontSize: 11, formatter: (v: number) => formatoEje(v) },
    },
    series: series.map(s => ({
      name: s.nombre,
      type: 'line' as const,
      data: s.valores,
      showSymbol: false,
      symbol: 'circle',
      symbolSize: 8,
      lineStyle: { width: 2, color: s.color, cap: 'round' as const, join: 'round' as const },
      itemStyle: { color: s.color, borderColor: t.superficie, borderWidth: 2 },
      areaStyle: varias ? undefined : { color: s.color, opacity: 0.1 },
      emphasis: { focus: 'series' as const },
    })),
  };
}

export interface CeldaCalor {
  x: number;
  y: number;
  valor: number;
}

/** Mapa de calor con rampa secuencial de un solo tono (claro = poco, oscuro = mucho). */
export function mapaCalor(
  ejeX: string[],
  ejeY: string[],
  celdas: CeldaCalor[],
  t: TemaGrafica,
  describir: (x: string, y: string, valor: number) => string,
): EChartsOption {
  const max = Math.max(1, ...celdas.map(c => c.valor));
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    grid: { left: 4, right: 12, top: 4, bottom: 44, containLabel: true },
    tooltip: {
      ...tooltipBase(t),
      trigger: 'item',
      formatter: (p: unknown) => {
        const v = (p as { value: number[] }).value;
        return describir(ejeX[v[0]], ejeY[v[1]], v[2]);
      },
    },
    xAxis: {
      type: 'category',
      data: ejeX,
      axisLine: { show: false },
      axisTick: { show: false },
      axisLabel: { color: t.textoSecundario, fontSize: 11, interval: 1 },
    },
    yAxis: {
      type: 'category',
      data: ejeY,
      inverse: true,
      axisLine: { show: false },
      axisTick: { show: false },
      axisLabel: { color: t.textoSecundario, fontSize: 11 },
    },
    visualMap: {
      min: 0,
      max,
      orient: 'horizontal',
      left: 'center',
      bottom: 0,
      itemWidth: 10,
      itemHeight: 160,
      calculable: false,
      text: [fmt.entero(max), '0'],
      textStyle: { color: t.textoSecundario, fontSize: 11 },
      inRange: { color: t.secuencial },
    },
    series: [
      {
        type: 'heatmap',
        data: celdas.filter(c => c.valor > 0).map(c => [c.x, c.y, c.valor]),
        itemStyle: { borderColor: t.superficie, borderWidth: 2, borderRadius: 3 },
        emphasis: { itemStyle: { borderColor: t.texto, borderWidth: 1 } },
      },
    ],
  };
}

export interface PuntoDispersion {
  x: number;
  y: number;
  nombre: string;
  proyectoId: number;
}

export interface SerieDispersion {
  nombre: string;
  color: string;
  puntos: PuntoDispersion[];
}

/** Dispersión: cada punto es una sesión. Máximo 3 colores + "Otros" (regla de pares de la paleta). */
export function dispersion(
  series: SerieDispersion[],
  t: TemaGrafica,
  nombreX: string,
  formatoX: (n: number) => string,
  formatoY: (n: number) => string,
  formatoEjeY: (n: number) => string = formatoY,
): EChartsOption {
  const varias = series.length > 1;
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    grid: { left: 4, right: 16, top: varias ? 40 : 12, bottom: 28, containLabel: true },
    legend: varias
      ? { top: 0, left: 0, icon: 'circle', itemWidth: 10, itemHeight: 10, itemGap: 16, textStyle: { color: t.textoSecundario, fontSize: 12 } }
      : { show: false },
    tooltip: {
      ...tooltipBase(t),
      trigger: 'item',
      formatter: (p: unknown) => {
        const d = (p as { data: { value: number[]; name: string } }).data;
        return `${escaparHtml(d.name)}<br>${formatoX(d.value[0])} ${nombreX.toLowerCase()} · <b>${formatoY(d.value[1])}</b>`;
      },
    },
    xAxis: {
      type: 'value',
      name: nombreX,
      nameLocation: 'middle',
      nameGap: 24,
      nameTextStyle: { color: t.textoSecundario, fontSize: 11 },
      splitLine: { lineStyle: { color: t.grilla, width: 1, type: 'solid' } },
      axisLine: { lineStyle: { color: t.eje } },
      axisLabel: { color: t.textoSecundario, fontSize: 11 },
    },
    yAxis: {
      type: 'value',
      splitLine: { lineStyle: { color: t.grilla, width: 1, type: 'solid' } },
      axisLabel: { color: t.textoSecundario, fontSize: 11, formatter: (v: number) => formatoEjeY(v) },
    },
    series: series.map(s => ({
      name: s.nombre,
      type: 'scatter' as const,
      symbolSize: 10,
      data: s.puntos.map(p => ({ value: [p.x, p.y], name: p.nombre, proyectoId: p.proyectoId })),
      itemStyle: { color: s.color, borderColor: t.superficie, borderWidth: 2, opacity: 0.9 },
      emphasis: { focus: 'series' as const, scale: 1.4 },
    })),
  };
}

const ENTIDADES: Record<string, string> = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };

/** Los títulos de sesión son datos: se escapan antes de ir al tooltip (que es HTML). */
function escaparHtml(texto: string): string {
  return texto.replace(/[&<>"']/g, c => ENTIDADES[c] ?? c);
}

/**
 * Tendencia estilo MACD en dos paneles con el mismo eje de tiempo (no es doble eje: cada panel tiene el suyo).
 * Arriba: valor diario (barras finas) con sus medias exponenciales de 12 y 26 días.
 * Abajo: MACD, línea de señal e histograma (verde = se acelera, rojo = se frena).
 * Cada línea muestra su valor actual en el borde derecho. Zoom con la rueda o con el deslizador.
 */
export function graficaMacd(
  dias: string[],
  valores: number[],
  m: Macd,
  t: TemaGrafica,
  nombreMetrica: string,
  formato: (n: number) => string,
  formatoEje: (n: number) => string,
): EChartsOption {
  const etiquetas = dias.map(fmt.dia);
  const izquierda = 56;
  const derecha = 84;
  const colores = {
    valor: t.otros,
    emaCorta: t.series[2],
    emaLarga: t.series[1],
    macd: t.series[0],
    senal: t.series[4],
    sube: t.series[5],
    baja: t.series[7],
  };
  const linea = (color: string, f: (n: number) => string) => ({
    type: 'line' as const,
    showSymbol: false,
    symbol: 'circle',
    symbolSize: 8,
    lineStyle: { width: 2, color, cap: 'round' as const, join: 'round' as const },
    itemStyle: { color, borderColor: t.superficie, borderWidth: 2 },
    // Valor actual al final de la línea, en una etiqueta del color de la serie (texto blanco dentro del relleno).
    endLabel: {
      show: true,
      formatter: (p: { value?: unknown }) => f(Number(p.value)),
      color: '#ffffff',
      backgroundColor: color,
      padding: [2, 5],
      borderRadius: 3,
      fontSize: 11,
      distance: 6,
    },
    labelLayout: { moveOverlap: 'shiftY' as const },
    tooltip: { valueFormatter: (v: unknown) => f(Number(v)) },
    emphasis: { focus: 'series' as const },
  });
  const ejeX = (grid: number, conEtiquetas: boolean) => ({
    type: 'category' as const,
    gridIndex: grid,
    data: etiquetas,
    axisTick: { show: false },
    axisLine: { lineStyle: { color: t.eje } },
    axisLabel: { show: conEtiquetas, color: t.textoSecundario, fontSize: 11, hideOverlap: true },
  });
  const ejeY = (grid: number, f: (n: number) => string, divisiones: number) => ({
    type: 'value' as const,
    gridIndex: grid,
    splitNumber: divisiones,
    splitLine: { lineStyle: { color: t.grilla, width: 1, type: 'solid' as const } },
    axisLabel: { color: t.textoSecundario, fontSize: 11, formatter: (v: number) => f(v) },
  });

  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    legend: { top: 0, left: 0, icon: 'roundRect', itemWidth: 10, itemHeight: 10, itemGap: 14, textStyle: { color: t.textoSecundario, fontSize: 12 } },
    axisPointer: { link: [{ xAxisIndex: 'all' }] },
    tooltip: {
      ...tooltipBase(t),
      trigger: 'axis',
      axisPointer: { type: 'line', lineStyle: { color: t.eje, width: 1 } },
    },
    grid: [
      { left: izquierda, right: derecha, top: 40, height: '46%' },
      { left: izquierda, right: derecha, top: '64%', bottom: 56 },
    ],
    xAxis: [ejeX(0, false), ejeX(1, true)],
    yAxis: [ejeY(0, formatoEje, 4), ejeY(1, fmt.decimal, 3)],
    dataZoom: [
      { type: 'inside', xAxisIndex: [0, 1] },
      {
        type: 'slider',
        xAxisIndex: [0, 1],
        bottom: 8,
        height: 18,
        borderColor: t.borde,
        fillerColor: t.hover,
        handleStyle: { color: t.superficie, borderColor: t.eje },
        moveHandleStyle: { color: t.eje },
        textStyle: { color: t.textoSecundario, fontSize: 11 },
        dataBackground: { lineStyle: { color: t.eje }, areaStyle: { color: t.grilla } },
      },
    ],
    series: [
      {
        name: nombreMetrica,
        type: 'bar',
        xAxisIndex: 0,
        yAxisIndex: 0,
        data: valores,
        barMaxWidth: 6,
        itemStyle: { color: colores.valor, borderRadius: [2, 2, 0, 0] },
        tooltip: { valueFormatter: (v: unknown) => formato(Number(v)) },
      },
      { ...linea(colores.emaCorta, formato), name: `EMA ${MACD_CORTA} días`, xAxisIndex: 0, yAxisIndex: 0, data: m.emaCorta },
      { ...linea(colores.emaLarga, formato), name: `EMA ${MACD_LARGA} días`, xAxisIndex: 0, yAxisIndex: 0, data: m.emaLarga },
      {
        name: 'Histograma',
        type: 'bar',
        xAxisIndex: 1,
        yAxisIndex: 1,
        barMaxWidth: 6,
        itemStyle: { color: colores.sube },
        data: m.histograma.map(v => ({ value: v, itemStyle: { color: v >= 0 ? colores.sube : colores.baja } })),
        tooltip: { valueFormatter: (v: unknown) => fmt.decimal(Number(v)) },
      },
      { ...linea(colores.macd, fmt.decimal), name: 'MACD', xAxisIndex: 1, yAxisIndex: 1, data: m.macd },
      { ...linea(colores.senal, fmt.decimal), name: `Señal (${MACD_SENAL})`, xAxisIndex: 1, yAxisIndex: 1, data: m.senal },
    ],
  };
}

// ---------- Uso agéntico ----------

export interface PuntoBurbuja {
  nombre: string;
  usos: number;
  tokensPorUso: number;
  tokensTotales: number;
  errores: number;
}

export interface SerieBurbuja {
  nombre: string;
  color: string;
  puntos: PuntoBurbuja[];
}

/**
 * Frecuencia contra peso: x = usos, y = tokens por uso (ambos en escala logarítmica), tamaño = tokens totales.
 * Arriba a la derecha queda lo que se usa mucho y además pesa mucho: lo primero a optimizar.
 * Se rotulan solo los `rotulos` puntos más pesados.
 */
export function burbujas(series: SerieBurbuja[], t: TemaGrafica, rotulos = 8): EChartsOption {
  const todos = series.flatMap(s => s.puntos);
  const maxTotal = Math.max(1, ...todos.map(p => p.tokensTotales));
  const conRotulo = new Set([...todos].sort((a, b) => b.tokensTotales - a.tokensTotales).slice(0, rotulos));
  const tamano = (total: number) => 8 + Math.sqrt(total / maxTotal) * 40;
  const ejeLog = (nombre: string) => ({
    type: 'log' as const,
    logBase: 10,
    name: nombre,
    nameLocation: 'middle' as const,
    nameGap: 28,
    nameTextStyle: { color: t.textoSecundario, fontSize: 11 },
    splitLine: { lineStyle: { color: t.grilla, width: 1, type: 'solid' as const } },
    axisLine: { lineStyle: { color: t.eje } },
    axisLabel: { color: t.textoSecundario, fontSize: 11, formatter: (v: number) => fmt.compacto(v) },
  });
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    grid: { left: 16, right: 24, top: 40, bottom: 36, containLabel: true },
    legend: { top: 0, left: 0, icon: 'circle', itemWidth: 10, itemHeight: 10, itemGap: 16, textStyle: { color: t.textoSecundario, fontSize: 12 } },
    tooltip: {
      ...tooltipBase(t),
      trigger: 'item',
      formatter: (p: unknown) => {
        const e = p as { seriesName: string; data: { punto: PuntoBurbuja } };
        const x = e.data.punto;
        const error = x.usos === 0 ? '' : ` · ${fmt.porcentaje(x.errores / x.usos)} con error`;
        return `<b>${escaparHtml(x.nombre)}</b> · ${escaparHtml(e.seriesName)}<br>`
          + `${fmt.entero(x.usos)} usos${error}<br>`
          + `${fmt.compacto(x.tokensPorUso)} tokens por uso · <b>${fmt.compacto(x.tokensTotales)} en total</b>`;
      },
    },
    xAxis: ejeLog('Usos (escala log)'),
    yAxis: { ...ejeLog('Tokens por uso (escala log)'), nameGap: 44 },
    series: series.map(s => ({
      name: s.nombre,
      type: 'scatter' as const,
      data: s.puntos.map(p => ({
        value: [Math.max(1, p.usos), Math.max(1, p.tokensPorUso)],
        punto: p,
        symbolSize: tamano(p.tokensTotales),
        label: { show: conRotulo.has(p), formatter: p.nombre, position: 'top' as const, color: t.texto, fontSize: 11 },
      })),
      itemStyle: { color: s.color, borderColor: t.superficie, borderWidth: 2, opacity: 0.85 },
      labelLayout: { hideOverlap: true },
      emphasis: { focus: 'series' as const },
    })),
  };
}

export interface NodoArbol {
  nombre: string;
  color: string;
  hijos: ItemBarra[];
}

/** Mapa de árbol en dos niveles (categoría → herramienta). El área es el valor; el color sigue a la categoría. Clic → acerca. */
export function mapaArbol(nodos: NodoArbol[], t: TemaGrafica, formato: (n: number) => string): EChartsOption {
  const total = nodos.reduce((s, n) => s + n.hijos.reduce((a, h) => a + h.valor, 0), 0);
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    tooltip: {
      ...tooltipBase(t),
      trigger: 'item',
      formatter: (p: unknown) => {
        const e = p as { value: number; treePathInfo: { name: string }[] };
        const ruta = e.treePathInfo.slice(1).map(x => escaparHtml(x.name)).join(' › ');
        return `${ruta}<br><b>${formato(e.value)}</b> · ${fmt.porcentaje(total === 0 ? 0 : e.value / total)} del total`;
      },
    },
    series: [
      {
        type: 'treemap',
        roam: false,
        nodeClick: 'zoomToNode',
        top: 32,
        left: 0,
        right: 0,
        bottom: 0,
        breadcrumb: {
          top: 0,
          left: 0,
          itemStyle: { color: t.hover, borderColor: t.borde, textStyle: { color: t.texto } },
        },
        upperLabel: { show: true, height: 22, color: '#ffffff', fontSize: 12, fontWeight: 600 },
        label: {
          show: true,
          color: '#ffffff',
          fontSize: 11,
          formatter: (p: unknown) => {
            const e = p as { name: string; value: number };
            return `${e.name}\n${formato(e.value)}`;
          },
        },
        levels: [
          { itemStyle: { borderWidth: 0, gapWidth: 2 }, upperLabel: { show: false } },
          { itemStyle: { borderColor: t.superficie, borderWidth: 2, gapWidth: 2 } },
          { colorSaturation: [0.45, 0.75], itemStyle: { borderColorSaturation: 0.6, gapWidth: 1, borderWidth: 1 } },
        ],
        data: nodos.map(n => ({
          name: n.nombre,
          itemStyle: { color: n.color },
          children: n.hijos.filter(h => h.valor > 0).map(h => ({ name: h.nombre, value: h.valor })),
        })),
      },
    ],
  };
}

export interface PuntoSesion {
  etiqueta: string;
  titulo: string;
  inicial: number;
  maximo: number;
  compactaciones: number;
}

/**
 * Contexto por sesión en orden cronológico: máximo (área) e inicial (línea), ambos en tokens (mismo eje).
 * Las sesiones que compactaron llevan un rombo sobre su máximo.
 */
export function contextoPorSesion(puntos: PuntoSesion[], t: TemaGrafica): EChartsOption {
  const colores = { maximo: t.series[0], inicial: t.series[2], compacto: t.series[1] };
  const linea = (nombre: string, color: string, datos: number[], area: boolean) => ({
    name: nombre,
    type: 'line' as const,
    data: datos,
    showSymbol: false,
    symbol: 'circle',
    symbolSize: 8,
    lineStyle: { width: 2, color, cap: 'round' as const, join: 'round' as const },
    itemStyle: { color, borderColor: t.superficie, borderWidth: 2 },
    areaStyle: area ? { color, opacity: 0.1 } : undefined,
    emphasis: { focus: 'series' as const },
  });
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    grid: { left: 4, right: 16, top: 40, bottom: 4, containLabel: true },
    legend: { top: 0, left: 0, itemWidth: 10, itemHeight: 10, itemGap: 16, textStyle: { color: t.textoSecundario, fontSize: 12 } },
    tooltip: {
      ...tooltipBase(t),
      trigger: 'axis',
      axisPointer: { type: 'line', lineStyle: { color: t.eje, width: 1 } },
      formatter: (p: unknown) => {
        const lista = p as { dataIndex: number }[];
        const s = puntos[lista[0]?.dataIndex ?? -1];
        if (!s) return '';
        const compacto = s.compactaciones ? `<br>${s.compactaciones} compactación(es)` : '';
        return `<b>${escaparHtml(s.titulo)}</b><br>${escaparHtml(s.etiqueta)}<br>`
          + `Máximo: <b>${fmt.compacto(s.maximo)}</b> · Inicial: ${fmt.compacto(s.inicial)}${compacto}`;
      },
    },
    dataZoom: [{ type: 'inside' }],
    xAxis: {
      type: 'category',
      data: puntos.map(p => p.etiqueta),
      axisLine: { lineStyle: { color: t.eje } },
      axisTick: { show: false },
      axisLabel: { color: t.textoSecundario, fontSize: 11, hideOverlap: true },
    },
    yAxis: {
      type: 'value',
      splitLine: { lineStyle: { color: t.grilla, width: 1, type: 'solid' } },
      axisLabel: { color: t.textoSecundario, fontSize: 11, formatter: (v: number) => fmt.compacto(v) },
    },
    series: [
      linea('Contexto máximo', colores.maximo, puntos.map(p => p.maximo), true),
      linea('Contexto inicial', colores.inicial, puntos.map(p => p.inicial), false),
      {
        name: 'Compactó',
        type: 'scatter',
        symbol: 'diamond',
        symbolSize: 12,
        data: puntos.map(p => (p.compactaciones ? p.maximo : null)),
        itemStyle: { color: colores.compacto, borderColor: t.superficie, borderWidth: 2 },
      },
    ],
  };
}

/** Barras horizontales apiladas: una barra por categoría y un segmento por serie (con leyenda). */
export function barrasApiladasHorizontales(
  categorias: string[],
  series: SerieColumnas[],
  t: TemaGrafica,
  formato: (n: number) => string,
): EChartsOption {
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: FUENTE, color: t.textoSecundario },
    animationDuration: 300,
    grid: { left: 4, right: 24, top: 40, bottom: 4, containLabel: true },
    legend: { top: 0, left: 0, icon: 'roundRect', itemWidth: 10, itemHeight: 10, itemGap: 16, textStyle: { color: t.textoSecundario, fontSize: 12 } },
    tooltip: {
      ...tooltipBase(t),
      trigger: 'axis',
      axisPointer: { type: 'shadow', shadowStyle: { color: t.hover } },
      valueFormatter: (v: unknown) => formato(Number(v)),
    },
    xAxis: {
      type: 'value',
      splitLine: { lineStyle: { color: t.grilla, width: 1, type: 'solid' } },
      axisLabel: { color: t.textoSecundario, fontSize: 11, formatter: (v: number) => formato(v) },
    },
    yAxis: {
      type: 'category',
      inverse: true,
      data: categorias,
      axisLine: { lineStyle: { color: t.eje } },
      axisTick: { show: false },
      axisLabel: { color: t.texto, fontSize: 12, width: 140, overflow: 'truncate' },
    },
    series: series.map(s => ({
      name: s.nombre,
      type: 'bar' as const,
      stack: 'total',
      data: s.valores,
      barMaxWidth: 18,
      itemStyle: { color: s.color, borderColor: t.superficie, borderWidth: 1 },
      emphasis: { focus: 'series' as const },
    })),
  };
}
