import { useEffect, useRef, useState } from 'react';
import { Alert, Box, Button, Card, IconButton, InputAdornment, MenuItem, TextField, Typography } from '@mui/material';
import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';
import type { GeneralSettings } from '../api/types';
import { settings } from '../api';
import { PageHeader, PasswordField, SuccessAlert, errorText } from '../components/common';
import { formatDateTime } from '../lib/dates';
import { isValidEmail } from '../lib/password';
import { tokens } from '../theme';

/** Decided at the review of 1 December 2026: the PIN is always 6 digits and is not configurable. */
const PIN_DIGITS = 6;
/** Review of 5 December 2026: the idle time is at most 60 minutes on the live system. */
const SESSIONS = [15, 30, 60];
const SEAL_MAX_BYTES = 1024 * 1024;
const SEAL_MAX_PX = 1000;

/** Browser-side check of the company seal image (the server checks it again). Returns an error text or null. */
async function checkSealFile(file: File): Promise<string | null> {
  if (!['image/png', 'image/jpeg'].includes(file.type)) return 'The company seal must be a PNG or JPG image.';
  if (file.size > SEAL_MAX_BYTES) return 'The company seal must be at most 1 MB.';
  try {
    const bmp = await createImageBitmap(file);
    const { width, height } = bmp;
    bmp.close();
    if (width > SEAL_MAX_PX || height > SEAL_MAX_PX) return `The company seal must be at most ${SEAL_MAX_PX} by ${SEAL_MAX_PX} pixels (this one is ${width} by ${height}).`;
  } catch {
    return 'This file is not a readable image.';
  }
  return null;
}

