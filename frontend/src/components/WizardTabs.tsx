import { Box, ButtonBase } from '@mui/material';
import { tokens } from '../theme';

export type WizardStep = 1 | 2 | 3;

export interface TabState {
  uploadDone: boolean;
  employeeSelected: boolean;
}

/** Earlier tabs are always available; a later tab only when the step before it is complete. */
export function isStepEnabled(step: WizardStep, s: TabState): boolean {
  if (step === 1) return true;
  if (step === 2) return s.uploadDone;
  return s.uploadDone && s.employeeSelected;
}

const LABELS: Record<WizardStep, string> = { 1: 'Upload', 2: 'Select employee', 3: 'View details' };

interface Props extends TabState {
  current: WizardStep;
  onNavigate: (step: WizardStep) => void;
}

export default function WizardTabs({ current, uploadDone, employeeSelected, onNavigate }: Props) {
  const steps: WizardStep[] = [1, 2, 3];
  return (
    <Box role="tablist" aria-label="Payslip wizard steps" sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
      {steps.map((s) => {
        const enabled = isStepEnabled(s, { uploadDone, employeeSelected });
        const active = s === current;
        const done = s < current;
        return (
          <ButtonBase
            key={s}
            role="tab"
            aria-selected={active}
            aria-current={active ? 'step' : undefined}
            disabled={!enabled}
            onClick={() => onNavigate(s)}
            sx={{
              px: 1.75, py: 0.75, borderRadius: 99, fontSize: 13,
              border: `1px solid ${active ? tokens.brand : done ? tokens.ok : tokens.line}`,
              bgcolor: active ? tokens.brand : done ? tokens.okSoft : '#fff',
              color: active ? '#fff' : done ? tokens.ok : tokens.muted,
              fontWeight: active ? 600 : 400, opacity: enabled ? 1 : 0.6,
            }}
          >
            {done ? '✓' : s}. {LABELS[s]}
          </ButtonBase>
        );
      })}
    </Box>
  );
}
