import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { NgxEchartsDirective } from 'ngx-echarts';
import { forkJoin, map, switchMap } from 'rxjs';
import { Carga, conEstado } from '../carga';
import { IndicadorComponent } from '../componentes/indicador.component';
import { SelectorComponent } from '../componentes/selector.component';
import { fmt } from '../formato';
import {
  acumular, CAMPOS_ACTIVIDAD, CampoActividad, celdasActividad, DIAS_SEMANA, HORAS, metrica, METRICAS, MetricaDiaria,
  ModoComposicion, MODOS_COMPOSICION, opcionesMacd, seriesComposicion, valoresPorDia, VistaEvolucion, VISTAS,
} from '../graficas/metricas';
import { barrasHorizontales, columnasPorDia, dispersion, lineasPorDia, mapaCalor, rangoDias } from '../graficas/opciones';
import { TemaService } from '../graficas/tema.service';
import { IngestaService } from '../ingesta.service';
import { Actividad, Archivo, CambiosDia, Conteo, DiaProyecto, Filtro, Proyecto, Resumen, Sesion } from '../modelos';
import { fechaIso, PeriodoService } from '../periodo.service';
import { TelemetriaService } from '../telemetria.service';

interface DatosProyecto {
  proyecto: Proyecto;
  resumen: Resumen;
  diario: DiaProyecto[];
  herramientas: Conteo[];
  archivos: Archivo[];
  sesiones: Sesion[];
  cambios: CambiosDia[];
  actividad: Actividad[];
  carpetas: Conteo[];
  /** Todo el historial por día del proyecto (el MACD necesita días previos al periodo). */
  historico: DiaProyecto[];
}

/** Sesiones que se listan en la tabla; la dispersión usa todas las del periodo (hasta 500). */
const SESIONES_EN_TABLA = 50;

@Component({
  selector: 'app-proyecto',
  standalone: true,
  imports: [NgxEchartsDirective, IndicadorComponent, SelectorComponent, RouterLink],
  templateUrl: './proyecto.component.html',
})
export class ProyectoComponent {
  private readonly api = inject(TelemetriaService);
  private readonly periodo = inject(PeriodoService);
  private readonly ingesta = inject(IngestaService);
  private readonly temaSrv = inject(TemaService);
  protected readonly fmt = fmt;
  protected readonly sesionesEnTabla = SESIONES_EN_TABLA;

  protected readonly metricas = METRICAS;
  protected readonly vistas = VISTAS;
  protected readonly modosComposicion = MODOS_COMPOSICION;
  protected readonly camposActividad = CAMPOS_ACTIVIDAD;
  protected readonly metricaSel = signal<MetricaDiaria>('costo');
  protected readonly vistaSel = signal<VistaEvolucion>('diario');
  protected readonly modoComposicion = signal<ModoComposicion>('absoluto');
  protected readonly campoActividad = signal<CampoActividad>('prompts');
  protected readonly metricaMacd = signal<MetricaDiaria>('costo');

  private readonly id = toSignal(inject(ActivatedRoute).paramMap.pipe(map(p => Number(p.get('id')))), { initialValue: NaN });

  private readonly consulta = computed(() => ({
    id: this.id(),
    filtro: { desde: this.periodo.desde(), hasta: null, proyectoId: this.id() } as Filtro,
    version: this.ingesta.version(),
  }));

  protected readonly carga = toSignal(
    toObservable(this.consulta).pipe(
      switchMap(({ id, filtro }) =>
        conEstado(
          forkJoin({
            proyecto: this.api.proyecto(id),
            resumen: this.api.resumen(filtro),
            diario: this.api.diario(filtro),
            herramientas: this.api.herramientas(filtro),
            archivos: this.api.archivos(filtro),
            sesiones: this.api.sesiones(filtro, 500),
            cambios: this.api.cambios(filtro),
            actividad: this.api.actividad(filtro),
            carpetas: this.api.carpetas(filtro),
            historico: this.api.diario({ desde: null, hasta: null, proyectoId: id }),
          }),
        ),
      ),
    ),
    { initialValue: { estado: 'cargando' } as Carga<DatosProyecto> },
  );

  protected readonly datos = computed(() => {
    const c = this.carga();
    return c.estado === 'ok' ? c.datos : null;
  });

