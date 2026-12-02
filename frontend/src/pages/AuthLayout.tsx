import type { ReactNode } from 'react';
import { Box, Typography } from '@mui/material';
import { PIcon } from '../components/icons';
import { tokens } from '../theme';

/** Label above the input (as in the prototype), not a floating label. */
export function AuthField({ label, error, children }: { label: string; error?: string | null; children: ReactNode }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.75, fontSize: 12, fontWeight: 500, color: '#5e6b78' }}>
      {label}
      {children}
      {error && <Box component="span" role="alert" sx={{ color: '#ba0517', fontSize: 13, fontWeight: 400 }}>{error}</Box>}
    </Box>
  );
}

/** Centered card on a light grey page, as in the approved prototype (login, forgot password). */
export default function AuthLayout({ title, subtitle, children, note }: { title: string; subtitle?: string; children: ReactNode; note?: string }) {
  return (
    <Box sx={{ minHeight: '100vh', bgcolor: '#f4f6f8', display: 'grid', placeItems: 'center', p: 3 }}>
      <Box
        sx={{
          width: 'min(440px,100%)', bgcolor: '#fff', border: '1px solid #dde2e7', borderRadius: '12px', p: 5,
          display: 'flex', flexDirection: 'column', gap: 2.25, color: '#1b2733',
          '& .MuiOutlinedInput-root': { borderRadius: '6px', bgcolor: '#fff', fontSize: 14, color: '#1b2733' },
          '& .MuiOutlinedInput-notchedOutline': { borderColor: '#dde2e7' },
          '& .MuiOutlinedInput-input': { py: '10.5px', px: '12px', height: '21px' },
          '& .MuiFormHelperText-root': { mx: 0 },
        }}
      >
        <Box aria-hidden sx={{ width: 60, height: 60, borderRadius: '16px', bgcolor: tokens.brand, color: '#fff', display: 'grid', placeItems: 'center', alignSelf: 'center' }}>
          <PIcon name="logo" sx={{ fontSize: 34 }} />
        </Box>
        <Typography component="h1" sx={{ font: "700 22px/1.25 'Inter', system-ui, sans-serif", m: 0, color: '#1b2733', textAlign: 'center' }}>{title}</Typography>
        {subtitle && <Typography sx={{ color: '#5e6b78', fontSize: 14, lineHeight: 1.5, mt: 0.5, textAlign: 'center' }}>{subtitle}</Typography>}
        {children}
        {note && <Typography sx={{ color: '#5c5c5c', fontSize: 14 }}>{note}</Typography>}
      </Box>
    </Box>
  );
}
