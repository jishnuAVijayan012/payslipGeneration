import { useEffect, useState, type ReactNode } from 'react';
import { Alert, Box, Chip, IconButton, InputAdornment, TextField, Typography, type TextFieldProps } from '@mui/material';
import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';
import { useAuth } from '../auth/AuthContext';
import { tokens } from '../theme';
import type { Message } from '../api/types';

export function PageHeader({ title, subtitle, actions }: { title: string; subtitle?: string; actions?: ReactNode }) {
  return (
    <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-end', gap: 2, flexWrap: 'wrap' }}>
      <Box>
        <Typography component="h1" variant="h1">{title}</Typography>
        {subtitle && <Typography sx={{ color: tokens.muted, mt: 0.5 }}>{subtitle}</Typography>}
      </Box>
      {actions}
    </Box>
  );
}

export function PasswordField(props: TextFieldProps) {
  const [show, setShow] = useState(false);
  return (
    <TextField
      {...props}
      type={show ? 'text' : 'password'}
      slotProps={{
        ...props.slotProps,
        input: {
          endAdornment: (
            <InputAdornment position="end">
              <IconButton
                aria-label={show ? 'Hide password' : 'Show password'}
                onClick={() => setShow((s) => !s)}
                edge="end"
                size="small"
              >
                {show ? <VisibilityOff fontSize="small" /> : <Visibility fontSize="small" />}
              </IconButton>
            </InputAdornment>
          ),
        },
      }}
    />
  );
}

export function StatusPill({ active }: { active: boolean }) {
  return (
    <Chip
      size="small"
      label={active ? 'Active' : 'Inactive'}
      sx={{
        bgcolor: active ? tokens.okSoft : tokens.badSoft,
        color: active ? tokens.ok : tokens.bad,
        borderRadius: 99,
      }}
    />
  );
}

export function MessageList({ messages }: { messages: Message[] }) {
  if (messages.length === 0) return null;
  const sev = { Error: 'error', Warning: 'warning', Info: 'info' } as const;
  return (
    <Box component="ul" aria-label="Messages" sx={{ listStyle: 'none', p: 0, m: 0, display: 'flex', flexDirection: 'column', gap: 0.75 }}>
      {messages.map((m, i) => (
        <li key={i}>
          <Alert severity={sev[m.level]} sx={{ py: 0 }}>
            <strong>{m.level}</strong>: {m.text}
          </Alert>
        </li>
      ))}
    </Box>
  );
}

export function errorText(e: unknown): string {
  return e instanceof Error ? e.message : 'Something went wrong. Please try again.';
}

/** "Generator profile: Name · Role" line shown at the top of each wizard card (as in the prototype). */
export function GeneratorLine() {
  const { user } = useAuth();
  if (!user) return null;
  return (
    <Typography sx={{ color: tokens.muted, display: 'flex', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
      {/* Generator profile:
      <Box component={RouterLink} to="/profile" title="Edit profile" sx={{ color: tokens.brand, fontWeight: 600, textDecoration: 'underline' }}>{user.fullName}</Box>
      <span>· {roleLabel(user.role)}</span> */}
    </Typography>
  );
}


/** Success message with a close button; dismisses itself after 5 seconds. */
export function SuccessAlert({ text, onClose }: { text: string; onClose: () => void }) {
  useEffect(() => {
    const id = setTimeout(onClose, 5000);
    return () => clearTimeout(id);
  }, [text]); // eslint-disable-line react-hooks/exhaustive-deps
  return <Alert severity="success" onClose={onClose}>{text}</Alert>;
}
