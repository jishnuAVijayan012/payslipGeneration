import { useState, type FormEvent } from 'react';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { Alert, Box, Button, Link, TextField } from '@mui/material';
import AuthLayout, { AuthField } from './AuthLayout';
import { PasswordField, errorText } from '../components/common';
import { useAuth } from '../auth/AuthContext';

export default function LoginPage() {
  const { login, notice, clearNotice } = useAuth();
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [touched, setTouched] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setTouched(true);
    if (!email.trim() || !password) return;
    setBusy(true);
    setError(null);
    clearNotice();
    try {
      const u = await login(email, password);
      navigate(u.mustChangePassword ? '/change-password' : '/dashboard', { replace: true });
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <AuthLayout title="Payslip Generation" subtitle="Sign in with your company account" note="Five failed attempts lock the account for 15 minutes.">
      <Box component="form" onSubmit={submit} noValidate sx={{ display: 'flex', flexDirection: 'column', gap: 2.25 }}>
        {notice && <Alert severity="info" onClose={clearNotice}>{notice}</Alert>}
        <AuthField label="Email" error={touched && !email.trim() ? 'Enter your email.' : null}>
          {/* not type="email": the browser hides leading and trailing spaces from the page, so they could not be removed */}
          <TextField autoComplete="username" placeholder="name@company.com" value={email} autoFocus
            onChange={(e) => setEmail(e.target.value.replace(/\s/g, ''))} onKeyDown={(e) => { if (e.key === ' ') e.preventDefault(); }}
            slotProps={{ htmlInput: { inputMode: 'email', autoCapitalize: 'none', spellCheck: false } }} />
        </AuthField>
        <AuthField label="Password" error={touched && !password ? 'Enter your password.' : null}>
          <PasswordField autoComplete="current-password" placeholder="••••••••••" value={password} onChange={(e) => setPassword(e.target.value)} />
        </AuthField>
        <Box sx={{ display: 'flex', justifyContent: 'center' }}><Link component={RouterLink} to="/forgot" sx={{ fontSize: 13 }}>Forgot password?</Link></Box>
        {error && <Alert severity="error" role="alert">{error}</Alert>}
        <Button type="submit" variant="contained" fullWidth disabled={busy} sx={{ borderRadius: '6px', height: 37, fontSize: 14, mt: 0.5 }}>
          {busy ? 'Signing in…' : 'Log in'}
        </Button>
      </Box>
    </AuthLayout>
  );
}
