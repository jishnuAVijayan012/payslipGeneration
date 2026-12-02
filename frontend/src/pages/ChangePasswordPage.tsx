import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Alert, Box, Button, Card, Typography } from '@mui/material';
import { PasswordField, errorText } from '../components/common';
import { auth } from '../api';
import { useAuth } from '../auth/AuthContext';
import { checkPassword, PASSWORD_RULE } from '../lib/password';

/** Forced screen: the user must set a new password before anything else. */
export default function ChangePasswordPage() {
  const { reload, logout } = useAuth();
  const navigate = useNavigate();
  const [hideNote, setHideNote] = useState(false);
  const [current, setCurrent] = useState('');
  const [pw, setPw] = useState('');
  const [pw2, setPw2] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const ok = current.length > 0 && checkPassword(pw).ok && pw === pw2;

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await auth.changePassword(current, pw);
      await reload();
      navigate('/dashboard', { replace: true });
    } catch (e) {
      setError(errorText(e));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Box sx={{ maxWidth: 520, mx: 'auto', width: '100%' }}>
      <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2 }}>
        <Typography component="h1" variant="h1">Set a new password</Typography>
        {!hideNote && <Alert severity="info" onClose={() => setHideNote(true)}>You must change your password before you can continue.</Alert>}
        {error && <Alert severity="error" role="alert">{error}</Alert>}
        <Box component="form" onSubmit={(e) => { e.preventDefault(); void submit(); }} sx={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
          <PasswordField label="Current (temporary) password" autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} autoFocus />
          <PasswordField label="New password" autoComplete="new-password" value={pw} onChange={(e) => setPw(e.target.value)} helperText={PASSWORD_RULE} />
          <PasswordField
            label="Confirm new password" autoComplete="new-password" value={pw2} onChange={(e) => setPw2(e.target.value)}
            error={pw2.length > 0 && pw !== pw2} helperText={pw2.length > 0 && pw !== pw2 ? 'The passwords do not match.' : ' '}
          />
          <Box sx={{ display: 'flex', gap: 2 }}>
            <Button type="submit" variant="contained" disabled={busy || !ok}>Save</Button>
            <Button onClick={() => void logout()}>Sign out</Button>
          </Box>
        </Box>
      </Card>
    </Box>
  );
}
