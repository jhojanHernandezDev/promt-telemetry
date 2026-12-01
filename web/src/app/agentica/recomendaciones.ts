import { fmt } from '../formato';
import { ElementoUso, ResumenAgentico } from '../modelos';

export type Nivel = 'alta' | 'media' | 'info';

export interface Recomendacion {
  nivel: Nivel;
  titulo: string;
  detalle: string;
}

/** Umbrales: un CLAUDE.md o resultado más grande que esto se considera pesado. */
const CLAUDE_MD_PESADO = 3000;
const RESULTADO_PESADO = 2500;
const ERROR_ALTO = 0.1;
const USOS_MINIMOS = 10;

const nombres = (lista: ElementoUso[], max = 5) =>
  lista.slice(0, max).map(e => e.nombre).join(', ') + (lista.length > max ? ` y ${lista.length - max} más` : '');

/**
 * Reglas simples sobre el inventario y el uso del periodo. Son pistas para reorganizar la estructura,
 * no verdades: un elemento "sin uso" puede ser útil en tareas que no ocurrieron en el periodo.
 */
export function recomendar(resumen: ResumenAgentico, inventario: ElementoUso[] | null): Recomendacion[] {
  const r: Recomendacion[] = [];
  const inv = inventario ?? [];
  const sinUso = (tipo: string) => inv.filter(e => e.tipo === tipo && e.usos === 0 && !e.siempreCargado);

  const agentes = inv.filter(e => e.tipo === 'Subagente');
  const agentesSinUso = sinUso('Subagente');
  if (agentes.length > 0 && agentesSinUso.length === agentes.length) {
    r.push({
      nivel: 'alta',
      titulo: `Ningún subagente se usó (${agentes.length} definidos)`,
      detalle: `${nombres(agentesSinUso)}. Claude decide delegar leyendo el campo description: escríbelo como "Úsalo cuando…" con casos concretos, `
        + `o pídelo explícitamente ("usa el subagente revisor-entrega"). Los subagentes trabajan en su propio contexto: sirven para exploraciones `
        + `y revisiones largas sin llenar la conversación principal.`,
    });
  } else if (agentesSinUso.length > 0) {
    r.push({ nivel: 'media', titulo: `${agentesSinUso.length} subagente(s) sin uso`, detalle: `${nombres(agentesSinUso)}. Mejora su description o elimínalos.` });
  }

  const skillsSinUso = sinUso('Skill');
  if (skillsSinUso.length > 0) {
    r.push({
      nivel: 'media',
      titulo: `${skillsSinUso.length} skill(s) sin invocar en el periodo`,
      detalle: `${nombres(skillsSinUso)}. Su descripción se lista en cada sesión. Si son comandos (/cierre, /deploy) es normal que se usen poco; `
        + `si son conocimiento, revisa que la description diga cuándo aplicarla o fusiónalas.`,
    });
  }

  const reglasSinUso = sinUso('Regla por ruta');
  if (reglasSinUso.length > 0) {
    r.push({
      nivel: 'info',
      titulo: `${reglasSinUso.length} regla(s) por ruta no se cargaron`,
      detalle: `${nombres(reglasSinUso)}. Solo se cargan al tocar archivos de su ruta: revisa que el patrón paths del frontmatter coincida con las carpetas reales.`,
    });
  }

  const comandosSinUso = sinUso('Comando');
  if (comandosSinUso.length > 0) {
    r.push({ nivel: 'info', titulo: `${comandosSinUso.length} comando(s) sin uso`, detalle: nombres(comandosSinUso) });
  }

  const mcpSinUso = sinUso('Servidor MCP');
  if (mcpSinUso.length > 0) {
    r.push({
      nivel: 'media',
      titulo: `${mcpSinUso.length} servidor(es) MCP declarados sin uso`,
      detalle: `${nombres(mcpSinUso)}. Cada servidor suma instrucciones y herramientas al contexto; quítalo de .mcp.json si no se necesita.`,
    });
  }

  const pesados = inv.filter(e => e.tipo === 'CLAUDE.md' && e.tokens > CLAUDE_MD_PESADO).sort((a, b) => b.tokens - a.tokens);
  for (const e of pesados.slice(0, 3)) {
    r.push({
      nivel: e.usos > 0 || e.siempreCargado ? 'alta' : 'media',
      titulo: `${e.ruta}: ~${fmt.compacto(e.tokens)} tokens`,
      detalle: `${e.siempreCargado ? 'Se carga en todas las sesiones' : `Se cargó ${e.usos} vez(es) en el periodo`}. `
        + `Deja aquí solo reglas que aplican siempre y mueve el detalle (patrones, ejemplos, convenciones de un módulo) a una skill o a reglas por ruta, que solo se cargan cuando hacen falta.`,
    });
  }

  const memorias = inv.filter(e => e.tipo === 'Memoria');
  const memoriasSinUso = memorias.filter(e => e.usos === 0 && !e.siempreCargado);
  if (memorias.length > 0 && memoriasSinUso.length > memorias.length / 2) {
    r.push({
      nivel: 'info',
      titulo: `${memoriasSinUso.length} de ${memorias.length} memorias no se leyeron en el periodo`,
      detalle: `El índice MEMORY.md se carga siempre; las demás solo si Claude las abre. Si una memoria nunca se lee, su línea del índice no explica cuándo hace falta: reescríbela o fusiona memorias del mismo tema.`,
    });
  }

  for (const d of resumen.detalle.filter(x => x.usos >= USOS_MINIMOS && x.errores / x.usos >= ERROR_ALTO).slice(0, 3)) {
    r.push({
      nivel: 'media',
      titulo: `${d.nombre}: ${fmt.porcentaje(d.errores / d.usos)} de errores (${d.errores} de ${d.usos})`,
      detalle: `Cada error es una vuelta extra con su contexto. Revisa los comandos que fallan (rutas, permisos, sintaxis de shell) y deja la forma correcta en CLAUDE.md o en un hook.`,
    });
  }

  for (const d of resumen.detalle.filter(x => x.usos >= USOS_MINIMOS && x.tokensPromedio >= RESULTADO_PESADO).slice(0, 3)) {
    r.push({
      nivel: 'media',
      titulo: `${d.nombre} devuelve ~${fmt.compacto(d.tokensPromedio)} tokens por uso`,
      detalle: `En total metió ~${fmt.compacto(d.tokensTotales)} tokens al contexto. Para lecturas, usa rangos (offset/limit) o busca con Grep antes de abrir archivos completos; para comandos, filtra la salida.`,
    });
  }

  if (resumen.totales.compactaciones > 0) {
    r.push({
      nivel: 'media',
      titulo: `${resumen.totales.compactaciones} compactación(es) de contexto`,
      detalle: `Antes de compactar había en promedio ~${fmt.compacto(resumen.totales.tokensAntesDeCompactarPromedio)} tokens. Al compactar se pierde detalle: `
        + `divide las tareas largas en sesiones, o delega exploraciones a subagentes para que su lectura no llene la conversación principal.`,
    });
  }

  const orden: Record<Nivel, number> = { alta: 0, media: 1, info: 2 };
  return r.sort((a, b) => orden[a.nivel] - orden[b.nivel]);
}
