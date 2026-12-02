const fmt = new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** Indian grouping, always 2 decimals: 1234567.5 -> "12,34,567.50" */
export function formatMoney(n: number): string {
  if (!Number.isFinite(n)) return '–';
  return fmt.format(n);
}
