import { useCallback, useEffect, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import {
  Alert, Button, Card, Dialog, DialogActions, DialogContent, DialogContentText, DialogTitle, IconButton, Link, Switch, Table, TableBody, TableCell,
  TableHead, TableRow, Tooltip,
} from '@mui/material';
import SvgIcon from '@mui/material/SvgIcon';

import { users as api } from '../api';
import type { User } from '../api/types';
import { PageHeader, StatusPill, SuccessAlert, errorText } from '../components/common';
import { useAuth } from '../auth/AuthContext';
import { ROLES_ENABLED } from '../lib/role';

const EditOutlined = () => (
  <SvgIcon viewBox="0 0 24 24" sx={{ fontSize: 20, fill: 'none', stroke: 'currentColor', strokeWidth: 1.8, strokeLinecap: 'round', strokeLinejoin: 'round' }}><path d="M4 20h4L19 9l-4-4L4 16z" /><path d="m13 7 4 4" /></SvgIcon>
);
const DeleteOutline = () => (
  <SvgIcon viewBox="0 0 24 24" sx={{ fontSize: 20, fill: 'none', stroke: 'currentColor', strokeWidth: 1.8, strokeLinecap: 'round', strokeLinejoin: 'round' }}><path d="M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3" /></SvgIcon>
);
const MailOutline = () => (
  <SvgIcon viewBox="0 0 24 24" sx={{ fontSize: 20, fill: 'none', stroke: 'currentColor', strokeWidth: 1.8, strokeLinecap: 'round', strokeLinejoin: 'round' }}><rect x="3" y="5" width="18" height="14" rx="2" /><path d="m3 7 9 6 9-6" /></SvgIcon>
);

export default function UsersPage() {
  const { user: me } = useAuth();
  const [list, setList] = useState<User[]>([]);
  const [error, setError] = useState<string | null>(null);
  const location = useLocation();
  const [ok, setOk] = useState<string | null>(() => (location.state as { flash?: string } | null)?.flash ?? null);
  const [toDelete, setToDelete] = useState<User | null>(null);
  const [busy, setBusy] = useState(false);
  const navigate = useNavigate();

  const load = useCallback(() => {
    api.list().then(setList).catch((e) => setError(errorText(e)));
  }, []);
  useEffect(load, [load]);

  const toggle = async (u: User) => {
    setError(null);
    try {
      const r = await api.setActive(u.id, !u.isActive);
      setList((l) => l.map((x) => (x.id === r.id ? { ...r, welcomeEmailSent: x.welcomeEmailSent } : x)));
    } catch (e) { setError(errorText(e)); }
  };

  const resend = async (u: User) => {
    setBusy(true); setError(null); setOk(null);
    try {
      const r = await api.resendWelcome(u.id);
      if (r.sent) { setOk(`Welcome email sent to ${u.email}.`); setList((l) => l.map((x) => (x.id === u.id ? { ...x, welcomeEmailSent: true } : x))); }
      else setError(`The welcome email to ${u.email} was not sent: ${r.reason ?? 'unknown reason'}`);
    } catch (e) { setError(errorText(e)); } finally { setBusy(false); }
  };

  const remove = async () => {
    if (!toDelete) return;
    setBusy(true); setError(null); setOk(null);
    try {
      await api.remove(toDelete.id);
      setList((l) => l.filter((x) => x.id !== toDelete.id));
      setOk(`${toDelete.fullName} was deleted.`);
    } catch (e) { setError(errorText(e)); } finally { setBusy(false); setToDelete(null); }
  };

  return (
    <>
      <PageHeader
        title="Users"
        subtitle="People who can sign in to Payslip Wizard."
        actions={<Button variant="contained" size="large" onClick={() => navigate('/users/new')} sx={{ px: 3, py: 1.4 }}>+&nbsp; Add new user</Button>}
      />
      {error && <Alert severity="error" role="alert" onClose={() => setError(null)}>{error}</Alert>}
      {ok && <SuccessAlert text={ok} onClose={() => setOk(null)} />}
      <Card sx={{ overflowX: 'auto', px: 1.5, py: 1 }}>
        <Table aria-label="Users">
          <TableHead>
            <TableRow>
              <TableCell>Name</TableCell><TableCell>Code</TableCell>{ROLES_ENABLED && <TableCell>Role</TableCell>}<TableCell>Designation</TableCell><TableCell>Email</TableCell>
              <TableCell>Status</TableCell><TableCell>Active</TableCell><TableCell align="center">Actions</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {list.map((u) => (
              <TableRow key={u.id} hover>
                <TableCell>
                  <Link component="button" type="button" underline="hover" onClick={() => navigate(`/users/${u.id}/edit`)} aria-label={`Open ${u.fullName}`}
                    sx={{ fontWeight: 700, color: 'inherit', fontSize: 'inherit', textAlign: 'left' }}>{u.fullName}</Link>
                </TableCell>
                <TableCell>{u.employeeCode ?? ''}</TableCell>
                {ROLES_ENABLED && <TableCell>{u.role === 'Admin' ? 'Administrator' : u.role}</TableCell>}
                <TableCell>{u.designation}</TableCell>
                <TableCell>{u.email}</TableCell>
                <TableCell><StatusPill active={u.isActive} /></TableCell>
                <TableCell>
                  <Switch
                    checked={u.isActive} disabled={u.id === me?.id && u.isActive} onChange={() => void toggle(u)}
                    slotProps={{ input: { 'aria-label': `${u.isActive ? 'Deactivate' : 'Activate'} ${u.fullName}` } }}
                  />
                </TableCell>
                <TableCell align="center" sx={{ whiteSpace: 'nowrap' }}>
                  <Tooltip title="Edit"><IconButton size="small" aria-label={`Edit ${u.fullName}`} onClick={() => navigate(`/users/${u.id}/edit`)} sx={{ color: '#64748b', '&:hover': { color: 'primary.main' } }}><EditOutlined /></IconButton></Tooltip>
                  {!u.welcomeEmailSent && <Tooltip title="Resend welcome email"><span><IconButton size="small" aria-label={`Resend welcome email to ${u.fullName}`} onClick={() => void resend(u)} disabled={busy} sx={{ color: '#64748b', '&:hover': { color: 'primary.main' } }}><MailOutline /></IconButton></span></Tooltip>}
                  <Tooltip title="Delete"><span><IconButton size="small" aria-label={`Delete ${u.fullName}`} onClick={() => setToDelete(u)} disabled={u.id === me?.id} sx={{ color: '#64748b', '&:hover': { color: 'primary.main' } }}><DeleteOutline /></IconButton></span></Tooltip>
                </TableCell>
              </TableRow>
            ))}
            {list.length === 0 && <TableRow><TableCell colSpan={ROLES_ENABLED ? 8 : 7}>No users yet. Press Add new user.</TableCell></TableRow>}
          </TableBody>
        </Table>
      </Card>

      <Dialog open={toDelete !== null} onClose={() => !busy && setToDelete(null)}>
        <DialogTitle>Delete user</DialogTitle>
        <DialogContent>
          <DialogContentText>
            Delete {toDelete?.fullName} ({toDelete?.email})? This cannot be undone. A user who has uploaded salary data or generated payslips cannot be deleted; deactivate that account instead.
          </DialogContentText>
        </DialogContent>
        <DialogActions sx={{ px: 3, pb: 2 }}>
          <Button onClick={() => setToDelete(null)} disabled={busy}>Cancel</Button>
          <Button variant="contained" color="error" onClick={() => void remove()} disabled={busy}>Delete</Button>
        </DialogActions>
      </Dialog>
    </>
  );
}
