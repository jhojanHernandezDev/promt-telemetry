import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Actividad, Archivo, CambiosDia, ElementoUso, ResumenAgentico, Conteo, DiaProyecto, EstadoIngesta, Filtro, Modelo, Proyecto, Resumen,
  ResultadoIngesta, Sesion,
} from './modelos';

@Injectable({ providedIn: 'root' })
export class TelemetriaService {
  private readonly http = inject(HttpClient);
  private readonly api = '/api';

  proyectos(): Observable<Proyecto[]> {
    return this.http.get<Proyecto[]>(`${this.api}/proyectos`);
  }

  proyecto(id: number): Observable<Proyecto> {
    return this.http.get<Proyecto>(`${this.api}/proyectos/${id}`);
  }

  resumen(f: Filtro): Observable<Resumen> {
    return this.http.get<Resumen>(`${this.api}/metricas/resumen`, { params: this.params(f) });
  }

  diario(f: Filtro): Observable<DiaProyecto[]> {
    return this.http.get<DiaProyecto[]>(`${this.api}/metricas/diario`, { params: this.params(f) });
  }

  actividad(f: Filtro): Observable<Actividad[]> {
    return this.http.get<Actividad[]>(`${this.api}/metricas/actividad`, { params: this.params(f) });
  }

  modelos(f: Filtro): Observable<Modelo[]> {
    return this.http.get<Modelo[]>(`${this.api}/metricas/modelos`, { params: this.params(f) });
  }

  herramientas(f: Filtro, top = 12): Observable<Conteo[]> {
    return this.http.get<Conteo[]>(`${this.api}/metricas/herramientas`, { params: this.params(f).set('top', top) });
  }

  archivos(f: Filtro, top = 15): Observable<Archivo[]> {
    return this.http.get<Archivo[]>(`${this.api}/metricas/archivos`, { params: this.params(f).set('top', top) });
  }

  carpetas(f: Filtro, top = 12): Observable<Conteo[]> {
    return this.http.get<Conteo[]>(`${this.api}/metricas/carpetas`, { params: this.params(f).set('top', top) });
  }

  sesiones(f: Filtro, top = 50): Observable<Sesion[]> {
    return this.http.get<Sesion[]>(`${this.api}/metricas/sesiones`, { params: this.params(f).set('top', top) });
  }

  cambios(f: Filtro): Observable<CambiosDia[]> {
    return this.http.get<CambiosDia[]>(`${this.api}/metricas/cambios`, { params: this.params(f) });
  }

  resumenAgentico(f: Filtro): Observable<ResumenAgentico> {
    return this.http.get<ResumenAgentico>(`${this.api}/agentica/resumen`, { params: this.params(f) });
  }

  inventario(f: Filtro): Observable<ElementoUso[]> {
    return this.http.get<ElementoUso[]>(`${this.api}/agentica/inventario`, { params: this.params(f) });
  }

  estadoIngesta(): Observable<EstadoIngesta> {
    return this.http.get<EstadoIngesta>(`${this.api}/ingesta`);
  }

  importar(): Observable<ResultadoIngesta> {
    return this.http.post<ResultadoIngesta>(`${this.api}/ingesta`, null);
  }

  private params(f: Filtro): HttpParams {
    let p = new HttpParams();
    if (f.desde) p = p.set('desde', f.desde);
    if (f.hasta) p = p.set('hasta', f.hasta);
    if (f.proyectoId != null) p = p.set('proyectoId', f.proyectoId);
    return p;
  }
}