/** The company seal is common: one image, printed on every payslip next to the signature of whoever generates it. */
function SealCard() {
  const fileRef = useRef<HTMLInputElement>(null);
  const [has, setHas] = useState(false);
  const [bust, setBust] = useState(() => Date.now());
  const [failed, setFailed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);

  useEffect(() => { settings.status().then((s) => setHas(s.sealSet)).catch((e) => setError(errorText(e))); }, []);

  const onFile = async (file: File | undefined) => {
    if (!file) return;
    setError(null); setOk(null);
    const problem = await checkSealFile(file);
    if (problem) { setError(problem); if (fileRef.current) fileRef.current.value = ''; return; }
    setBusy(true);
    try {
      await settings.uploadSeal(file);
      setHas(true); setFailed(false); setBust(Date.now()); setOk('Company seal saved.');
    } catch (e) { setError(errorText(e)); } finally { setBusy(false); if (fileRef.current) fileRef.current.value = ''; }
  };

  const remove = async () => {
    setBusy(true); setError(null); setOk(null);
    try { await settings.removeSeal(); setHas(false); setOk('Company seal removed.'); } catch (e) { setError(errorText(e)); } finally { setBusy(false); }
  };

  return (
    <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2 }}>
      <Typography variant="h3">Company seal</Typography>
      {error && <Alert severity="error" role="alert" onClose={() => setError(null)}>{error}</Alert>}
      {ok && <SuccessAlert text={ok} onClose={() => setOk(null)} />}
      <Box sx={{ border: `1px dashed ${tokens.line}`, borderRadius: 2, p: 2, minHeight: 100, display: 'grid', placeItems: 'center', maxWidth: 320 }}>
        {has && !failed ? (
          <img src={settings.sealUrl(bust)} alt="Current company seal" style={{ maxWidth: '100%', maxHeight: 160 }} onError={() => setFailed(true)} />
        ) : (
          <Typography sx={{ color: tokens.muted }}>No company seal uploaded</Typography>
        )}
      </Box>
      <Box sx={{ display: 'flex', gap: 1.5, flexWrap: 'wrap' }}>
        <input ref={fileRef} id="seal-file" type="file" accept="image/png,image/jpeg" hidden onChange={(e) => void onFile(e.target.files?.[0])} />
        <Button variant="outlined" disabled={busy} onClick={() => fileRef.current?.click()}>{busy ? 'Working…' : has ? 'Replace seal' : 'Upload seal'}</Button>
        {has && <Button color="error" disabled={busy} onClick={() => void remove()}>Remove seal</Button>}
      </Box>
      <Typography variant="body2" sx={{ color: tokens.muted }}>
        PNG or JPG, at most 1 MB and {SEAL_MAX_PX} by {SEAL_MAX_PX} pixels. One seal for the whole company: it is printed on every payslip next to the signature of the person who generates it. Each user still uploads their own signature in Profile.
      </Typography>
    </Card>
  );
}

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
  const pinBad = wantsPin && (pin.length !== PIN_DIGITS || pin !== confirm);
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

  const four = { display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(2,1fr)', lg: 'repeat(3,1fr)' }, gap: '18px 20px', alignItems: 'start' } as const;
  return (
    <Card component="form" onSubmit={(e) => { e.preventDefault(); void save(); }} noValidate sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2.5 }}>
      {error && <Alert severity="error" role="alert" onClose={() => setError(null)}>{error}</Alert>}
      {ok && <SuccessAlert text={ok} onClose={() => setOk(null)} />}
      <Box sx={four}>
        <TextField label="Company name" value={g.companyName} onChange={(e) => setG({ ...g, companyName: e.target.value })} />
        {/* Payslip number prefix: hidden because payslips have no number yet (it was stored but never printed). Restore together with payslip numbering.
        <TextField label="Payslip number prefix" value={g.payslipPrefix} placeholder="PS-2026-" onChange={(e) => setG({ ...g, payslipPrefix: e.target.value })} /> */}
        <TextField select label="Session timeout" value={g.sessionMinutes} onChange={(e) => setG({ ...g, sessionMinutes: Number(e.target.value) })}>
          {SESSIONS.map((n) => <MenuItem key={n} value={n}>{n} minutes</MenuItem>)}
        </TextField>
      </Box>
      <Typography variant="h3">Payslip PIN</Typography>
      <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(3,1fr)' }, gap: '18px 20px', alignItems: 'start' }}>
        <TextField label="Current PIN" value={status?.pinSet ? (shownPin ?? '•'.repeat(PIN_DIGITS)) : 'Not set'} helperText={pinNote ?? ' '}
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
              error={wantsPin && pin.length > 0 && pin.length !== PIN_DIGITS} slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: PIN_DIGITS } }}
              helperText={wantsPin && pin.length > 0 && pin.length !== PIN_DIGITS ? `The PIN has exactly ${PIN_DIGITS} digits.` : ' '} />
            <PasswordField label="Confirm PIN" autoComplete="off" value={confirm} onChange={(e) => setConfirm(digits(e.target.value))}
              error={mismatch} helperText={mismatch ? 'The PINs do not match.' : ' '} slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: PIN_DIGITS } }} />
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
      {error && <Alert severity="error" role="alert" onClose={() => setError(null)}>{error}</Alert>}
      {ok && <SuccessAlert text={ok} onClose={() => setOk(null)} />}
      <Box component="form" onSubmit={(e) => { e.preventDefault(); void save(); }} sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(2,1fr)', lg: 'repeat(5,1fr)' }, gap: '18px 16px', alignItems: 'start' }}>
        <TextField label="SMTP server (host)" value={host} onChange={(e) => setHost(e.target.value)} required />
        <TextField label="Port" value={port} onChange={(e) => setPort(e.target.value.replace(/\D/g, ''))} error={portBad} required slotProps={{ htmlInput: { inputMode: 'numeric' } }} />
        <TextField label="Account (user)" value={user} onChange={(e) => setUser(e.target.value)} autoComplete="off" />
        <PasswordField
          label="Password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="new-password"
          helperText={hasPassword ? 'A password is stored and is not shown. Leave empty to keep it.' : 'No password stored yet.'}
        />
        <TextField label="Sender email" type="email" value={sender} onChange={(e) => setSender(e.target.value)} required error={sender.length > 0 && !isValidEmail(sender)} />
        <Box sx={{ gridColumn: '1 / -1' }}><Button type="submit" variant="contained" disabled={busy || !valid}>Save email settings</Button></Box>
      </Box>
      <Box component="form" onSubmit={(e) => { e.preventDefault(); void test(); }} sx={{ display: 'flex', gap: 2, alignItems: 'flex-end', flexWrap: 'wrap' }}>
        <TextField label="Send test email to" type="email" value={to} onChange={(e) => setTo(e.target.value)} sx={{ maxWidth: 320 }} />
        <Button type="submit" variant="outlined" disabled={testBusy || !isValidEmail(to)} sx={{ height: 42 }}>Send test email</Button>
      </Box>
      {testMsg && (testMsg.ok
        ? <SuccessAlert text={testMsg.text} onClose={() => setTestMsg(null)} />
        : <Alert severity="error" role="status" onClose={() => setTestMsg(null)}>{testMsg.text}</Alert>)}
    </Card>
  );
}

export default function SettingsPage() {
  return (
    <>
      <PageHeader title="Settings" subtitle="Company and payslip options." />
      <GeneralCard />
      <SealCard />
      <EmailCard />
    </>
  );
}
