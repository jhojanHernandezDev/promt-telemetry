import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import type { ECElementEvent } from 'echarts';
import { NgxEchartsDirective } from 'ngx-echarts';
import { forkJoin, switchMap } from 'rxjs';
import { Carga, conEstado } from '../carga';
import { IndicadorComponent } from '../componentes/indicador.component';
import { SelectorComponent } from '../componentes/selector.component';
import { fmt } from '../formato';
import {
  acumular, CAMPOS_ACTIVIDAD, CampoActividad, celdasActividad, DIAS_SEMANA, HORAS, metrica, METRICAS, MetricaDiaria,
  ModoComposicion, MODOS_COMPOSICION, opcionesMacd, seriesComposicion, seriesPorProyecto, VistaEvolucion, VISTAS,
} from '../graficas/metricas';
import {
  barrasHorizontales, columnasPorDia, dispersion, lineasPorDia, mapaCalor, rangoDias, SerieDispersion,
} from '../graficas/opciones';
import { TemaService } from '../graficas/tema.service';
import { IngestaService } from '../ingesta.service';
import { Actividad, Conteo, DiaProyecto, Filtro, Modelo, Proyecto, Resumen, Sesion } from '../modelos';
import { fechaIso, PeriodoService } from '../periodo.service';
import { TelemetriaService } from '../telemetria.service';

interface DatosResumen {
  resumen: Resumen;
  diario: DiaProyecto[];
  modelos: Modelo[];
  herramientas: Conteo[];
  proyectos: Proyecto[];
  actividad: Actividad[];
  sesiones: Sesion[];
  /** Todo el historial por día (el MACD necesita días previos al periodo). */
  historico: DiaProyecto[];
}

interface FilaDia {
  dia: string;
  costoUsd: number;
  prompts: number;
  llamadas: number;
}

/** Proyectos con color propio; el resto se agrupa en "Otros" (la paleta no se recorre en ciclo). */
const MAX_PROYECTOS_CON_COLOR = 7;
/** En la dispersión solo los 3 primeros colores se distinguen bien entre todos los pares. */
const MAX_PROYECTOS_DISPERSION = 3;

@Component({
  selector: 'app-resumen',
  standalone: true,
  imports: [NgxEchartsDirective, IndicadorComponent, SelectorComponent, RouterLink],
  templateUrl: './resumen.component.html',
})
export class ResumenComponent {
  private readonly api = inject(TelemetriaService);
  private readonly periodo = inject(PeriodoService);
  private readonly ingesta = inject(IngestaService);
  private readonly temaSrv = inject(TemaService);
  private readonly router = inject(Router);
  protected readonly fmt = fmt;

  // Opciones de vista (no recargan datos: solo cambian la gráfica)
  protected readonly metricas = METRICAS;
  protected readonly vistas = VISTAS;
  protected readonly modosComposicion = MODOS_COMPOSICION;
  protected readonly camposActividad = CAMPOS_ACTIVIDAD;
  protected readonly metricaSel = signal<MetricaDiaria>('costo');
  protected readonly vistaSel = signal<VistaEvolucion>('diario');
  protected readonly modoComposicion = signal<ModoComposicion>('absoluto');
  protected readonly campoActividad = signal<CampoActividad>('prompts');
  protected readonly metricaMacd = signal<MetricaDiaria>('costo');

  private readonly consulta = computed(() => ({
    filtro: { desde: this.periodo.desde(), hasta: null, proyectoId: null } as Filtro,
    version: this.ingesta.version(),
  }));

  protected readonly carga = toSignal(
    toObservable(this.consulta).pipe(
      switchMap(({ filtro }) =>
        conEstado(
          forkJoin({
            resumen: this.api.resumen(filtro),
            diario: this.api.diario(filtro),
            modelos: this.api.modelos(filtro),
            herramientas: this.api.herramientas(filtro),
            proyectos: this.api.proyectos(),
            actividad: this.api.actividad(filtro),
            sesiones: this.api.sesiones(filtro, 500),
            historico: this.api.diario({ desde: null, hasta: null, proyectoId: null }),
          }),
        ),
      ),
    ),
    { initialValue: { estado: 'cargando' } as Carga<DatosResumen> },
  );

  protected readonly datos = computed(() => {
    const c = this.carga();
    return c.estado === 'ok' ? c.datos : null;
  });

  protected readonly mensajeError = computed(() => {
    const c = this.carga();
    return c.estado === 'error' ? c.mensaje : null;
  });

  /** Proyectos ordenados por costo histórico: el orden (y por tanto el color) no cambia con el periodo. */
  private readonly ranking = computed(() => {
    const d = this.datos();
    return d ? [...d.proyectos].sort((a, b) => b.costoUsd - a.costoUsd) : [];
  });

  protected readonly colores = computed(() => {
    const t = this.temaSrv.tema();
    return new Map(this.ranking().slice(0, MAX_PROYECTOS_CON_COLOR).map((p, i) => [p.id, t.series[i]] as [number, string]));
  });

  private readonly nombres = computed(() => new Map((this.datos()?.proyectos ?? []).map(p => [p.id, p.nombre] as [number, string])));
  private readonly idPorNombre = computed(() => new Map((this.datos()?.proyectos ?? []).map(p => [p.nombre, p.id] as [string, number])));

  protected colorDe(id: number): string {
    return this.colores().get(id) ?? this.temaSrv.tema().otros;
  }

