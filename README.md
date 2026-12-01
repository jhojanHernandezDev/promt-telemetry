# Telemetría IA

Tablero de métricas del trabajo con IA en mis proyectos.

- **Fase 1 (este código):** desarrollo con IA. Lee los transcripts de Claude Code y el registro
  de cambios `NM-XXX`, y los muestra por proyecto: costo, tokens, sesiones, prompts, caché,
  herramientas y archivos editados.
- **Fase 2 (pendiente):** IA dentro de los proyectos. process-factory y otras apps envían trazas
  OpenTelemetry (convenciones GenAI) a un OTel Collector, que las reparte a Phoenix (detalle de cada traza)
  y a este API (totales entre proyectos: costo, porcentaje local frente a Claude y consumo contra el tope).

```
~/.claude/projects/**/*.jsonl ─┐
<proyecto>/.claude/state/      ├─► api (C# .NET 10 + SQLite) ──► web (Angular 18 + ECharts)
         cambios.log ──────────┘
```

## Estructura

| Carpeta | Qué es |
|---|---|
| `api/Telemetry.Api/Data/` | Entidades y `TelemetriaContext` (EF Core SQLite) |
| `api/Telemetry.Api/Ingesta/` | Importadores, cálculo de costo, importación periódica |
| `api/Telemetry.Api/Controllers/` | `api/proyectos`, `api/metricas/*`, `api/ingesta` |
| `api/Telemetry.Api/Telemetry.Api.http` | Peticiones de prueba para cada endpoint |
| `web/src/app/paginas/` | Resumen general y detalle por proyecto |
| `web/src/app/graficas/` | Opciones de ECharts y tema claro/oscuro (variables en `styles.scss`) |

## Cómo correrlo

```bash
# API: http://localhost:5157. Crea telemetria.db e importa al iniciar.
cd api/Telemetry.Api
dotnet run --launch-profile http

# Front: http://localhost:4200, con proxy de /api hacia el API.
cd web
npm start
```

El botón **Importar ahora** fuerza una importación. Además, el API importa cada `IntervaloMinutos`.

## Vistas del tablero

Están en el resumen y en el detalle de cada proyecto. Los selectores solo cambian la gráfica, no vuelven a consultar el API.

| Vista | Qué muestra | Controles |
|---|---|---|
| Evolución | Costo, tokens de salida, prompts o respuestas por proyecto (columnas apiladas) o acumulado (líneas) | Métrica · Por día / Acumulado · clic → abre el proyecto · clic en la leyenda → oculta la serie |
| Tendencia (MACD 12/26/9) | Arriba: valor diario con sus medias exponenciales de 12 y 26 días. Abajo: MACD = EMA12 − EMA26, señal = EMA9 del MACD, histograma = MACD − señal. Se calcula con todo el historial y se muestra desde el inicio del periodo | Métrica · zoom con la rueda o el deslizador · valor actual al final de cada línea |
| Ediciones por carpeta | Ediciones de la IA por carpeta de primer nivel (en ITM: HiringProjectBack, HiringProyect, Docs) | Solo en el detalle del proyecto |
| Composición de tokens | Lectura de caché, escritura de caché, entrada nueva y salida por día | Tokens / % |
| Cuándo trabajas con IA | Mapa de calor por día de la semana y hora local | Prompts / Respuestas |
| Sesiones: prompts contra costo | Un punto por conversación; las costosas con pocas instrucciones quedan arriba a la izquierda | clic → abre el proyecto (solo en el resumen) |
| Costo por modelo, herramientas, archivos, sesiones | Barras y tablas | — |

## Uso agéntico (`/agentica`, `api/agentica/*`)

Analiza la estructura de IA de cada proyecto para decidir qué mejorar o reorganizar. Cada proyecto se
analiza por separado: hay una pestaña por proyecto, ordenadas por actividad reciente, y la página abre el último
elegido (se guarda en `localStorage`) o el más reciente. "Todos juntos" (`?proyecto=todos`) mezcla
estructuras distintas y solo sirve para comparar totales.

- **Herramientas por categoría:** Lectura y búsqueda, Edición, Terminal, MCP (por servidor), Skill (por skill),
  Subagente (por tipo), Web, Interacción y Otras. Para cada una: usos, porcentaje de errores (`is_error` del
  resultado) y tokens que su resultado metió al contexto.
- **Qué entra al contexto:** tokens acumulados por categoría en el periodo. Incluye prompt del sistema, CLAUDE.md
  (de inicio y de subcarpeta), reglas por ruta, memoria, listas de skills y subagentes, contenido de las skills
  invocadas, instrucciones MCP, herramientas diferidas, hooks, archivos adjuntos, resultados de herramientas y
  mensajes del usuario. Sale de los adjuntos (`attachment`) y mensajes internos del transcript. Es un acumulado
  del periodo, no la foto de un momento como `/context`.
- **Estructura contra uso:** recorre la carpeta del proyecto y la de cada repo de primer nivel: CLAUDE.md, `.claude/agents`,
  `skills`, `rules`, `commands`, `hooks` (con su evento en `settings.json`), `.mcp.json` y la memoria en
  `~/.claude/projects/<clave>/memory`. Para cada elemento muestra tokens, usos o cargas en el periodo y estado
  (en uso, poco uso, sin uso o siempre en contexto).
