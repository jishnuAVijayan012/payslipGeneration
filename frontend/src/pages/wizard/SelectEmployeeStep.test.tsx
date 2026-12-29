import { describe, expect, it, vi } from 'vitest';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { employees, years } from '../../api';
import SelectEmployeeStep from './SelectEmployeeStep';
import { WizardProvider } from './WizardContext';

vi.mock('../../api', () => ({
  years: { list: vi.fn(async () => ['2026-27']) },
  employees: { list: vi.fn(async () => ({ items: [{ id: 1, code: 'EMP001', name: 'Priya Nair', designation: 'Engineer' }], total: 1, page: 1, pageSize: 50 })) },
}));
vi.mock('../../components/common', () => ({ GeneratorLine: () => null, errorText: String }));

const page = (show: boolean) => (
  <MemoryRouter><WizardProvider>{show && <SelectEmployeeStep />}</WizardProvider></MemoryRouter>
);
const field = () => screen.getByRole('combobox', { name: 'Employee' });

async function pick() {
  await userEvent.click(field());
  await userEvent.click(await screen.findByRole('option', { name: 'Priya Nair · EMP001' }));
}

describe('SelectEmployeeStep', () => {
  it('shows the employee code in the field after selection, and after coming back to the step', async () => {
    const view = render(page(true));
    await pick();
    expect(field()).toHaveValue('Priya Nair · EMP001');
    await userEvent.tab();
    expect(field()).toHaveValue('Priya Nair · EMP001');

    view.rerender(page(false));
    view.rerender(page(true));
    expect(field()).toHaveValue('Priya Nair · EMP001');
  });

  // jsdom has no layout, so this pins the thing that lets a long label wrap; a single-line input clips the code
  it('uses a field that can wrap a long name and code', () => {
    render(page(true));
    expect(field().tagName).toBe('TEXTAREA');
  });

  it('keeps the selection when Enter is pressed in the field', async () => {
    render(page(true));
    await pick();
    await userEvent.keyboard('{Enter}');   // focus stays in the field and the list is closed after a pick
    expect(field()).toHaveValue('Priya Nair · EMP001');
    expect(screen.getByRole('button', { name: 'Next: view details' })).toBeEnabled();
  });

  it('selects with the keyboard', async () => {
    render(page(true));
    await userEvent.click(field());
    await screen.findByRole('option');
    await userEvent.keyboard('{ArrowDown}{Enter}');
    expect(field()).toHaveValue('Priya Nair · EMP001');
  });

  // the server answers 50 at a time, so the field has to ask for the rest itself
  it('lists every employee when there are more than one page of them', async () => {
    const all = Array.from({ length: 120 }, (_, i) => ({ id: i + 1, code: `EMP${i + 1}`, name: `Person ${i + 1}`, designation: 'Engineer' }));
    const one = vi.mocked(employees.list).getMockImplementation()!;
    vi.mocked(employees.list).mockImplementation(async (_year, page) => ({ items: all.slice((page - 1) * 50, page * 50), total: all.length, page, pageSize: 50 }));

    render(page(true));
    await userEvent.click(field());
    await waitFor(() => expect(screen.getAllByRole('option')).toHaveLength(120));
    await userEvent.click(screen.getByRole('option', { name: 'Person 120 · EMP120' }));
    expect(field()).toHaveValue('Person 120 · EMP120');
    vi.mocked(employees.list).mockImplementation(one);
  }, 30000);

  it("never offers another year's employees while the new year is still loading", async () => {
    const one = vi.mocked(employees.list).getMockImplementation()!;
    vi.mocked(years.list).mockResolvedValueOnce(['2026-27', '2025-26']);
    vi.mocked(employees.list).mockImplementation((year, page) => (year === '2026-27' ? one(year, page) : new Promise(() => {})));

    render(page(true));
    await userEvent.click(field());
    await screen.findByRole('option');
    await userEvent.keyboard('{Escape}');
    await userEvent.click(screen.getByRole('combobox', { name: 'Financial year' }));
    await userEvent.click(screen.getByRole('option', { name: '2025-26' }));
    await userEvent.click(field());
    expect(screen.queryByRole('option')).toBeNull();
    vi.mocked(employees.list).mockImplementation(one);
  });

  it('ignores a slow answer to a search that has been typed past', async () => {
    const one = vi.mocked(employees.list).getMockImplementation()!;
    let answerFirst = () => {};
    vi.mocked(employees.list).mockImplementation((year, page, search) => (search
      ? one(year, page)
      : new Promise((done) => { answerFirst = () => done({ items: [{ id: 2, code: 'OLD1', name: 'Old Answer', designation: 'Engineer' }], total: 1, page: 1, pageSize: 50 }); })));

    render(page(true));
    await userEvent.click(field());
    await waitFor(() => expect(employees.list).toHaveBeenCalled());
    await new Promise((r) => setTimeout(r, 300));
    await userEvent.type(field(), 'Pri');
    await screen.findByRole('option', { name: 'Priya Nair · EMP001' });
    await act(async () => answerFirst());
    expect(screen.queryByRole('option', { name: 'Old Answer · OLD1' })).toBeNull();
    vi.mocked(employees.list).mockImplementation(one);
  });

  it('still searches by name when the selected text is edited', async () => {
    render(page(true));
    await pick();
    await userEvent.type(field(), '{Backspace}');
    expect(field()).toHaveValue('Priya Nair · EMP00');
    await waitFor(() => expect(employees.list).toHaveBeenLastCalledWith('2026-27', 1, 'Priya Nair'));
    expect(screen.getByRole('button', { name: 'Next: view details' })).toBeDisabled();
  });
});
