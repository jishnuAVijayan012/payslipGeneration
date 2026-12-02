import { useRef, useState } from 'react';
import { roleLabel } from '../lib/role';
import { Alert, Avatar, Box, Button, Card, Chip, Typography, TextField } from '@mui/material';
import { initials } from '../components/AppShell';
import { auth, profile } from '../api';
import { useAuth } from '../auth/AuthContext';
import { PageHeader, PasswordField, errorText } from '../components/common';
import { checkPassword, PASSWORD_RULE } from '../lib/password';
import { tokens } from '../theme';

const MAX_BYTES = 1024 * 1024;
const MAX_W = 1000;
const MAX_H = 400;

/** VAL-09, browser side. Returns an error text or null. */
export async function checkSignatureFile(file: File): Promise<string | null> {
  if (!['image/png', 'image/jpeg'].includes(file.type)) return 'The signature must be a PNG or JPG image.';
  if (file.size > MAX_BYTES) return 'The signature must be at most 1 MB.';
  try {
    const bmp = await createImageBitmap(file);
    const { width, height } = bmp;
    bmp.close();
    if (width > MAX_W || height > MAX_H) return `The signature must be at most ${MAX_W} by ${MAX_H} pixels (this one is ${width} by ${height}).`;
  } catch {
    return 'This file is not a readable image.';
  }
  return null;
}

