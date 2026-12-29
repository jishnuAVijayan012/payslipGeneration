import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import PinDialog from './PinDialog';
import WizardTabs, { isStepEnabled } from './WizardTabs';

const uploaded = vi.hoisted(() => ({ sealSet: true, signatureSet: true }));   // what the server says is uploaded
vi.mock('../api', () => ({ settings: { pinLength: () => Promise.resolve({ pinLength: 6, ...uploaded }) } }));

describe('PinDialog', () => {
  const setup = (onSubmit = vi.fn().mockResolvedValue(undefined)) => {
    render(<PinDialog open monthLabels={['Oct 2026']} hasSignature onSubmit={onSubmit} onClose={() => undefined} />);
    return { onSubmit, button: screen.getByRole('button', { name: 'Confirm' }) };
  };

  it('shows one box per digit and enables Confirm only when all are filled', async () => {
    const user = userEvent.setup();
    const { button, onSubmit } = setup();
    expect(screen.getAllByLabelText(/PIN digit/)).toHaveLength(6);
    expect(screen.getByText(/Enter your 6-digit PIN to generate 1 payslip/)).toBeInTheDocument();
    expect(button).toBeDisabled();
    await user.keyboard('12345');
    expect(button).toBeDisabled();
    await user.keyboard('6');
    expect(button).toBeEnabled();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it('ignores letters, uses password-type boxes and shows the server error', async () => {
    const user = userEvent.setup();
    const { button } = setup(vi.fn().mockRejectedValue(new Error('PIN is incorrect.')));
    expect(screen.getByLabelText('PIN digit 1')).toHaveAttribute('type', 'password');
    await user.keyboard('ab123456');
    expect(button).toBeEnabled();
    await user.click(button);
    expect(await screen.findByRole('alert')).toHaveTextContent('PIN is incorrect.');
  });

  it.each([
    ['the seal is missing', false, true, [/company seal is not uploaded/i]],
    ['the signature is missing', true, false, [/signature is not uploaded/i]],
    ['both are missing', false, false, [/company seal is not uploaded/i, /signature is not uploaded/i]],
  ])('blocks generating when %s', async (_, sealSet, signatureSet, warnings) => {
    Object.assign(uploaded, { sealSet, signatureSet });
    const user = userEvent.setup();
    const { button, onSubmit } = setup();
    for (const warning of warnings) expect(await screen.findByText(warning)).toBeInTheDocument();
    await user.keyboard('123456');
    expect(button).toBeDisabled();
    expect(onSubmit).not.toHaveBeenCalled();
    Object.assign(uploaded, { sealSet: true, signatureSet: true });
  });

  it('blocks a user with no signature before the server has answered', () => {
    render(<PinDialog open monthLabels={['Oct 2026']} hasSignature={false} onSubmit={vi.fn()} onClose={() => undefined} />);
    expect(screen.getByText(/signature is not uploaded/i)).toBeInTheDocument();
  });

  it('does not block downloading an already generated payslip', async () => {
    Object.assign(uploaded, { sealSet: false, signatureSet: false });
    const user = userEvent.setup();
    render(<PinDialog open mode="download" monthLabels={['Oct 2026']} hasSignature onSubmit={vi.fn()} onClose={() => undefined} />);
    await user.keyboard('123456');
    expect(screen.getByRole('button', { name: 'Confirm' })).toBeEnabled();
    Object.assign(uploaded, { sealSet: true, signatureSet: true });
  });
});

describe('WizardTabs gating', () => {
  it('rules', () => {
    expect(isStepEnabled(1, { uploadDone: false, employeeSelected: false })).toBe(true);
    expect(isStepEnabled(2, { uploadDone: false, employeeSelected: false })).toBe(false);
    expect(isStepEnabled(3, { uploadDone: true, employeeSelected: false })).toBe(false);
    expect(isStepEnabled(3, { uploadDone: true, employeeSelected: true })).toBe(true);
  });

  it('disables later tabs until the previous step is complete and navigates on click', async () => {
    const user = userEvent.setup();
    const onNavigate = vi.fn();
    const { rerender } = render(<WizardTabs current={1} uploadDone={false} employeeSelected={false} onNavigate={onNavigate} />);
    expect(screen.getByRole('tab', { name: /Upload/ })).toBeEnabled();
    expect(screen.getByRole('tab', { name: /Select employee/ })).toBeDisabled();
    expect(screen.getByRole('tab', { name: /View details/ })).toBeDisabled();

    rerender(<WizardTabs current={2} uploadDone employeeSelected={false} onNavigate={onNavigate} />);
    expect(screen.getByRole('tab', { name: /Select employee/ })).toBeEnabled();
    expect(screen.getByRole('tab', { name: /View details/ })).toBeDisabled();

    rerender(<WizardTabs current={3} uploadDone employeeSelected onNavigate={onNavigate} />);
    await user.click(screen.getByRole('tab', { name: /Upload/ }));
    expect(onNavigate).toHaveBeenCalledWith(1);
    expect(screen.getByRole('tab', { name: /View details/ })).toHaveAttribute('aria-selected', 'true');
  });
});
