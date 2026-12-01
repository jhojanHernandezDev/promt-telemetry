import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { NgxEchartsDirective } from 'ngx-echarts';
import { filter, forkJoin, map, of, switchMap } from 'rxjs';
import { Carga, conEstado } from '../carga';
import { IndicadorComponent } from '../componentes/indicador.component';
import { SelectorComponent } from '../componentes/selector.component';
import { fmt } from '../formato';
import { ModoComposicion, MODOS_COMPOSICION, Opcion, valoresPorDia } from '../graficas/metricas';
import {
  barrasApiladasHorizontales, barrasHorizontales, burbujas, columnasPorDia, contextoPorSesion, mapaArbol, NodoArbol, rangoDias,
  SerieBurbuja, SerieColumnas,
} from '../graficas/opciones';
import { TemaService } from '../graficas/tema.service';
import { IngestaService } from '../ingesta.service';
import { ElementoUso, Filtro, ResumenAgentico } from '../modelos';
import { fechaIso, PeriodoService } from '../periodo.service';
import { TelemetriaService } from '../telemetria.service';
import { recomendar } from './recomendaciones';

interface DatosAgentica {
  resumen: ResumenAgentico;
  inventario: ElementoUso[] | null; // solo con un proyecto elegido
}

interface FilaComposicion {
  categoria: string;
  tokens: number;
  tokensPorSesion: number;
  porcentaje: number;
  eventos: number;
  color: string;
}

/** Categorías de contexto con color propio; el resto se agrupa en "Otros" en la barra. */
const MAX_COLORES = 7;
/** Ventana de contexto de los modelos actuales (Opus 5.5, Sonnet 5.5). */
const VENTANA_CONTEXTO = 1_000_000;
const TODAS = 'Todas';
const TODOS = 'Todos';
const TODOS_PARAM = 'todos';
const CLAVE_PROYECTO = 'agentica.proyecto';

/**
 * Orden fijo de las categorías de herramientas: cada una conserva su color en todas las gráficas.
 * Las que pasan de 7 se pintan con el neutro de "Otras".
 */
const ORDEN_CATEGORIAS = ['Terminal', 'Edición', 'Lectura y búsqueda', 'MCP', 'Skill', 'Subagente', 'Web'];
const OTRAS = 'Otras';

type MedidaHerramienta = 'usos' | 'tokens' | 'errores';
const MEDIDAS_HERRAMIENTA: Opcion<MedidaHerramienta>[] = [
  { valor: 'usos', etiqueta: 'Usos' },
  { valor: 'tokens', etiqueta: 'Tokens al contexto' },
  { valor: 'errores', etiqueta: 'Errores' },
];

type MedidaInventario = 'tokens' | 'elementos';
const MEDIDAS_INVENTARIO: Opcion<MedidaInventario>[] = [
  { valor: 'tokens', etiqueta: 'Tokens' },
  { valor: 'elementos', etiqueta: 'Elementos' },
];

/** Herramientas con al menos estos usos entran a la gráfica de errores (menos usos dan tasas engañosas). */
const MIN_USOS_ERROR = 5;

@Component({
  selector: 'app-agentica',
  standalone: true,
  imports: [NgxEchartsDirective, IndicadorComponent, SelectorComponent, RouterLink],
  templateUrl: './agentica.component.html',
})
export class AgenticaComponent {
  private readonly api = inject(TelemetriaService);
  private readonly periodo = inject(PeriodoService);
  private readonly ingesta = inject(IngestaService);
  private readonly temaSrv = inject(TemaService);
  private readonly router = inject(Router);
  protected readonly fmt = fmt;
  protected readonly ventana = VENTANA_CONTEXTO;

  /** Valor de ?proyecto=: un id, 'todos' o null si no viene. */
  private readonly parametro = toSignal(inject(ActivatedRoute).queryParamMap.pipe(map(p => p.get('proyecto'))), { initialValue: null });
  private readonly proyectosCarga = toSignal(this.api.proyectos(), { initialValue: null });
  protected readonly proyectos = computed(() =>
    [...(this.proyectosCarga() ?? [])].sort((a, b) => (b.ultimaActividad ?? '').localeCompare(a.ultimaActividad ?? '')),
  );

