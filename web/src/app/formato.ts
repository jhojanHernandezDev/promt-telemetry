const usd = new Intl.NumberFormat('es-CO', { style: 'currency', currency: 'USD', minimumFractionDigits: 2, maximumFractionDigits: 2 });
const compacto = new Intl.NumberFormat('es-CO', { notation: 'compact', maximumFractionDigits: 1 });
const entero = new Intl.NumberFormat('es-CO', { maximumFractionDigits: 0 });
const decimal = new Intl.NumberFormat('es-CO', { maximumFractionDigits: 2 });
const porcentaje = new Intl.NumberFormat('es-CO', { style: 'percent', maximumFractionDigits: 0 });
const fechaHora = new Intl.DateTimeFormat('es-CO', { dateStyle: 'medium', timeStyle: 'short' });
const diaCorto = new Intl.DateTimeFormat('es-CO', { day: 'numeric', month: 'short' });

export const fmt = {
  usd: (n: number | null | undefined) => (n == null ? '—' : usd.format(n)),
  compacto: (n: number | null | undefined) => (n == null ? '—' : n < 10000 ? entero.format(n) : compacto.format(n)),
  entero: (n: number | null | undefined) => (n == null ? '—' : entero.format(n)),
  decimal: (n: number | null | undefined) => (n == null ? '—' : decimal.format(n)),
  porcentaje: (n: number | null | undefined) => (n == null ? '—' : porcentaje.format(n)),
  fechaHora: (iso: string | null | undefined) => (iso ? fechaHora.format(new Date(iso)) : '—'),
  /** "2026-11-28" → "28 nov" sin desfase de zona horaria. */
  dia: (dia: string) => {
    const [a, m, d] = dia.split('-').map(Number);
    return diaCorto.format(new Date(a, m - 1, d));
  },
};
