import { useEffect, useState } from 'react';
import { Alert, Box, Button, Card, IconButton, InputAdornment, MenuItem, TextField, Typography } from '@mui/material';
import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';
import type { GeneralSettings } from '../api/types';
import { settings } from '../api';
import { PageHeader, PasswordField, errorText } from '../components/common';
import { formatDateTime } from '../lib/dates';
import { isValidEmail } from '../lib/password';
import { tokens } from '../theme';

const PIN_LENGTHS = [4, 6, 8, 10];
const SESSIONS = [15, 30, 60, 120];

/** One card as in the prototype: company options, then the Payslip PIN; a single Save settings button. */
function GeneralCard() {
  const [status, setStatus] = useState<{ pinSet: boolean; pinChangedAt: string | null } | null>(null);
  const [g, setG] = useState<GeneralSettings>({ companyName: '', payslipPrefix: '', pinLength: 6, sessionMinutes: 30, requirePinDownload: true, emailPayslip: false });
  const [pin, setPin] = useState('');
  const [confirm, setConfirm] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [changing, setChanging] = useState(false);
  const [shownPin, setShownPin] = useState<string | null>(null);
  const [pinNote, setPinNote] = useState<string | null>(null);

  const toggleCurrent = async () => {
    if (shownPin !== null) { setShownPin(null); setPinNote(null); return; }
    try {
      const r = await settings.revealPin();
      if (r.pin) setShownPin(r.pin); else setPinNote('Not available for this PIN. Set the PIN once more to enable viewing.');
    } catch (e) { setError(errorText(e)); }
  };

  useEffect(() => {
    settings.status().then(setStatus).catch((e) => setError(errorText(e)));
    settings.getGeneral().then(setG).catch((e) => setError(errorText(e)));
  }, []);

  const cancelChange = () => { setChanging(false); setPin(''); setConfirm(''); };

  const digits = (v: string) => v.replace(/\D/g, '').slice(0, 10);
  const wantsPin = pin.length > 0 || confirm.length > 0;
  const mismatch = confirm.length > 0 && pin !== confirm;
  const pinBad = wantsPin && (pin.length !== g.pinLength || pin !== confirm);
  const valid = g.companyName.trim().length > 0 && !pinBad;

  const save = async () => {
    setBusy(true); setError(null); setOk(null);
    try {
      await settings.setGeneral({ ...g, companyName: g.companyName.trim(), payslipPrefix: g.payslipPrefix.trim() });
      if (wantsPin) await settings.setPin(pin, confirm);
      setPin(''); setConfirm(''); setShownPin(null); setPinNote(null); setChanging(false);
      setOk(wantsPin ? 'Settings saved. The old PIN is no longer valid.' : 'Settings saved.');
      setStatus(await settings.status());
    } catch (e) { setError(errorText(e)); } finally { setBusy(false); }
  };

  const four = { display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(2,1fr)', lg: 'repeat(4,1fr)' }, gap: '18px 20px', alignItems: 'start' } as const;
  return (
    <Card component="form" onSubmit={(e) => { e.preventDefault(); void save(); }} noValidate sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2.5 }}>
      {error && <Alert severity="error" role="alert">{error}</Alert>}
      {ok && <Alert severity="success" onClose={() => setOk(null)}>{ok}</Alert>}
      <Box sx={four}>
        <TextField label="Company name" value={g.companyName} onChange={(e) => setG({ ...g, companyName: e.target.value })} />
        <TextField label="Payslip number prefix" value={g.payslipPrefix} placeholder="PS-2026-" onChange={(e) => setG({ ...g, payslipPrefix: e.target.value })} />
        <TextField select label="Payslip PIN length" value={g.pinLength} onChange={(e) => setG({ ...g, pinLength: Number(e.target.value) })}>
          {PIN_LENGTHS.map((n) => <MenuItem key={n} value={n}>{n}</MenuItem>)}
        </TextField>
        <TextField select label="Session timeout" value={g.sessionMinutes} onChange={(e) => setG({ ...g, sessionMinutes: Number(e.target.value) })}>
          {SESSIONS.map((n) => <MenuItem key={n} value={n}>{n} minutes</MenuItem>)}
        </TextField>
      </Box>
      <Typography variant="h3">Payslip PIN</Typography>
      <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(3,1fr)' }, gap: '18px 20px', alignItems: 'start' }}>
        <TextField label="Current PIN" value={status?.pinSet ? (shownPin ?? '•'.repeat(g.pinLength)) : 'Not set'} helperText={pinNote ?? ' '}
          slotProps={{
            htmlInput: { readOnly: true, 'aria-label': shownPin !== null ? 'Current PIN (visible)' : 'Current PIN (hidden)' },
            input: status?.pinSet ? { endAdornment: (
              <InputAdornment position="end">
                <IconButton edge="end" onClick={() => void toggleCurrent()} aria-label={shownPin !== null ? 'Hide current PIN' : 'Show current PIN'}>
                  {shownPin !== null ? <VisibilityOff /> : <Visibility />}
                </IconButton>
              </InputAdornment>) } : undefined,
          }} />
        {!changing && (
          <Box sx={{ alignSelf: 'start', pt: '26px' }}>
            <Button type="button" variant="outlined" onClick={() => setChanging(true)} sx={{ height: 42 }}>{status?.pinSet ? 'Change PIN' : 'Set PIN'}</Button>
          </Box>
        )}
        {changing && (
          <>
            <PasswordField label="New PIN" placeholder="Digits only" autoComplete="off" value={pin} onChange={(e) => setPin(digits(e.target.value))}
              error={wantsPin && pin.length > 0 && pin.length !== g.pinLength} slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: 10 } }}
              helperText={wantsPin && pin.length > 0 && pin.length !== g.pinLength ? `The PIN has exactly ${g.pinLength} digits.` : ' '} />
            <PasswordField label="Confirm PIN" autoComplete="off" value={confirm} onChange={(e) => setConfirm(digits(e.target.value))}
              error={mismatch} helperText={mismatch ? 'The PINs do not match.' : ' '} slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: 10 } }} />
            <Box sx={{ gridColumn: { md: '1 / -1' } }}>
              <Button type="button" variant="text" onClick={cancelChange}>Cancel PIN change</Button>
            </Box>
          </>
        )}
      </Box>
      <Typography sx={{ color: tokens.muted, fontSize: 13, mt: -1 }}>
        One PIN for the whole company, used to generate and download payslips. Press Change PIN to enter a new one; otherwise the current PIN is kept.
        {status?.pinSet && status.pinChangedAt ? ` Last changed ${formatDateTime(status.pinChangedAt)}.` : ''}
        {!status?.pinSet ? ' No PIN is set yet; nobody can generate payslips until you set one.' : ''}
        {' '}Use the eye to view or hide the current PIN.
      </Typography>
      {/* <FormControlLabel control={<Switch checked={g.requirePinDownload} onChange={(e) => setG({ ...g, requirePinDownload: e.target.checked })} />} label="Require PIN to download PDF" sx={{ m: 0, gap: 1 }} />
      <FormControlLabel control={<Switch checked={g.emailPayslip} onChange={(e) => setG({ ...g, emailPayslip: e.target.checked })} />} label="Email payslip to employee when generated" sx={{ m: 0, gap: 1 }} /> */}
      <Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>
        <Button type="submit" variant="contained" disabled={busy || !valid} sx={{ px: 3, py: 1.3 }}>Save settings</Button>
      </Box>
    </Card>
  );
}

