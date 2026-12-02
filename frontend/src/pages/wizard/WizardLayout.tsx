import { useEffect } from 'react';
import { Outlet, useLocation, useNavigate } from 'react-router-dom';
import { Box } from '@mui/material';
import { dashboard } from '../../api';
import WizardTabs, { type WizardStep } from '../../components/WizardTabs';
import { PageHeader } from '../../components/common';
import { useWizard, WizardProvider } from './WizardContext';

const SUB: Record<WizardStep, string> = {
  1: 'Step 1 of 3: upload the salary data file.',
  2: 'Step 2 of 3: type a name or code, then pick from the list.',
  3: 'Step 3 of 3: review, edit and generate payslips.',
};

function Inner() {
  const { uploadDone, setUploadDone, employee } = useWizard();
  const navigate = useNavigate();
  const loc = useLocation();

  // Step 1 counts as complete once data exists on the server (an earlier upload) or a file was uploaded now.
  useEffect(() => {
    dashboard.get().then((d) => { if (d.data.employees > 0) setUploadDone(true); }).catch(() => undefined);
  }, [setUploadDone]);

  const current: WizardStep = loc.pathname.includes('/details') ? 3 : loc.pathname.includes('/employees') ? 2 : 1;

  const go = (s: WizardStep) => {
    if (s === 1) navigate('/wizard/upload');
    else if (s === 2) navigate('/wizard/employees');
    else if (employee) navigate(`/wizard/details/${employee.id}`);
  };

  return (
    <>
      <PageHeader title={current === 1 ? 'Payslip Wizard' : current === 2 ? 'Select Employee' : 'View Details'} subtitle={SUB[current]} />
      <WizardTabs current={current} uploadDone={uploadDone} employeeSelected={!!employee} onNavigate={go} />
      <Box><Outlet /></Box>
    </>
  );
}

export default function WizardLayout() {
  return (
    <WizardProvider>
      <Inner />
    </WizardProvider>
  );
}
