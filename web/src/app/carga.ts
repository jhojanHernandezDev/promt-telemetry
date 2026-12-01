import { Observable, catchError, map, of, startWith } from 'rxjs';

export type Carga<T> =
  | { estado: 'cargando' }
  | { estado: 'ok'; datos: T }
  | { estado: 'error'; mensaje: string };

/** Envuelve una consulta para la plantilla: cargando → ok | error, sin cortar el flujo de filtros. */
export function conEstado<T>(fuente: Observable<T>): Observable<Carga<T>> {
  return fuente.pipe(
    map(datos => ({ estado: 'ok', datos }) as Carga<T>),
    catchError(() => of({ estado: 'error', mensaje: 'No se pudieron cargar las métricas. ¿Está corriendo el API?' } as Carga<T>)),
    startWith({ estado: 'cargando' } as Carga<T>),
  );
}
