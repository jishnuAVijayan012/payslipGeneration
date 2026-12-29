import { useEffect, useRef, useState } from 'react';
import { Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogContentText, DialogTitle } from '@mui/material';
import { settings } from '../api';
import { tokens } from '../theme';

interface Props {
  open: boolean;
  monthLabels: string[];
  hasSignature: boolean;
  /** 'download' re-downloads payslips that are already generated */
  mode?: 'generate' | 'download';
  /** resolves on success; throws an Error with the message to show */
  onSubmit: (pin: string) => Promise<void>;
  onClose: () => void;
}

/** One box per digit, as in the prototype; the number of boxes is the PIN length set in Settings. */
export default function PinDialog({ open, monthLabels, hasSignature, mode = 'generate', onSubmit, onClose }: Props) {
  const [len, setLen] = useState(6);
  const [sealSet, setSealSet] = useState(true);
  const [signatureSet, setSignatureSet] = useState(true);
  const [pin, setPin] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const boxes = useRef<(HTMLInputElement | null)[]>([]);

  useEffect(() => {
    if (open) settings.pinLength().then((r) => { setLen(r.pinLength); setSealSet(r.sealSet !== false); setSignatureSet(r.signatureSet !== false); }).catch(() => undefined);
  }, [open]);

  const sealMissing = mode === 'generate' && !sealSet;
  const signatureMissing = mode === 'generate' && (!hasSignature || !signatureSet);
  const valid = pin.length === len && !sealMissing && !signatureMissing;
  const focus = (i: number) => setTimeout(() => boxes.current[Math.max(0, Math.min(i, len - 1))]?.focus(), 0);

  const type = (i: number, raw: string) => {
    const chars = raw.replace(/\D/g, '');
    if (!chars) { setPin(pin.slice(0, i) + pin.slice(i + 1)); return; }
    setPin((pin.slice(0, i) + chars + pin.slice(i + 1)).slice(0, len));
    focus(i + chars.length);
  };

  const close = () => {
    if (busy) return;
    setPin('');
    setError(null);
    onClose();
  };

  const submit = async () => {
    if (!valid || busy) return;
    setBusy(true);
    setError(null);
    try {
      await onSubmit(pin);
      setPin('');
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not generate the payslip.');
      setPin('');
      focus(0);
    } finally {
      setBusy(false);
    }
  };

  const n = monthLabels.length;
  return (
    <Dialog open={open} onClose={close} aria-labelledby="pin-title" maxWidth="xs" fullWidth>
      <form onSubmit={(e) => { e.preventDefault(); void submit(); }}>
        <DialogTitle id="pin-title">Enter PIN</DialogTitle>
        <DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
          <DialogContentText sx={{ fontSize: 14 }}>
            Enter your {len}-digit PIN to {mode === 'download' ? 'download' : 'generate'} {n} payslip{n === 1 ? '' : 's'} ({monthLabels.join(', ')}).
          </DialogContentText>
          {signatureMissing && (
            <Alert severity="error" role="alert">
              Your signature is not uploaded. Upload it in Profile before generating payslips.
            </Alert>
          )}
          {sealMissing && (
            <Alert severity="error" role="alert">
              The company seal is not uploaded. Upload it in Settings (an administrator can do this) before generating payslips.
            </Alert>
          )}
          {error && <Alert severity="error" role="alert">{error}</Alert>}
          <Box role="group" aria-label="PIN" sx={{ display: 'flex', justifyContent: 'center', gap: 1.5, py: 1 }}>
            {Array.from({ length: len }, (_, i) => (
              <Box
                key={i} component="input" type="password" inputMode="numeric" autoComplete="off" autoFocus={i === 0}
                aria-label={`PIN digit ${i + 1}`} value={pin[i] ?? ''} ref={(el: HTMLInputElement | null) => { boxes.current[i] = el; }}
                onChange={(e: React.ChangeEvent<HTMLInputElement>) => type(i, e.target.value)}
                onFocus={(e: React.FocusEvent<HTMLInputElement>) => e.target.select()}
                onKeyDown={(e: React.KeyboardEvent<HTMLInputElement>) => { if (e.key === 'Backspace' && !pin[i]) focus(i - 1); }}
                sx={{ width: 48, height: 48, textAlign: 'center', fontSize: 20, border: `1px solid ${tokens.line}`, borderRadius: '8px', outline: 'none', '&:focus': { borderColor: tokens.brand, boxShadow: `0 0 0 2px ${tokens.brand}33` } }}
              />
            ))}
          </Box>
        </DialogContent>
        <DialogActions sx={{ px: 3, pb: 2.5, gap: 1.5, '& > :not(style)': { m: 0, flex: 1 } }}>
          <Button variant="outlined" onClick={close} disabled={busy}>Cancel</Button>
          <Button type="submit" variant="contained" disabled={!valid || busy}>
            {busy ? (mode === 'download' ? 'Downloading…' : 'Generating…') : 'Confirm'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