function EmailCard() {
  const [host, setHost] = useState('');
  const [port, setPort] = useState('587');
  const [user, setUser] = useState('');
  const [password, setPassword] = useState('');
  const [sender, setSender] = useState('');
  const [hasPassword, setHasPassword] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [to, setTo] = useState('');
  const [testMsg, setTestMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [testBusy, setTestBusy] = useState(false);

  useEffect(() => {
    settings.getEmail().then((s) => {
      setHost(s.host); setPort(String(s.port || 587)); setUser(s.user); setSender(s.sender); setHasPassword(s.hasPassword);
    }).catch((e) => setError(errorText(e)));
  }, []);

  const portNum = Number(port);
  const portBad = port.length > 0 && !(Number.isInteger(portNum) && portNum > 0 && portNum < 65536);
  const valid = host.trim() && !portBad && port && sender.trim() && isValidEmail(sender);

  const save = async () => {
    setBusy(true); setError(null); setOk(null);
    try {
      await settings.setEmail({ host: host.trim(), port: portNum, secure: true, user: user.trim(), password: password || undefined, sender: sender.trim() });
      if (password) setHasPassword(true);
      setPassword('');
      setOk('Email settings saved.');
    } catch (e) { setError(errorText(e)); } finally { setBusy(false); }
  };

  const test = async () => {
    setTestBusy(true); setTestMsg(null);
    try {
      const r = await settings.testEmail(to.trim());
      setTestMsg({ ok: true, text: r.message });
    } catch (e) { setTestMsg({ ok: false, text: errorText(e) }); } finally { setTestBusy(false); }
  };

  return (
    <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2 }}>
      <Typography variant="h3">Email (OTP mailbox)</Typography>
      {error && <Alert severity="error" role="alert">{error}</Alert>}
      {ok && <Alert severity="success" onClose={() => setOk(null)}>{ok}</Alert>}
      <Box component="form" onSubmit={(e) => { e.preventDefault(); void save(); }} sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(2,1fr)', lg: 'repeat(5,1fr)' }, gap: '18px 16px', alignItems: 'start' }}>
        <TextField label="SMTP server (host)" value={host} onChange={(e) => setHost(e.target.value)} required />
        <TextField label="Port" value={port} onChange={(e) => setPort(e.target.value.replace(/\D/g, ''))} error={portBad} required slotProps={{ htmlInput: { inputMode: 'numeric' } }} />
        <TextField label="Account (user)" value={user} onChange={(e) => setUser(e.target.value)} autoComplete="off" />
        <PasswordField
          label="Password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="new-password"
          helperText={hasPassword ? 'A password is stored and is not shown. Leave empty to keep it.' : 'No password stored yet.'}
        />
        <TextField label="Sender address" type="email" value={sender} onChange={(e) => setSender(e.target.value)} required error={sender.length > 0 && !isValidEmail(sender)} />
        <Box sx={{ gridColumn: '1 / -1' }}><Button type="submit" variant="contained" disabled={busy || !valid}>Save email settings</Button></Box>
      </Box>
      <Box component="form" onSubmit={(e) => { e.preventDefault(); void test(); }} sx={{ display: 'flex', gap: 2, alignItems: 'flex-end', flexWrap: 'wrap' }}>
        <TextField label="Send test email to" type="email" value={to} onChange={(e) => setTo(e.target.value)} sx={{ maxWidth: 320 }} />
        <Button type="submit" variant="outlined" disabled={testBusy || !isValidEmail(to)} sx={{ height: 42 }}>Send test email</Button>
      </Box>
      {testMsg && <Alert severity={testMsg.ok ? 'success' : 'error'} role="status" onClose={() => setTestMsg(null)}>{testMsg.text}</Alert>}
    </Card>
  );
}

export default function SettingsPage() {
  return (
    <>
      <PageHeader title="Settings" subtitle="Company and payslip options." />
      <GeneralCard />
      <EmailCard />
    </>
  );
}