export default function ProfilePage() {
  const { user, setUser } = useAuth();
  const fileRef = useRef<HTMLInputElement>(null);
  const [bust, setBust] = useState(() => Date.now());
  const [sigError, setSigError] = useState<string | null>(null);
  const [sigOk, setSigOk] = useState<string | null>(null);
  const [sigBusy, setSigBusy] = useState(false);
  const [imgFailed, setImgFailed] = useState(false);

  const [current, setCurrent] = useState('');
  const [pw, setPw] = useState('');
  const [pw2, setPw2] = useState('');
  const [pwError, setPwError] = useState<string | null>(null);
  const [pwOk, setPwOk] = useState<string | null>(null);
  const [pwBusy, setPwBusy] = useState(false);

  const [editing, setEditing] = useState(false);
  const [d, setD] = useState({ fullName: '', designation: '' });
  const [detError, setDetError] = useState<string | null>(null);
  const [detOk, setDetOk] = useState<string | null>(null);
  const [detBusy, setDetBusy] = useState(false);

  if (!user) return null;

  const startEdit = () => {
    setD({ fullName: user.fullName, designation: user.designation });
    setDetError(null); setDetOk(null); setEditing(true);
  };
  const saveDetails = async () => {
    setDetBusy(true); setDetError(null); setDetOk(null);
    try {
      setUser(await profile.update({ ...d, fullName: d.fullName.trim(), designation: d.designation.trim(), mobile: user.mobile ?? '', department: user.department ?? '', city: user.city ?? '' }));
      setEditing(false); setDetOk('Profile saved.');
    } catch (e) { setDetError(errorText(e)); } finally { setDetBusy(false); }
  };

  const onFile = async (file: File | undefined) => {
    if (!file) return;
    setSigError(null);
    setSigOk(null);
    const problem = await checkSignatureFile(file);
    if (problem) {
      setSigError(problem);
      if (fileRef.current) fileRef.current.value = '';
      return;
    }
    setSigBusy(true);
    try {
      const u = await profile.uploadSignature(file);
      setUser(u);
      setBust(Date.now());
      setImgFailed(false);
      setSigOk('Signature saved.');
    } catch (e) {
      setSigError(errorText(e));
    } finally {
      setSigBusy(false);
      if (fileRef.current) fileRef.current.value = '';
    }
  };

  const savePw = async () => {
    setPwBusy(true);
    setPwError(null);
    setPwOk(null);
    try {
      await auth.changePassword(current, pw);
      setCurrent(''); setPw(''); setPw2('');
      setPwOk('Password changed.');
    } catch (e) {
      setPwError(errorText(e));
    } finally {
      setPwBusy(false);
    }
  };

  const canSavePw = current.length > 0 && checkPassword(pw).ok && pw === pw2;

  return (
    <>
      <PageHeader title={`${roleLabel(user.role)} profile`} subtitle={editing ? 'Editing. Save when done.' : 'Your details. Press Edit profile to change them.'} />
      <Card component="form" onSubmit={(e) => { e.preventDefault(); void saveDetails(); }} noValidate sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2.5 }}>
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 2 }}>
          <Avatar sx={{ width: 72, height: 72, bgcolor: tokens.brand, fontSize: 26, fontWeight: 700 }}>{initials(user.fullName)}</Avatar>
          <Box>
            <Typography variant="h2">{user.fullName}</Typography>
            <Chip size="small" label={roleLabel(user.role)} sx={{ bgcolor: tokens.okSoft, color: tokens.ok, borderRadius: 99 }} />
          </Box>
        </Box>
        {detError && <Alert severity="error" role="alert">{detError}</Alert>}
        {detOk && <Alert severity="success">{detOk}</Alert>}
        <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: 'repeat(2,1fr)', lg: 'repeat(4,1fr)' }, gap: '18px 20px' }}>
          <TextField label="Full name" value={editing ? d.fullName : user.fullName} onChange={(e) => setD({ ...d, fullName: e.target.value })} slotProps={{ input: { readOnly: !editing } }} />
          <TextField label="Employee code" value={user.employeeCode ?? ''} slotProps={{ input: { readOnly: true } }} />
          <TextField label="Email" value={user.email} slotProps={{ input: { readOnly: true } }} />
          <TextField label="Designation" value={editing ? d.designation : user.designation} onChange={(e) => setD({ ...d, designation: e.target.value })} slotProps={{ input: { readOnly: !editing } }} />
        </Box>
        <Typography variant="body2" sx={{ color: tokens.muted }}>Employee code, email and role are set by the administrator and are read-only.</Typography>
        <Box sx={{ display: 'flex', gap: 1.5, justifyContent: 'flex-end' }}>
          {!editing && <Button variant="contained" onClick={startEdit}>Edit profile</Button>}
          {editing && <Button variant="outlined" onClick={() => setEditing(false)} disabled={detBusy}>Cancel</Button>}
          {editing && <Button type="submit" variant="contained" disabled={detBusy || !d.fullName.trim() || !d.designation.trim()}>Save profile</Button>}
        </Box>
      </Card>

      {user.role !== 'Admin' && <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2 }}>
        <Typography variant="h2">Signature</Typography>
        <Box sx={{ border: `1px dashed ${tokens.line}`, borderRadius: 2, p: 2, minHeight: 100, display: 'grid', placeItems: 'center', maxWidth: 520 }}>
          {user.hasSignature && !imgFailed ? (
            <img src={profile.signatureUrl(bust)} alt="Your current signature" style={{ maxWidth: '100%', maxHeight: 160 }} onError={() => setImgFailed(true)} />
          ) : (
            <Typography sx={{ color: tokens.muted }}>No signature uploaded</Typography>
          )}
        </Box>
        {sigError && <Alert severity="error" role="alert">{sigError}</Alert>}
        {sigOk && <Alert severity="success">{sigOk}</Alert>}
        <Box>
          <input
            ref={fileRef} id="sig-file" type="file" accept="image/png,image/jpeg" hidden
            onChange={(e) => void onFile(e.target.files?.[0])}
          />
          <Button variant="outlined" disabled={sigBusy} onClick={() => fileRef.current?.click()}>
            {sigBusy ? 'Uploading…' : 'Upload signature'}
          </Button>
          <Typography variant="body2" sx={{ color: tokens.muted, mt: 1 }}>PNG or JPG, at most 1 MB and 1000 by 400 pixels. A new upload replaces the old one.</Typography>
        </Box>
      </Card>}

      <Card sx={{ p: 3 }}>
        <Typography variant="h2" sx={{ mb: 2 }}>Change password</Typography>
        <Box component="form" onSubmit={(e) => { e.preventDefault(); void savePw(); }} sx={{ display: 'flex', flexDirection: 'column', gap: 2, maxWidth: 420 }}>
          {pwError && <Alert severity="error" role="alert">{pwError}</Alert>}
          {pwOk && <Alert severity="success">{pwOk}</Alert>}
          <PasswordField label="Current password" autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} />
          <PasswordField label="New password" autoComplete="new-password" value={pw} onChange={(e) => setPw(e.target.value)} helperText={PASSWORD_RULE} />
          <TextField
            label="Confirm new password" type="password" autoComplete="new-password" value={pw2} onChange={(e) => setPw2(e.target.value)}
            error={pw2.length > 0 && pw !== pw2} helperText={pw2.length > 0 && pw !== pw2 ? 'The passwords do not match.' : ' '}
          />
          <Box><Button type="submit" variant="contained" disabled={pwBusy || !canSavePw}>Save</Button></Box>
        </Box>
      </Card>
    </>
  );
}
