import { describe, expect, it } from 'vitest';
import type { Component, MonthCol } from '../api/types';
import { formatMoney } from './money';
import { canGenerate, computeTotals, isValidAmountText, parseAmount, pdfPassword, pdfPasswordText, validateDraft } from './salary';
import { checkPassword, isValidPin } from './password';

const comps: Component[] = [
  { code: 'BASIC_DA', label: 'Basic Salary & DA', side: 'Earning' },
  { code: 'HRA', label: 'HRA', side: 'Earning' },
  { code: 'PF', label: 'E.Provident Fund', side: 'Deduction' },
  { code: 'MESS', label: 'Mess Bill', side: 'Deduction' },
];

const month = (over: Partial<MonthCol>): MonthCol => ({
  month: 10, year: 2026, label: 'Oct 2026', id: 1, hasData: true, rowVersion: 1, isGenerated: false,
  generatedAt: null, generatedBy: null, isEdited: false, lines: {}, totalEarnings: 0, totalDeductions: 0, net: 0, ...over,
});

describe('formatMoney', () => {
  it('uses Indian grouping and two decimals', () => {
    expect(formatMoney(100000)).toBe('1,00,000.00');
    expect(formatMoney(1234567.5)).toBe('12,34,567.50');
    expect(formatMoney(0)).toBe('0.00');
    expect(formatMoney(8710)).toBe('8,710.00');
  });
});

describe('computeTotals', () => {
  it('sums by side and computes net', () => {
    const t = computeTotals({ BASIC_DA: 50000, HRA: 20000, PF: 1800, MESS: 500 }, comps);
    expect(t).toEqual({ totalEarnings: 70000, totalDeductions: 2300, net: 67700 });
  });
  it('rounds to 2 decimals without float noise', () => {
    const t = computeTotals({ BASIC_DA: 0.1, HRA: 0.2, PF: 0, MESS: 0 }, comps);
    expect(t.totalEarnings).toBe(0.3);
  });
  it('reports a negative net', () => {
    expect(computeTotals({ BASIC_DA: 100, HRA: 0, PF: 150, MESS: 0 }, comps).net).toBe(-50);
  });
});

describe('amount rules', () => {
  it('accepts zero or more with at most 2 decimals', () => {
    for (const ok of ['0', '12', '12.5', '12.55', '.5']) expect(isValidAmountText(ok)).toBe(true);
    for (const bad of ['', '-1', '1.234', 'abc', '1e3', '1,000']) expect(isValidAmountText(bad)).toBe(false);
    expect(parseAmount('12.50')).toBe(12.5);
    expect(parseAmount('x')).toBeNull();
  });
  it('validateDraft refuses bad numbers and negative net', () => {
    const months = [month({ id: 7 })];
    expect(validateDraft({ 7: { BASIC_DA: '100', HRA: '0', PF: '10', MESS: '0' } }, comps, months)).toBeNull();
    expect(validateDraft({ 7: { BASIC_DA: '100', HRA: '0', PF: '1.234', MESS: '0' } }, comps, months)).toMatch(/2 decimals/);
    expect(validateDraft({ 7: { BASIC_DA: '100', HRA: '0', PF: '101', MESS: '0' } }, comps, months)).toMatch(/negative/);
  });
});

describe('VAL-06 canGenerate', () => {
  const months = [month({ id: 1 }), month({ id: 2, isGenerated: true }), month({ id: null, hasData: false })];
  it('needs at least one ticked month', () => expect(canGenerate(months, new Set(), false)).toBe(false));
  it('enabled for a ticked month with data', () => expect(canGenerate(months, new Set([1]), false)).toBe(true));
  it('disabled if any ticked month is generated', () => expect(canGenerate(months, new Set([1, 2]), false)).toBe(false));
  it('disabled with unsaved edits', () => expect(canGenerate(months, new Set([1]), true)).toBe(false));
});

describe('pdfPassword (same rule as the server)', () => {
  it('first 3 letters of the name + code, in capitals', () => expect(pdfPassword('Priya Nair', 'EMP001')).toBe('PRIEMP001'));
  it('a three-letter name is used in full', () => expect(pdfPassword('Anu', 'E101')).toBe('ANUE101'));
  it('lower case input', () => expect(pdfPassword('anju thomas', 'sr0195')).toBe('ANJSR0195'));
  it('only letters of the name count; spaces in the code are dropped', () => expect(pdfPassword('Dr. A. K. Menon', ' SR 12 ')).toBe('DRASR12'));
  it('a short name uses all its letters', () => expect(pdfPassword('Jo', 'X1')).toBe('JOX1'));
});

describe('pdfPasswordText (the password shown after a download)', () => {
  const months = [month({ id: 1, label: 'Nov 2026', name: 'Anu Joseph' }), month({ id: 2, label: 'Dec 2026', name: 'K Anu Joseph' })];
  it('uses the name printed on that month, not the name first stored', () => expect(pdfPasswordText(months, [2], 'E1')).toBe('KANE1'));
  it('lists each password when the months differ', () => expect(pdfPasswordText(months, [1, 2], 'E1')).toBe('ANUE1 (Nov 2026), KANE1 (Dec 2026)'));
  it('shows one password when the months agree', () => expect(pdfPasswordText([months[0], month({ id: 3, name: 'Anu Joseph' })], [1, 3], 'E1')).toBe('ANUE1'));
});

describe('password and pin helpers', () => {
  it('password rule', () => {
    expect(checkPassword('Abcdef12').ok).toBe(true);
    expect(checkPassword('abcdef12').problems).toContain('an upper case letter');
    expect(checkPassword('ABCDEF12').problems).toContain('a lower case letter');
    expect(checkPassword('Abcdefgh').problems).toContain('a digit');
    expect(checkPassword('Ab1').problems).toContain('at least 8 characters');
  });
  it('pin is 4 to 10 digits', () => {
    expect(isValidPin('123456')).toBe(true);
    expect(isValidPin('1234567890')).toBe(true);
    expect(isValidPin('1234')).toBe(true);
    expect(isValidPin('123')).toBe(false);
    expect(isValidPin('12345678901')).toBe(false);
    expect(isValidPin('12345a')).toBe(false);
  });
});
