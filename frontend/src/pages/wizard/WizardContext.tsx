import { createContext, useContext, useMemo, useState, type ReactNode } from 'react';
import type { EmployeeRef } from '../../api/types';

interface WizardState {
  uploadDone: boolean;
  setUploadDone: (v: boolean) => void;
  year: string;
  setYear: (y: string) => void;
  employee: EmployeeRef | null;
  setEmployee: (e: EmployeeRef | null) => void;
}

const Ctx = createContext<WizardState | null>(null);

export function WizardProvider({ children, initialUploadDone = false }: { children: ReactNode; initialUploadDone?: boolean }) {
  const [uploadDone, setUploadDone] = useState(initialUploadDone);
  const [year, setYear] = useState('');
  const [employee, setEmployee] = useState<EmployeeRef | null>(null);
  const value = useMemo(
    () => ({ uploadDone, setUploadDone, year, setYear, employee, setEmployee }),
    [uploadDone, year, employee],
  );
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}

export function useWizard(): WizardState {
  const v = useContext(Ctx);
  if (!v) throw new Error('useWizard must be used inside WizardProvider');
  return v;
}
