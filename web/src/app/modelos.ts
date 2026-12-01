// Espejo de los DTO del API (Telemetry.Api/Metricas/MetricasDtos.cs). Fechas como texto ISO.

export interface Filtro {
  desde: string | null; // yyyy-MM-dd, inclusivo
  hasta: string | null;
  proyectoId: number | null;
}

export interface Resumen {
  costoUsd: number;
  costoReportadoUsd: number;
  sesiones: number;
  prompts: number;
  llamadas: number;
  tokensEntrada: number;
  tokensSalida: number;
  tokensRazonamiento: number;
  cacheLectura: number;
  cacheEscritura: number;
  porcentajeCache: number;
  busquedasWeb: number;
  usosHerramientas: number;
  cambiosRegistrados: number;
  lineasAgregadas: number;
  lineasEliminadas: number;
  diasActivos: number;
}

export interface DiaProyecto {
  dia: string;
  proyectoId: number;
  costoUsd: number;
  llamadas: number;
  tokensSalida: number;
  tokensEntradaTotal: number;
  prompts: number;
  tokensEntrada: number;
  cacheLectura: number;
  cacheEscritura: number;
}

export interface Actividad {
  diaSemana: number; // 0 = domingo
  hora: number;
  prompts: number;
  respuestas: number;
}

export interface Modelo {
  modelo: string;
  llamadas: number;
  costoUsd: number;
  tokensSalida: number;
  tokensEntradaTotal: number;
}

export interface Conteo {
  nombre: string;
  total: number;
}

export interface Archivo {
  proyectoId: number;
  archivo: string;
  ediciones: number;
}

export interface Sesion {
  id: string;
  proyectoId: number;
  titulo: string | null;
  inicio: string;
  fin: string;
  rama: string | null;
  entrada: string | null;
  prompts: number;
  llamadas: number;
  costoUsd: number;
  costoReportadoUsd: number | null;
  lineasAgregadas: number | null;
  lineasEliminadas: number | null;
}

export interface CambiosDia {
  dia: string;
  proyectoId: number;
  cambios: number;
}

export interface Proyecto {
  id: number;
  clave: string;
  nombre: string;
  ruta: string | null;
  sesiones: number;
  costoUsd: number;
  ultimaActividad: string | null;
}

export interface ResultadoIngesta {
  inicio: string;
  fin: string;
  archivos: number;
  lineasLeidas: number;
  lineasInvalidas: number;
  sesionesNuevas: number;
  llamadasNuevas: number;
  herramientasNuevas: number;
  promptsNuevos: number;
  cambiosNuevos: number;
  modelosSinPrecio: string[];
  errores: string[];
}

export interface EstadoIngesta {
  enCurso: boolean;
  ultimo: ResultadoIngesta | null;
}

// ---------- Uso agéntico (api/agentica) ----------

export interface CategoriaHerramienta {
  categoria: string;
  usos: number;
  errores: number;
  tokens: number;
}

export interface DetalleHerramienta {
  categoria: string;
  nombre: string;
  usos: number;
  errores: number;
  tokensPromedio: number;
  tokensTotales: number;
}

export interface CategoriaContexto {
  categoria: string;
  eventos: number;
  sesiones: number;
  tokens: number;
  tokensPorSesion: number;
}

export interface ConteoTokens {
  nombre: string;
  total: number;
  tokens: number;
}

export interface SesionContexto {
  id: string;
  proyectoId: number;
  titulo: string | null;
  inicio: string;
  llamadas: number;
  contextoInicial: number;
  contextoMaximo: number;
  compactaciones: number;
  usosHerramientas: number;
}

export interface TotalesAgenticos {
  sesiones: number;
  usosHerramientas: number;
  errores: number;
  invocacionesSkill: number;
  invocacionesSubagente: number;
  usosMcp: number;
  compactaciones: number;
  contextoInicialPromedio: number;
  tokensAntesDeCompactarPromedio: number;
}

export interface ResumenAgentico {
  totales: TotalesAgenticos;
  categorias: CategoriaHerramienta[];
  detalle: DetalleHerramienta[];
  contexto: CategoriaContexto[];
  hooks: ConteoTokens[];
  comandos: ConteoTokens[];
  sesiones: SesionContexto[];
  herramientasDiarias: HerramientaDia[];
  contextoDiario: ContextoDia[];
}

export interface HerramientaDia {
  dia: string;
  categoria: string;
  usos: number;
  errores: number;
  tokens: number;
}

export interface ContextoDia {
  dia: string;
  categoria: string;
  tokens: number;
}

export interface ElementoUso {
  tipo: string;
  nombre: string;
  ruta: string;
  tokens: number;
  siempreCargado: boolean;
  descripcion: string | null;
  evento: string | null;
  usos: number;
  ultimoUso: string | null;
}
