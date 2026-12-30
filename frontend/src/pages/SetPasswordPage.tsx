import { useState } from 'react';
import { Link as RouterLink, useNavigate, useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, Link } from '@mui/material';
import AuthLayout from './AuthLayout';
import { PasswordField, errorText } from '../components/common';
import { useAuth } from '../auth/AuthContext';
import { checkPassword, PASSWORD_RULE } from '../lib/password';

/** Opened from the link in the welcome email: the user chooses a password straight away (no OTP step). */
export default function SetPasswordPage() {
  const navigate = useNavigate();
  const { resetPassword } = useAuth();
  const [params] = useSearchParams();
  const email = params.get('email') ?? '';
  const token = params.get('token') ?? '';
  const [pw, setPw] = useState('');
  const [pw2, setPw2] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await resetPassword(email, token, pw, 'Password created successfully. Log in with your new password.');
      navigate('/login', { replace: true });
    } catch (e) {
      setError(errorText(e));
    } finally {
      setBusy(false);
    }
  };

  const linkBad = !email || !token;
  return (
    <AuthLayout title="Create your password" subtitle={linkBad ? undefined : `Choose a password for ${email}.`}>
      {linkBad && <Alert severity="error" role="alert">This link is not complete. Open the link from your email again, or use Forgot password.</Alert>}
      {error && <Alert severity="error" role="alert" onClose={() => setError(null)}>{error}</Alert>}
      {!linkBad && (
        <Box component="form" onSubmit={(e) => { e.preventDefault(); void save(); }} sx={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
          <PasswordField label="New password" autoComplete="new-password" value={pw} onChange={(e) => setPw(e.target.value)} helperText={PASSWORD_RULE} autoFocus />
          <PasswordField
            label="Confirm new password" autoComplete="new-password" value={pw2} onChange={(e) => setPw2(e.target.value)}
            error={pw2.length > 0 && pw !== pw2} helperText={pw2.length > 0 && pw !== pw2 ? 'The passwords do not match.' : ' '}
          />
          <Button type="submit" variant="contained" disabled={busy || !checkPassword(pw).ok || pw !== pw2} sx={{ borderRadius: '6px', height: 40 }}>Save password</Button>
        </Box>
      )}
      <Box sx={{ display: 'flex', justifyContent: 'center' }}><Link component={RouterLink} to="/login" sx={{ fontSize: 13 }}>Back to login</Link></Box>
    </AuthLayout>
  );
}