  /**
   * Proyecto analizado: cada uno tiene su propia estructura de IA, así que por defecto no se mezclan.
   * Sin parámetro se abre el último elegido (localStorage) o el de actividad más reciente.
   * null = todos los proyectos juntos; undefined = aún no se sabe (cargando la lista).
   */
  protected readonly proyectoId = computed<number | null | undefined>(() => {
    const valor = this.parametro();
    if (valor === TODOS_PARAM) return null;
    if (valor && !Number.isNaN(Number(valor))) return Number(valor);
    const lista = this.proyectosCarga();
    if (lista === null) return undefined;
    const guardado = Number(localStorage.getItem(CLAVE_PROYECTO));
    return lista.find(p => p.id === guardado)?.id ?? this.proyectos()[0]?.id ?? null;
  });

  protected readonly proyectoActual = computed(() => this.proyectos().find(p => p.id === this.proyectoId()) ?? null);

  protected readonly categoriaSel = signal<string>(TODAS);
  protected readonly tipoSel = signal<string>(TODOS);

  protected readonly medidasHerramienta = MEDIDAS_HERRAMIENTA;
  protected readonly medidasArbol = MEDIDAS_HERRAMIENTA.slice(0, 2);
  protected readonly modosContexto = MODOS_COMPOSICION;
  protected readonly medidasInventario = MEDIDAS_INVENTARIO;
  protected readonly medidaDiaria = signal<MedidaHerramienta>('usos');
  protected readonly medidaArbol = signal<MedidaHerramienta>('tokens');
  protected readonly modoContexto = signal<ModoComposicion>('absoluto');
  protected readonly medidaInventario = signal<MedidaInventario>('tokens');

  /** null mientras no se sabe qué proyecto abrir: así no se consulta "todos" para luego descartarlo. */
  private readonly consulta = computed(() => {
    const proyectoId = this.proyectoId();
    if (proyectoId === undefined) return null;
    return {
      filtro: { desde: this.periodo.desde(), hasta: null, proyectoId } as Filtro,
      version: this.ingesta.version(),
    };
  });

  protected readonly carga = toSignal(
    toObservable(this.consulta).pipe(
      filter((c): c is NonNullable<typeof c> => c !== null),
      switchMap(({ filtro }) =>
        conEstado(
          forkJoin({
            resumen: this.api.resumenAgentico(filtro),
            inventario: filtro.proyectoId != null ? this.api.inventario(filtro) : of(null),
          }),
        ),
      ),
    ),
    { initialValue: { estado: 'cargando' } as Carga<DatosAgentica> },
  );

  protected readonly datos = computed(() => {
    const c = this.carga();
    return c.estado === 'ok' ? c.datos : null;
  });

  protected readonly mensajeError = computed(() => {
    const c = this.carga();
    return c.estado === 'error' ? c.mensaje : null;
  });

  private readonly nombresProyecto = computed(() => new Map(this.proyectos().map(p => [p.id, p.nombre] as [number, string])));

  protected nombreProyecto(id: number): string {
    return this.nombresProyecto().get(id) ?? `Proyecto ${id}`;
  }

  /** id del proyecto o null para todos juntos. */
  protected cambiarProyecto(id: number | null): void {
    this.categoriaSel.set(TODAS);
    this.tipoSel.set(TODOS);
    if (id !== null) localStorage.setItem(CLAVE_PROYECTO, `${id}`);
    this.router.navigate([], { queryParams: { proyecto: id ?? TODOS_PARAM }, queryParamsHandling: 'merge' });
  }

  // ---------- Composición del contexto (como /context, pero acumulado en el periodo) ----------

