import type { ReactElement } from 'react';
import { roleLabel } from '../lib/role';
import { useNavigate } from 'react-router-dom';
import { Box, ButtonBase, Typography } from '@mui/material';
import { PIcon } from '../components/icons';
import { useAuth } from '../auth/AuthContext';
import { PageHeader } from '../components/common';
import { tokens } from '../theme';

function Tile({ icon, title, hint, to }: { icon: ReactElement; title: string; hint: string; to: string }) {
  const navigate = useNavigate();
  return (
    <ButtonBase
      onClick={() => navigate(to)}
      sx={{
        display: 'flex', flexDirection: 'column', alignItems: 'flex-start', gap: 2, p: 3.5, minHeight: 228, textAlign: 'left',
        border: `1px solid ${tokens.line}`, borderRadius: '20px', justifyContent: 'flex-start',
        '&:hover': { borderColor: tokens.brand, boxShadow: '0 6px 20px rgba(1,118,211,.18)' },
      }}
    >
      <Box aria-hidden sx={{ width: 84, height: 84, borderRadius: '22px', bgcolor: tokens.brandSoft, color: tokens.brand, display: 'grid', placeItems: 'center', '& svg': { fontSize: 48 } }}>
        {icon}
      </Box>
      <Typography variant="h4" component="span">{title}</Typography>
      <Typography component="span" sx={{ color: tokens.muted, fontSize: 14 }}>{hint}</Typography>
    </ButtonBase>
  );
}

export default function DashboardPage() {
  const { user } = useAuth();
  if (!user) return null;
  return (
    <>
      <PageHeader
        title={`${roleLabel(user.role)} dashboard`}
        subtitle={user.role === 'Admin' ? 'Manage payslips, people and system settings.' : 'Prepare and generate payslips.'}
      />
      <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit,minmax(260px,1fr))', gap: 2.5 }}>
        {user.role === 'Admin' ? (
          <>
            <Tile icon={<PIcon name="wiz" />} title="Payslip Wizard" hint="Upload salary data, pick an employee and generate payslips" to="/wizard/upload" />
            <Tile icon={<PIcon name="users" />} title="Users" hint="Add and manage HR and Accountant users" to="/users" />
            <Tile icon={<PIcon name="log" />} title="Activity Log" hint="See who did what and when" to="/activity-log" />
            <Tile icon={<PIcon name="set" />} title="Settings" hint="Company, payslip and security options" to="/settings" />
          </>
        ) : (
          <>
            <Tile icon={<PIcon name="up" />} title="Upload Salary Data" hint="Start with the monthly salary file" to="/wizard/upload" />
            <Tile icon={<PIcon name="det" />} title="View Details" hint="Pick an employee, then review, edit and generate payslips" to="/wizard/employees" />
          </>
        )}
      </Box>
    </>
  );
}