  private readonly dias = computed(() => {
    const d = this.datos();
    if (!d) return [];
    const hasta = fechaIso(new Date());
    const desde = this.periodo.desde() ?? d.diario.reduce<string | null>((min, f) => (min === null || f.dia < min ? f.dia : min), null);
    return desde ? rangoDias(desde, hasta) : [];
  });

  protected readonly tablaDiaria = computed<FilaDia[]>(() => {
    const d = this.datos();
    if (!d) return [];
    const filas = new Map(this.dias().map(dia => [dia, { dia, costoUsd: 0, prompts: 0, llamadas: 0 }]));
    for (const f of d.diario) {
      const fila = filas.get(f.dia);
      if (!fila) continue;
      fila.costoUsd += f.costoUsd;
      fila.prompts += f.prompts;
      fila.llamadas += f.llamadas;
    }
    return [...filas.values()].reverse();
  });

  protected readonly tituloEvolucion = computed(() =>
    `${metrica(this.metricaSel()).etiqueta} ${this.vistaSel() === 'acumulado' ? 'acumulado' : 'por día'}`);

  /** Evolución por proyecto: columnas apiladas por día o líneas acumuladas. Clic en una serie → su proyecto. */
  protected readonly graficaEvolucion = computed(() => {
    const d = this.datos();
    if (!d) return null;
    const t = this.temaSrv.tema();
    const m = metrica(this.metricaSel());
    const dias = this.dias();
    const series = seriesPorProyecto(dias, d.diario, this.colores(), this.nombres(), t.otros, m.leer);
    if (this.vistaSel() === 'acumulado') {
      return lineasPorDia(dias, series.map(s => ({ ...s, valores: acumular(s.valores) })), t, m.formato, m.eje);
    }
    return columnasPorDia(dias, series, t, m.formato, m.eje);
  });

  protected readonly graficaComposicion = computed(() => {
    const d = this.datos();
    if (!d) return null;
    const t = this.temaSrv.tema();
    const modo = this.modoComposicion();
    const series = seriesComposicion(this.dias(), d.diario, t, modo);
    return modo === 'porcentaje'
      ? columnasPorDia(this.dias(), series, t, fmt.porcentaje)
      : columnasPorDia(this.dias(), series, t, fmt.compacto);
  });

  protected readonly graficaActividad = computed(() => {
    const d = this.datos();
    if (!d) return null;
    const campo = this.campoActividad();
    const unidad = campo === 'prompts' ? 'prompts' : 'respuestas';
    return mapaCalor(HORAS, DIAS_SEMANA, celdasActividad(d.actividad, campo), this.temaSrv.tema(),
      (hora, dia, n) => `${dia} · ${hora}:00<br><b>${fmt.entero(n)}</b> ${unidad}`);
  });

  /** Cada sesión es un punto: prompts contra costo. Clic → proyecto de la sesión. */
  protected readonly graficaSesiones = computed(() => {
    const d = this.datos();
    if (!d) return null;
    const t = this.temaSrv.tema();
    const conColor = this.ranking().slice(0, MAX_PROYECTOS_DISPERSION);
    const series: SerieDispersion[] = conColor.map((p, i) => ({ nombre: p.nombre, color: t.series[i], puntos: [] }));
    const otros: SerieDispersion = { nombre: 'Otros', color: t.otros, puntos: [] };
    const indice = new Map(conColor.map((p, i) => [p.id, i] as [number, number]));
    for (const s of d.sesiones) {
      const i = indice.get(s.proyectoId);
      (i === undefined ? otros : series[i]).puntos.push({
        x: s.prompts,
        y: s.costoUsd,
        nombre: s.titulo ?? 'Sin título',
        proyectoId: s.proyectoId,
      });
    }
    return dispersion([...series, otros].filter(s => s.puntos.length > 0), t, 'Prompts', fmt.entero, fmt.usd, v => `$${v}`);
  });

  protected readonly tituloMacd = computed(() => `Tendencia de ${metrica(this.metricaMacd()).etiqueta.toLowerCase()} (MACD 12/26/9)`);

  /** MACD de la métrica elegida, sumando todos los proyectos. */
  protected readonly graficaMacd = computed(() => {
    const d = this.datos();
    if (!d) return null;
    return opcionesMacd(d.historico, metrica(this.metricaMacd()), this.periodo.desde(), fechaIso(new Date()), this.temaSrv.tema());
  });

  protected readonly graficaModelos = computed(() => {
    const d = this.datos();
    if (!d) return null;
    return barrasHorizontales(d.modelos.map(m => ({ nombre: m.modelo, valor: m.costoUsd })), this.temaSrv.tema(), fmt.usd);
  });

  protected readonly graficaHerramientas = computed(() => {
    const d = this.datos();
    if (!d) return null;
    return barrasHorizontales(d.herramientas.map(h => ({ nombre: h.nombre, valor: h.total })), this.temaSrv.tema(), fmt.entero);
  });

  protected abrirSerie(e: ECElementEvent): void {
    const id = this.idPorNombre().get(e.seriesName ?? '');
    if (id !== undefined) this.router.navigate(['/proyectos', id]);
  }

  protected abrirSesion(e: ECElementEvent): void {
    const id = (e.data as unknown as { proyectoId?: number } | undefined)?.proyectoId;
    if (id !== undefined) this.router.navigate(['/proyectos', id]);
  }

  /** Alto de una gráfica de barras horizontales según el número de barras. */
  protected altoBarras(n: number): number {
    return Math.max(n, 1) * 30 + 16;
  }
}