  protected readonly composicion = computed(() => {
    const d = this.datos();
    const t = this.temaSrv.tema();
    if (!d) return { total: 0, filas: [] as FilaComposicion[], segmentos: [] as FilaComposicion[] };

    const ordenadas = [...d.resumen.contexto].filter(c => c.tokens > 0).sort((a, b) => b.tokens - a.tokens);
    const total = ordenadas.reduce((s, c) => s + c.tokens, 0);
    const filas: FilaComposicion[] = ordenadas.map((c, i) => ({
      categoria: c.categoria,
      tokens: c.tokens,
      tokensPorSesion: c.tokensPorSesion,
      porcentaje: total === 0 ? 0 : c.tokens / total,
      eventos: c.eventos,
      color: i < MAX_COLORES ? t.series[i] : t.otros,
    }));

    const resto = filas.slice(MAX_COLORES);
    const segmentos = filas.slice(0, MAX_COLORES);
    if (resto.length > 0) {
      const tokens = resto.reduce((s, f) => s + f.tokens, 0);
      segmentos.push({
        categoria: 'Otros', tokens, tokensPorSesion: resto.reduce((s, f) => s + f.tokensPorSesion, 0),
        porcentaje: total === 0 ? 0 : tokens / total, eventos: resto.reduce((s, f) => s + f.eventos, 0), color: t.otros,
      });
    }
    return { total, filas, segmentos };
  });

  // ---------- Herramientas ----------

  protected readonly opcionesCategoria = computed<Opcion<string>[]>(() => [
    { valor: TODAS, etiqueta: TODAS },
    ...(this.datos()?.resumen.categorias ?? []).map(c => ({ valor: c.categoria, etiqueta: c.categoria })),
  ]);

  protected readonly detalleFiltrado = computed(() => {
    const d = this.datos();
    if (!d) return [];
    const cat = this.categoriaSel();
    return cat === TODAS ? d.resumen.detalle : d.resumen.detalle.filter(x => x.categoria === cat);
  });

  /** Categoría tal como se grafica: las que no tienen color propio se juntan en "Otras". */
  private grupo(categoria: string): string {
    return ORDEN_CATEGORIAS.includes(categoria) ? categoria : OTRAS;
  }

  protected colorCategoria(categoria: string): string {
    const t = this.temaSrv.tema();
    const i = ORDEN_CATEGORIAS.indexOf(categoria);
    return i >= 0 ? t.series[i] : t.otros;
  }

  /** Días del periodo (o desde el primer dato si el periodo es "Todo"). */
  private readonly dias = computed(() => {
    const d = this.datos();
    if (!d) return [];
    const filas = [...d.resumen.herramientasDiarias, ...d.resumen.contextoDiario];
    const desde = this.periodo.desde() ?? filas.reduce<string | null>((min, f) => (min === null || f.dia < min ? f.dia : min), null);
    return desde ? rangoDias(desde, fechaIso(new Date())) : [];
  });

  /** Herramientas por día, apiladas por categoría. */
  protected readonly graficaHerramientasDiaria = computed(() => {
    const d = this.datos();
    const dias = this.dias();
    if (!d || dias.length === 0) return null;
    const medida = this.medidaDiaria();
    const leer = (f: { usos: number; tokens: number; errores: number }) => f[medida];
    const grupos = [...ORDEN_CATEGORIAS, OTRAS];
    const series: SerieColumnas[] = grupos
      .map(g => ({
        nombre: g,
        color: this.colorCategoria(g),
        valores: valoresPorDia(dias, d.resumen.herramientasDiarias.filter(f => this.grupo(f.categoria) === g), leer),
      }))
      .filter(s => s.valores.some(v => v > 0));
    if (series.length === 0) return null;
    const formato = medida === 'tokens' ? fmt.compacto : fmt.entero;
    return columnasPorDia(dias, series, this.temaSrv.tema(), formato);
  });

