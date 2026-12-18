import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Alert, Box, Button, Card, MenuItem, Switch, TextField, Typography } from '@mui/material';
import { users as api } from '../api';
import type { Role, User } from '../api/types';
import { PageHeader, errorText } from '../components/common';
import { isValidEmail } from '../lib/password';
import { ROLES_ENABLED } from '../lib/role';

const ROLES: Role[] = ['HR', 'Accountant'];

interface F { fullName: string; employeeCode: string; email: string; designation: string; role: Role; active: boolean }
const EMPTY: F = { fullName: '', employeeCode: '', email: '', designation: '', role: 'HR', active: true };

/** "Add new user" and "Edit user": only name, employee code, work email, designation, role and status. No password is set here: when the user is created, a welcome email with a Create password link is sent. Forgot password works as well. */
export default function UserFormPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const isNew = !id;
  const [f, setF] = useState<F>(EMPTY);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (isNew) return;
    api.list().then((list) => {
      const u = list.find((x: User) => String(x.id) === id);
      if (!u) { setError('User not found.'); return; }
      setF({ fullName: u.fullName, employeeCode: u.employeeCode ?? '', email: u.email, designation: u.designation, role: u.role, active: u.isActive });
    }).catch((e) => setError(errorText(e)));
  }, [id, isNew]);

  const set = (k: keyof F) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value });
  const emailBad = isNew && f.email.length > 0 && !isValidEmail(f.email);
  const valid = f.fullName.trim() && f.employeeCode.trim() && f.designation.trim() && (!isNew || isValidEmail(f.email));

  const submit = async () => {
    setBusy(true); setError(null);
    const common = { fullName: f.fullName.trim(), role: f.role, designation: f.designation.trim(), employeeCode: f.employeeCode.trim() };
    try {
      if (isNew) {
        const u = await api.create({ ...common, email: f.email.trim(), active: f.active });
        navigate('/users', { state: { flash: u.welcomeMailSent === false ? 'User created, but no welcome email was sent because Email settings are not configured. Set them up in Settings, then ask the user to use Forgot password.' : `User created. A welcome email with a Create password link is being sent to ${u.email}.` } });
        return;
      }
      await api.update(Number(id), common);
      navigate('/users');
    } catch (e) { setError(errorText(e)); } finally { setBusy(false); }
  };

  return (
    <>
      <PageHeader title={isNew ? 'Add new user' : 'Edit user'}
        // subtitle={isNew ? 'No password is set here. The user opens the sign-in page and chooses Forgot password to create one.' : 'The email cannot be changed.'} />
        subtitle={isNew ? ' ' : 'The email cannot be changed.'} />
      
      <Card component="form" onSubmit={(e) => { e.preventDefault(); void submit(); }} noValidate sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 3 }}>
        {error && <Alert severity="error" role="alert">{error}</Alert>}
        <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: 'repeat(2,1fr)', lg: `repeat(${ROLES_ENABLED ? 5 : 4},1fr)` }, gap: '18px 20px', alignItems: 'start' }}>
          <TextField label="Full name" value={f.fullName} onChange={set('fullName')} required autoFocus />
          <TextField label="Employee code" value={f.employeeCode} onChange={set('employeeCode')} required />
          <TextField label="Work email" type="email" value={f.email} onChange={set('email')} disabled={!isNew} error={emailBad} helperText={emailBad ? 'Enter a valid email address.' : ' '} required />
          <TextField label="Designation" value={f.designation} onChange={set('designation')} required />
          {ROLES_ENABLED && (
            <TextField select label="Role" value={f.role} onChange={set('role')}>
              {ROLES.map((r) => <MenuItem key={r} value={r}>{r}</MenuItem>)}
            </TextField>
          )}
        </Box>
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.5 }}>
          <Typography>Status</Typography>
          <Switch checked={f.active} disabled={!isNew} onChange={(e) => setF({ ...f, active: e.target.checked })} slotProps={{ input: { 'aria-label': 'Status' } }} />
          <Typography>{f.active ? 'Active' : 'Inactive'}</Typography>
          {!isNew && <Typography sx={{ color: '#5c5c5c', fontSize: 13 }}>(change it with the switch in the Users list)</Typography>}
        </Box>
        <Box sx={{ display: 'flex', gap: 1.5, justifyContent: 'flex-end' }}>
          <Button variant="outlined" onClick={() => navigate('/users')} disabled={busy}>Cancel</Button>
          <Button type="submit" variant="contained" disabled={busy || !valid}>Save</Button>
        </Box>
      </Card>
    </>
  );
}
