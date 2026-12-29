import type { Component, MonthCol } from '../api/types';

/** Two decimals, midpoint away from zero. */
export const round2 = (n: number): number => {
  const sign = n < 0 ? -1 : 1;
  return (sign * Math.round((Math.abs(n) + Number.EPSILON) * 100)) / 100;
};

export interface Totals {
  totalEarnings: number;
  totalDeductions: number;
  net: number;
}

/** Sum of components by side; amounts that are not finite count as 0. */
export function computeTotals(lines: Record<string, number>, components: Component[]): Totals {
  let e = 0;
  let d = 0;
  for (const c of components) {
    const v = Number.isFinite(lines[c.code]) ? lines[c.code] : 0;
    if (c.side === 'Earning') e += v;
    else d += v;
  }
  const totalEarnings = round2(e);
  const totalDeductions = round2(d);
  return { totalEarnings, totalDeductions, net: round2(totalEarnings - totalDeductions) };
}

/** Valid amount text: digits, optional up to 2 decimals, never negative. */
export function isValidAmountText(text: string): boolean {
  const t = text.trim();
  return /^\d+(\.\d{1,2})?$/.test(t) || /^\.\d{1,2}$/.test(t);
}

export function parseAmount(text: string): number | null {
  return isValidAmountText(text) ? round2(Number(text.trim())) : null;
}

/** Numbers for a draft; invalid text counts as 0 for the live preview only. */
export function draftLines(draft: Record<string, string>, components: Component[]): Record<string, number> {
  const out: Record<string, number> = {};
  for (const c of components) out[c.code] = parseAmount(draft[c.code] ?? '') ?? 0;
  return out;
}

/** VAL-05 on all edited months. Returns an error text or null. */
export function validateDraft(
  drafts: Record<number, Record<string, string>>,
  components: Component[],
  months: MonthCol[],
): string | null {
  for (const m of months) {
    if (m.id == null || !drafts[m.id]) continue;
    const lines: Record<string, number> = {};
    for (const c of components) {
      const v = parseAmount(drafts[m.id][c.code] ?? '');
      if (v === null) return `${m.label}, ${c.label}: enter a number of zero or more with at most 2 decimals.`;
      lines[c.code] = v;
    }
    if (computeTotals(lines, components).net < 0) {
      return `${m.label}: deductions exceed earnings (net salary cannot be negative).`;
    }
  }
  return null;
}

/** Same value as the server's PayslipPassword.NameLetters. */
export const PDF_NAME_LETTERS = 3;

/**
 * Password that opens a generated payslip PDF: the first 3 letters of the employee's name plus the employee code, in capitals
 * (same rule as the server, PayslipPassword.For). "Priya Nair" with EMP001 gives PRIEMP001.
 */
export function pdfPassword(name: string, code: string): string {
  const letters = Array.from(name).filter((ch) => /\p{L}/u.test(ch)).slice(0, PDF_NAME_LETTERS).join('');
  return (letters + code.trim()).toUpperCase().replace(/\s+/g, '');
}

/**
 * The password(s) of the downloaded payslips. Each PDF is locked with the name stored for its own month, which can be
 * spelled differently from one upload to the next.
 */
export function pdfPasswordText(months: MonthCol[], ids: number[], code: string): string {
  const picked = months.filter((m) => m.id != null && ids.includes(m.id)).map((m) => ({ label: m.label, password: pdfPassword(m.name ?? '', code) }));
  const distinct = new Set(picked.map((p) => p.password));
  return distinct.size === 1 ? picked[0].password : picked.map((p) => `${p.password} (${p.label})`).join(', ');
}

/** VAL-06 */
export function canGenerate(months: MonthCol[], ticked: ReadonlySet<number>, hasUnsavedEdits: boolean): boolean {
  if (hasUnsavedEdits) return false;
  const chosen = months.filter((m) => m.id != null && ticked.has(m.id));
  if (chosen.length === 0) return false;
  return chosen.every((m) => m.hasData && !m.isGenerated);
}