  /** Lo que entró al contexto por día, con los mismos colores de la barra de composición. */
  protected readonly graficaContextoDiario = computed(() => {
    const d = this.datos();
    const dias = this.dias();
    if (!d || dias.length === 0) return null;
    const t = this.temaSrv.tema();
    const conColor = this.composicion().filas.slice(0, MAX_COLORES);
    const propias = new Set(conColor.map(f => f.categoria));
    const series: SerieColumnas[] = [
      ...conColor.map(f => ({
        nombre: f.categoria,
        color: f.color,
        valores: valoresPorDia(dias, d.resumen.contextoDiario.filter(x => x.categoria === f.categoria), x => x.tokens),
      })),
      { nombre: 'Otros', color: t.otros, valores: valoresPorDia(dias, d.resumen.contextoDiario.filter(x => !propias.has(x.categoria)), x => x.tokens) },
    ].filter(s => s.valores.some(v => v > 0));
    if (series.length === 0) return null;

    const porcentaje = this.modoContexto() === 'porcentaje';
    if (porcentaje) {
      dias.forEach((_, i) => {
        const total = series.reduce((s, serie) => s + serie.valores[i], 0);
        if (total > 0) series.forEach(serie => (serie.valores[i] /= total));
      });
    }
    return porcentaje ? columnasPorDia(dias, series, t, fmt.porcentaje) : columnasPorDia(dias, series, t, fmt.compacto);
  });

  /** Categoría → herramienta (o servidor MCP, skill, subagente). Clic en un bloque para acercar. */
  protected readonly graficaArbol = computed(() => {
    const d = this.datos();
    if (!d || d.resumen.detalle.length === 0) return null;
    const tokens = this.medidaArbol() === 'tokens';
    const nodos: NodoArbol[] = d.resumen.categorias.map(c => ({
      nombre: c.categoria,
      color: this.colorCategoria(c.categoria),
      hijos: d.resumen.detalle
        .filter(x => x.categoria === c.categoria)
        .map(x => ({ nombre: x.nombre, valor: tokens ? x.tokensTotales : x.usos })),
    }));
    return mapaArbol(nodos, this.temaSrv.tema(), tokens ? fmt.compacto : fmt.entero);
  });

  /**
   * Frecuencia contra peso. Máximo 3 colores (las 3 categorías que más tokens meten) y el resto en "Otras",
   * para que los colores se distingan en una dispersión.
   */
  protected readonly graficaBurbujas = computed(() => {
    const d = this.datos();
    if (!d || d.resumen.detalle.length === 0) return null;
    const t = this.temaSrv.tema();
    const principales = [...d.resumen.categorias].sort((a, b) => b.tokens - a.tokens).slice(0, 3).map(c => c.categoria);
    const punto = (x: (typeof d.resumen.detalle)[number]) => ({
      nombre: x.nombre, usos: x.usos, tokensPorUso: x.tokensPromedio, tokensTotales: x.tokensTotales, errores: x.errores,
    });
    const series: SerieBurbuja[] = [
      ...principales.map(c => ({ nombre: c, color: this.colorCategoria(c), puntos: d.resumen.detalle.filter(x => x.categoria === c).map(punto) })),
      { nombre: OTRAS, color: t.otros, puntos: d.resumen.detalle.filter(x => !principales.includes(x.categoria)).map(punto) },
    ].filter(s => s.puntos.length > 0);
    return burbujas(series, t);
  });

  /** Tasa de error de las herramientas con al menos MIN_USOS_ERROR usos y algún error. */
  protected readonly erroresHerramientas = computed(() =>
    (this.datos()?.resumen.detalle ?? [])
      .filter(x => x.usos >= MIN_USOS_ERROR && x.errores > 0)
      .sort((a, b) => b.errores / b.usos - a.errores / a.usos)
      .slice(0, 12),
  );

  protected readonly graficaErrores = computed(() => {
    const lista = this.erroresHerramientas();
    if (lista.length === 0) return null;
    const t = this.temaSrv.tema();
    const items = lista.map(x => ({ nombre: `${x.nombre} (${fmt.entero(x.errores)} de ${fmt.entero(x.usos)})`, valor: x.errores / x.usos }));
    return barrasHorizontales(items, t, fmt.porcentaje, t.series[7]);
  });

  protected tasaError(errores: number, usos: number): string {
    return usos === 0 ? '—' : fmt.porcentaje(errores / usos);
  }

  // ---------- Inventario vs uso ----------

