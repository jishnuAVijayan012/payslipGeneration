import { useEffect, useRef, useState, type ClipboardEvent, type KeyboardEvent } from 'react';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { Alert, Box, Button, Link, TextField, Typography } from '@mui/material';
import AuthLayout, { AuthField } from './AuthLayout';
import { PasswordField, errorText } from '../components/common';
import { auth } from '../api';
import { useAuth } from '../auth/AuthContext';
import { checkPassword, isValidEmail, PASSWORD_RULE } from '../lib/password';

const RESEND_SECONDS = 60;

export function OtpBoxes({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const refs = useRef<(HTMLInputElement | null)[]>([]);
  const digits = Array.from({ length: 6 }, (_, i) => value[i] ?? '');
  const set = (i: number, d: string) => {
    const arr = digits.slice();
    arr[i] = d;
    onChange(arr.join('').slice(0, 6));
  };
  const onKey = (i: number, e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Backspace' && !digits[i] && i > 0) refs.current[i - 1]?.focus();
    if (e.key === 'ArrowLeft' && i > 0) refs.current[i - 1]?.focus();
    if (e.key === 'ArrowRight' && i < 5) refs.current[i + 1]?.focus();
  };
  const onPaste = (e: ClipboardEvent) => {
    const t = e.clipboardData.getData('text').replace(/\D/g, '').slice(0, 6);
    if (t) {
      e.preventDefault();
      onChange(t);
      refs.current[Math.min(t.length, 5)]?.focus();
    }
  };
  return (
    <Box role="group" aria-label="6-digit OTP" sx={{ display: 'flex', gap: 1 }} onPaste={onPaste}>
      {digits.map((d, i) => (
        <TextField
          key={i}
          value={d}
          inputRef={(el) => { refs.current[i] = el; }}
          onChange={(e) => {
            const v = e.target.value.replace(/\D/g, '').slice(-1);
            set(i, v);
            if (v && i < 5) refs.current[i + 1]?.focus();
          }}
          onKeyDown={(e) => onKey(i, e as KeyboardEvent<HTMLInputElement>)}
          slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: 1, 'aria-label': `OTP digit ${i + 1}`, style: { textAlign: 'center', fontSize: 20 } } }}
          sx={{ width: 48 }}
        />
      ))}
    </Box>
  );
}

export default function ForgotPage() {
  const navigate = useNavigate();
  const { resetPassword } = useAuth();
  const [step, setStep] = useState<1 | 2 | 3>(1);
  const [email, setEmail] = useState('');
  const [otp, setOtp] = useState('');
  const [token, setToken] = useState('');
  const [pw, setPw] = useState('');
  const [pw2, setPw2] = useState('');
  const [info, setInfo] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [left, setLeft] = useState(0);

  useEffect(() => {
    if (left <= 0) return;
    const t = setTimeout(() => setLeft((s) => s - 1), 1000);
    return () => clearTimeout(t);
  }, [left]);

  const run = async (fn: () => Promise<void>) => {
    setBusy(true);
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(errorText(e));
    } finally {
      setBusy(false);
    }
  };

  const sendOtp = () =>
    run(async () => {
      const r = await auth.forgot(email.trim());
      setInfo(r.message);
      setLeft(RESEND_SECONDS);
      setOtp('');
      setStep(2);
    });

  const verify = () =>
    run(async () => {
      const r = await auth.verifyOtp(email.trim(), otp);
      setToken(r.resetToken);
      setInfo(null);
      setStep(3);
    });

  const save = () =>
    run(async () => {
      await resetPassword(email.trim(), token, pw, 'Password reset successfully. Log in with your new password.');
      navigate('/login', { replace: true });
    });

  const pwOk = checkPassword(pw).ok && pw === pw2;

  return (
    <AuthLayout title="Forgot password" subtitle="Enter your registered email address. A 6-digit OTP will be sent to it.">
      {info && <Alert severity="info" onClose={() => setInfo(null)}>{info}</Alert>}
      {error && <Alert severity="error" role="alert">{error}</Alert>}

      {step === 1 && (
        <Box component="form" onSubmit={(e) => { e.preventDefault(); void sendOtp(); }} sx={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
          <AuthField label="Enter your registered email"><TextField type="email" placeholder="name@company.com" value={email} onChange={(e) => setEmail(e.target.value)} autoFocus /></AuthField>
          <Box sx={{ display: 'flex', gap: 2, alignItems: 'center', flexWrap: 'wrap' }}>
            <Button type="submit" variant="contained" fullWidth disabled={busy || !isValidEmail(email)} sx={{ borderRadius: '6px', height: 40 }}>Send OTP</Button>
            <Box sx={{ width: '100%', display: 'flex', justifyContent: 'center' }}><Link component={RouterLink} to="/login" sx={{ fontSize: 13 }}>Back to login</Link></Box>
          </Box>
        </Box>
      )}

      {step === 2 && (
        <Box component="form" onSubmit={(e) => { e.preventDefault(); void verify(); }} sx={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
          <Typography>Enter the 6-digit code sent to <strong>{email}</strong>. It is valid for 10 minutes.</Typography>
          <OtpBoxes value={otp} onChange={setOtp} />
          <Box sx={{ display: 'flex', gap: 2, alignItems: 'center', flexWrap: 'wrap' }}>
            <Button type="submit" variant="contained" disabled={busy || !/^\d{6}$/.test(otp)}>Verify</Button>
            <Button variant="outlined" disabled={busy || left > 0} onClick={() => void sendOtp()}>
              {left > 0 ? `Resend OTP in ${left} s` : 'Resend OTP'}
            </Button>
          </Box>
        </Box>
      )}

      {step === 3 && (
        <Box component="form" onSubmit={(e) => { e.preventDefault(); void save(); }} sx={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
          <PasswordField label="New password" autoComplete="new-password" value={pw} onChange={(e) => setPw(e.target.value)} helperText={PASSWORD_RULE} autoFocus />
          <PasswordField
            label="Confirm new password" autoComplete="new-password" value={pw2} onChange={(e) => setPw2(e.target.value)}
            error={pw2.length > 0 && pw !== pw2} helperText={pw2.length > 0 && pw !== pw2 ? 'The passwords do not match.' : ' '}
          />
          <Box><Button type="submit" variant="contained" disabled={busy || !pwOk}>Save</Button></Box>
        </Box>
      )}
    </AuthLayout>
  );
}