  protected readonly mensajeError = computed(() => {
    const c = this.carga();
    return c.estado === 'error' ? c.mensaje : null;
  });

  private readonly dias = computed(() => {
    const d = this.datos();
    if (!d) return [];
    const hasta = fechaIso(new Date());
    const desde = this.periodo.desde() ?? d.diario.reduce<string | null>((min, f) => (min === null || f.dia < min ? f.dia : min), null);
    return desde ? rangoDias(desde, hasta) : [];
  });

  protected readonly tituloEvolucion = computed(() =>
    `${metrica(this.metricaSel()).etiqueta} ${this.vistaSel() === 'acumulado' ? 'acumulado' : 'por día'}`);

  protected readonly graficaEvolucion = computed(() => {
    const d = this.datos();
    if (!d) return null;
    const t = this.temaSrv.tema();
    const m = metrica(this.metricaSel());
    const dias = this.dias();
    const valores = valoresPorDia(dias, d.diario, m.leer);
    if (this.vistaSel() === 'acumulado') {
      return lineasPorDia(dias, [{ nombre: m.etiqueta, color: t.series[0], valores: acumular(valores) }], t, m.formato, m.eje);
    }
    return columnasPorDia(dias, [{ nombre: m.etiqueta, color: t.series[0], valores }], t, m.formato, m.eje);
  });

  protected readonly graficaComposicion = computed(() => {
    const d = this.datos();
    if (!d) return null;
    const t = this.temaSrv.tema();
    const modo = this.modoComposicion();
    const series = seriesComposicion(this.dias(), d.diario, t, modo);
    return columnasPorDia(this.dias(), series, t, modo === 'porcentaje' ? fmt.porcentaje : fmt.compacto);
  });

  protected readonly graficaActividad = computed(() => {
    const d = this.datos();
    if (!d) return null;
    const campo = this.campoActividad();
    return mapaCalor(HORAS, DIAS_SEMANA, celdasActividad(d.actividad, campo), this.temaSrv.tema(),
      (hora, dia, n) => `${dia} · ${hora}:00<br><b>${fmt.entero(n)}</b> ${campo}`);
  });

  protected readonly graficaSesiones = computed(() => {
    const d = this.datos();
    if (!d) return null;
    const t = this.temaSrv.tema();
    const puntos = d.sesiones.map(s => ({ x: s.prompts, y: s.costoUsd, nombre: s.titulo ?? 'Sin título', proyectoId: s.proyectoId }));
    return dispersion([{ nombre: 'Sesiones', color: t.series[0], puntos }], t, 'Prompts', fmt.entero, fmt.usd, v => `$${v}`);
  });

  protected readonly graficaCambios = computed(() => {
    const d = this.datos();
    if (!d || d.cambios.length === 0) return null;
    const t = this.temaSrv.tema();
    return columnasPorDia(this.dias(), [{ nombre: 'Cambios', color: t.series[2], valores: valoresPorDia(this.dias(), d.cambios, f => f.cambios) }],
      t, fmt.entero);
  });

  protected readonly tituloMacd = computed(() => `Tendencia de ${metrica(this.metricaMacd()).etiqueta.toLowerCase()} (MACD 12/26/9)`);

  protected readonly graficaMacd = computed(() => {
    const d = this.datos();
    if (!d) return null;
    return opcionesMacd(d.historico, metrica(this.metricaMacd()), this.periodo.desde(), fechaIso(new Date()), this.temaSrv.tema());
  });

  protected readonly graficaCarpetas = computed(() => {
    const d = this.datos();
    if (!d) return null;
    return barrasHorizontales(d.carpetas.map(c => ({ nombre: c.nombre, valor: c.total })), this.temaSrv.tema(), fmt.entero, this.temaSrv.tema().series[2]);
  });

  protected readonly graficaHerramientas = computed(() => {
    const d = this.datos();
    if (!d) return null;
    return barrasHorizontales(d.herramientas.map(h => ({ nombre: h.nombre, valor: h.total })), this.temaSrv.tema(), fmt.entero);
  });

  protected readonly sesionesTabla = computed(() => (this.datos()?.sesiones ?? []).slice(0, SESIONES_EN_TABLA));

  protected altoBarras(n: number): number {
    return Math.max(n, 1) * 30 + 16;
  }
}