  protected readonly opcionesTipo = computed<Opcion<string>[]>(() => {
    const tipos = [...new Set((this.datos()?.inventario ?? []).map(e => e.tipo))];
    return [{ valor: TODOS, etiqueta: TODOS }, ...tipos.map(t => ({ valor: t, etiqueta: t }))];
  });

  protected readonly inventarioFiltrado = computed(() => {
    const inv = this.datos()?.inventario ?? [];
    const tipo = this.tipoSel();
    return tipo === TODOS ? inv : inv.filter(e => e.tipo === tipo);
  });

  protected readonly resumenInventario = computed(() => {
    const inv = this.datos()?.inventario ?? [];
    return {
      elementos: inv.length,
      sinUso: inv.filter(e => e.usos === 0 && !e.siempreCargado).length,
      tokensSiempre: inv.filter(e => e.siempreCargado).reduce((s, e) => s + e.tokens, 0),
      tokensTotales: inv.reduce((s, e) => s + e.tokens, 0),
    };
  });

  /** Peso de la estructura por tipo, partido por estado: muestra cuánto de lo que existe no se está usando. */
  protected readonly graficaInventario = computed(() => {
    const inv = this.datos()?.inventario ?? [];
    if (inv.length === 0) return null;
    const t = this.temaSrv.tema();
    const tipos = [...new Set(inv.map(e => e.tipo))];
    const tokens = this.medidaInventario() === 'tokens';
    const estados: { texto: string; color: string }[] = [
      { texto: '● Siempre en contexto', color: t.series[0] },
      { texto: '✓ En uso', color: t.series[2] },
      { texto: '◐ Poco uso', color: t.series[3] },
      { texto: '⚠ Sin uso', color: t.series[7] },
    ];
    const series: SerieColumnas[] = estados
      .map(es => ({
        nombre: es.texto,
        color: es.color,
        valores: tipos.map(tipo =>
          inv
            .filter(e => e.tipo === tipo && this.textoEstado(e) === es.texto)
            .reduce((s, e) => s + (tokens ? e.tokens : 1), 0),
        ),
      }))
      .filter(s => s.valores.some(v => v > 0));
    return barrasApiladasHorizontales(tipos, series, t, tokens ? fmt.compacto : fmt.entero);
  });

  private textoEstado(e: ElementoUso): string {
    const est = this.estado(e);
    return `${est.icono} ${est.texto}`;
  }

  /** Estado con ícono + texto: nunca solo color. */
  protected estado(e: ElementoUso): { clase: string; icono: string; texto: string } {
    if (e.siempreCargado) return { clase: 'estado--info', icono: '●', texto: 'Siempre en contexto' };
    if (e.usos === 0) return { clase: 'estado--alerta', icono: '⚠', texto: 'Sin uso' };
    if (e.usos <= 2) return { clase: 'estado--medio', icono: '◐', texto: 'Poco uso' };
    return { clase: 'estado--ok', icono: '✓', texto: 'En uso' };
  }

  // ---------- Sesiones y recomendaciones ----------

  /** Sesiones en orden cronológico (el API las manda de la más reciente a la más vieja). */
  protected readonly graficaSesiones = computed(() => {
    const sesiones = this.datos()?.resumen.sesiones ?? [];
    if (sesiones.length === 0) return null;
    const puntos = [...sesiones].reverse().map(s => ({
      etiqueta: fmt.fechaHora(s.inicio),
      titulo: s.titulo ?? 'Sin título',
      inicial: s.contextoInicial,
      maximo: s.contextoMaximo,
      compactaciones: s.compactaciones,
    }));
    return contextoPorSesion(puntos, this.temaSrv.tema());
  });

  protected readonly maximoSesion = computed(() => Math.max(1, ...(this.datos()?.resumen.sesiones ?? []).map(s => s.contextoMaximo)));

  protected readonly recomendaciones = computed(() => {
    const d = this.datos();
    return d ? recomendar(d.resumen, d.inventario) : [];
  });

  protected altoBarras(n: number): number {
    return Math.max(n, 1) * 30 + 16;
  }
}