- **Gráficas:** contexto por día apilado por categoría (tokens o %); mapa de árbol categoría → herramienta (usos o
  tokens, clic para acercar); herramientas por día apiladas por categoría (usos, tokens o errores); burbujas de
  frecuencia contra peso (usos × tokens por uso, tamaño = tokens totales, escala log); tasa de errores por
  herramienta (mínimo 5 usos); peso de la estructura por tipo y estado; contexto inicial y máximo por sesión con
  las compactaciones marcadas. Cada categoría de herramienta conserva su color en todas las gráficas.
- **Contexto por sesión:** contexto inicial (primera respuesta), máximo, compactaciones (con `preTokens`) y uso de herramientas.
- **Recomendaciones:** reglas simples en `web/src/app/agentica/recomendaciones.ts`, como subagentes sin uso,
  CLAUDE.md pesados, herramientas con muchos errores, resultados pesados y compactaciones.

Los tokens son estimados (caracteres ÷ 4). Sirven para comparar categorías entre sí, no para cuadrar la factura.

## Configuración (`appsettings.json`, sección `Ingesta`)

| Clave | Por defecto | Uso |
|---|---|---|
| `CarpetaTranscripts` | vacío = `%USERPROFILE%\.claude\projects` | De dónde leer los `.jsonl` |
| `IntervaloMinutos` | 15 | Importación periódica; 0 = solo al iniciar y a pedido |
| `ZonaHoraria` | `SA Pacific Standard Time` | Zona para agrupar por día (Colombia) |
| `Precios` | tabla por modelo | USD por millón de tokens; se busca por coincidencia exacta y, si no hay, por prefijo |
| `MultiplicadorModoRapido` | 2 | Para respuestas con `usage.speed = "fast"` |
| `CostoBusquedaWebUsd` | 0.01 | USD 10 por cada 1.000 búsquedas web |

Si aparece un modelo sin precio, sus llamadas quedan con costo 0. El aviso sale en la barra del
tablero y en el log del API.

## Cómo se calcula cada métrica

- **Llamadas (respuestas del modelo).** Claude Code parte cada respuesta en varias líneas del
  transcript, una por bloque: razonamiento, texto y cada herramienta. Todas repiten el mismo
  `usage`, así que se cuentan una sola vez por `message.id + requestId`.
- **Costo estimado:** `entrada × precio + salida × precio + lectura de caché + escritura de caché
  (5 min y 1 h por separado)`, con los precios de la tabla. Los tokens de razonamiento ya vienen
  dentro de `output_tokens`. La fórmula se verificó contra el `cost-state` de Claude Code en una
  sesión real (Opus 5.5 y Haiku 5.5): da USD 1,5824 en ambos.
- **"Claude Code reporta".** Es el `totalCostUSD` de las líneas `cost-state`. Es acumulativo y
  poco confiable (hay sesiones en 0 o sin registro), por eso solo se muestra como referencia.
  También incluye llamadas internas, como los títulos generados con Haiku, que no aparecen como
  respuestas en el transcript.
- **Prompts.** Mensajes de la persona. Se excluyen los resultados de herramientas, los mensajes
  internos (`isMeta`), los de subagentes, la salida de comandos locales y los avisos de
  interrupción. No se guarda el texto, solo su largo.
- **Entrada desde caché:** `lectura de caché / (entrada + lectura + escritura)`.
- **Archivos más editados.** Usos de Edit, Write, MultiEdit y NotebookEdit, con la ruta relativa
  a la raíz del proyecto. La raíz es el ancestro del `cwd` cuyo nombre codificado coincide con la
  carpeta de `~/.claude/projects`: Claude Code cambia todo lo que no es letra o número por `-`, así
  que `c:\PROYECTOS\ITM` queda como `c--PROYECTOS-ITM`. Así no importa si la sesión hizo `cd` a una
  subcarpeta. Las rutas en formato bash (`/c/...`) se normalizan a `C:/...`.
- **Cambios registrados.** Filas de `<proyecto>/.claude/state/cambios.log`, que escribe el hook
  `PostToolUse` (hoy solo existe en process-factory). La ruta del proyecto sale del `cwd` de sus
  sesiones.
- **Día:** la fecha en la zona configurada, no en UTC.

## Importación incremental e idempotente

- Por cada archivo se guarda hasta qué byte se leyó (`EstadosArchivo`) y luego solo se lee lo nuevo.
- Si la última línea está incompleta porque Claude Code la está escribiendo, queda para la
  siguiente pasada.
- Todas las filas usan ids del transcript (mensaje, bloque `tool_use`, `uuid` del prompt). Por
  eso reimportar, o borrar `telemetria.db` y volver a empezar, no duplica nada.
- Cada archivo se guarda en una sola transacción, junto con su posición.
- La importación periódica y la manual comparten un candado: nunca corren dos a la vez.

## Limitaciones conocidas

- El esquema se crea con `EnsureCreated`. Si cambia el modelo, hay que borrar `telemetria.db`
  (se reimporta todo) o pasar a migraciones de EF.
- Claude Code borra los transcripts viejos según `cleanupPeriodDays` (30 días por defecto). Lo
  que ya se importó queda en la base, pero las sesiones anteriores a la primera importación se
  pierden. Para guardar más historial, sube ese valor en `~/.claude/settings.json`.
- Los precios de caché de Haiku 5.5 y Sonnet 5 salen de la proporción usual (lectura 0,1×,
  escritura 1,25× y 2×). Solo Opus 5.5 y Haiku 5.5 (entrada y salida) están verificados contra
  datos reales.
- Una sesión reanudada en otro archivo comparte ids de mensaje con la original y no se cuenta dos
  veces. Que los prompts copiados conserven su `uuid` es una hipótesis sin verificar.
