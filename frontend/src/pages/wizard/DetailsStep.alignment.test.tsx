import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { RouterProvider, createMemoryRouter } from 'react-router-dom';
import DetailsStep from './DetailsStep';

const month = (m: number, label: string, isGenerated: boolean) => ({
  month: m, year: 2026, label, id: m, hasData: true, rowVersion: 1, isGenerated, generatedAt: isGenerated ? '2026-12-14T10:00:00Z' : null,
  generatedBy: isGenerated ? 'Meera Nair' : null, isEdited: false, lines: { BASIC: 50000 }, totalEarnings: 50000, totalDeductions: 0, net: 50000, isCancelled: false, name: 'Nissar M',
});

vi.mock('../../api', () => ({
  ApiError: class extends Error {},
  payslips: {},
  years: { list: vi.fn() },
  employees: {
    months: vi.fn(async () => ({
      employee: { id: 4, code: 'SR0116', name: 'Nissar M', designation: 'Designer' }, year: '2026-27',
      components: [{ code: 'BASIC', label: 'Basic Salary & DA', side: 'Earning' }],
      months: [month(8, 'AUG 2026', true), month(9, 'SEP 2026', false)],
    })),
  },
}));
vi.mock('../../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 1, role: 'Admin', fullName: 'Admin', hasSignature: true } }) }));
vi.mock('./WizardContext', () => ({ useWizard: () => ({ year: '2026-27', setYear: vi.fn(), setEmployee: vi.fn() }) }));
vi.mock('../../components/common', () => ({ GeneratorLine: () => null, errorText: String }));

const align = (el: Element) => getComputedStyle(el.closest('th, td')!).textAlign;
/** the flex box that stacks the element with its neighbours */
const stack = (el: Element) => getComputedStyle(el.parentElement!);

describe('View details alignment', () => {
  it('centres the amounts and the status contents, with Edit below the Not Generated tile', async () => {
    render(<RouterProvider router={createMemoryRouter([{ path: '/d/:employeeId', element: <DetailsStep /> }], { initialEntries: ['/d/4'] })} />);
    const tile = await screen.findByText('Not Generated');

    for (const amount of screen.getAllByText('₹50,000')) expect(align(amount)).toBe('center');
    expect(align(screen.getByText('AUG 2026'))).toBe('center');
    expect(align(screen.getByText(/Meera Nair/))).toBe('center');
    expect(align(screen.getByRole('button', { name: 'Cancel payslip AUG 2026' }))).toBe('center');
    expect(align(tile)).toBe('center');

    const edit = screen.getByRole('button', { name: 'Edit SEP 2026' });
    expect(stack(edit).flexDirection).toBe('column');
    expect(stack(edit).alignItems).toBe('center');
    expect(tile.compareDocumentPosition(edit) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();

    // the PDF icon hangs beside the Generated tile without pushing the tile off centre
    expect(getComputedStyle(screen.getByRole('button', { name: 'Download payslip PDF AUG 2026' })).position).toBe('absolute');

    await userEvent.click(edit);
    expect(getComputedStyle(screen.getByRole('textbox', { name: 'SEP 2026 Basic Salary & DA' })).textAlign).toBe('center');
  });
});
