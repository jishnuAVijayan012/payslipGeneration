import { useState } from 'react';
import { roleLabel } from '../lib/role';
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import {
  AppBar, Avatar, Box, Drawer, IconButton, List, ListItemButton, ListItemIcon, ListItemText, Toolbar, Typography, Link,
} from '@mui/material';
import { PIcon } from './icons';
import MenuIcon from '@mui/icons-material/Menu';
import { useAuth } from '../auth/AuthContext';
import { tokens } from '../theme';
import type { Role } from '../api/types';
import type { ReactElement } from 'react';

export const WIDTH = 280;

export interface NavItem {
  to: string;
  label: string;
  icon: ReactElement;
  admin?: boolean;
  hideForAdmin?: boolean;
  match: string;
}

export const NAV: NavItem[] = [
  { to: '/dashboard', label: 'Dashboard', icon: <PIcon name="dash" />, match: '/dashboard' },
  { to: '/wizard/upload', label: 'Payslip Wizard', icon: <PIcon name="wiz" />, hideForAdmin: true, match: '/wizard' },
  { to: '/users', label: 'Users', icon: <PIcon name="users" />, admin: true, match: '/users' },
  { to: '/activity-log', label: 'Activity Log', icon: <PIcon name="log" />, admin: true, match: '/activity-log' },
  { to: '/settings', label: 'Settings', icon: <PIcon name="set" />, admin: true, match: '/settings' },
];

export function menuFor(role: Role): NavItem[] {
  return NAV.filter((n) => (!n.admin || role === 'Admin') && !(n.hideForAdmin && role === 'Admin'));
}

export function initials(name: string): string {
  return name.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]?.toUpperCase()).join('') || '?';
}

function SidebarContent({ onNavigate }: { onNavigate?: () => void }) {
  const { user, logout } = useAuth();
  const loc = useLocation();
  const navigate = useNavigate();
  if (!user) return null;
  const forced = user.mustChangePassword;
  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 3, p: 2, height: '100%' }}>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.75, px: 1, py: 0.5 }}>
        <Box
          aria-hidden
          sx={{ width: 60, height: 60, borderRadius: '16px', bgcolor: tokens.brand, color: '#fff', display: 'grid', placeItems: 'center' }}
        >
          <PIcon name="logo" sx={{ fontSize: 34 }} />
        </Box>
        <Typography sx={{ fontFamily: "'Space Grotesk', sans-serif", fontWeight: 700, fontSize: 25, lineHeight: 1.1, color: tokens.brand }}>
          Payslip Wizard
        </Typography>
      </Box>
      <Box component="nav" aria-label="Main menu">
        <List disablePadding sx={{ display: 'flex', flexDirection: 'column', gap: 0.75 }}>
          {(forced ? [] : menuFor(user.role)).map((n) => {
            const active = loc.pathname.startsWith(n.match);
            return (
              <ListItemButton
                key={n.to}
                component={NavLink}
                to={n.to}
                onClick={onNavigate}
                aria-current={active ? 'page' : undefined}
                sx={{
                  borderRadius: '12px', py: 1.5, color: active ? tokens.brand : '#3e3e3c',
                  bgcolor: active ? tokens.brandSoft : undefined, fontWeight: active ? 600 : 400,
                  boxShadow: active ? `inset 4px 0 0 ${tokens.brand}` : undefined,
                  '&:hover': { bgcolor: tokens.brandSoft, color: tokens.brand },
                }}
              >
                <ListItemIcon sx={{ color: 'inherit', minWidth: 42 }}>{n.icon}</ListItemIcon>
                <ListItemText primary={n.label} slotProps={{ primary: { fontSize: 17, fontWeight: 'inherit' } }} />
              </ListItemButton>
            );
          })}
        </List>
      </Box>
      <Box sx={{ mt: 'auto', display: 'flex', flexDirection: 'column', gap: 1 }}>
        <Box
          component="button"
          type="button"
          onClick={() => { if (!forced) { navigate('/profile'); onNavigate?.(); } }}
          aria-label={`Signed in as ${user.fullName}, ${user.role}. Open profile`}
          sx={{
            display: 'flex', alignItems: 'center', gap: 1.75, p: 1.75, border: `1px solid ${tokens.line}`, borderRadius: '14px',
            bgcolor: '#fff', textAlign: 'left', cursor: forced ? 'default' : 'pointer', font: 'inherit', width: '100%',
            '&:hover': { bgcolor: tokens.brandSoft, borderColor: tokens.brand },
          }}
        >
          <Avatar sx={{ width: 50, height: 50, bgcolor: tokens.brand, fontWeight: 700, fontSize: 18 }}>{initials(user.fullName)}</Avatar>
          <Box sx={{ minWidth: 0 }}>
            <Typography noWrap sx={{ fontWeight: 700, fontSize: 17 }}>{user.fullName}</Typography>
            <Typography sx={{ fontSize: 14, color: tokens.muted }}>{roleLabel(user.role)}</Typography>
          </Box>
        </Box>
        <Link
          component="button"
          type="button"
          underline="always"
          onClick={() => { void logout(); }}
          sx={{ color: tokens.muted, textAlign: 'left', px: 1.25, fontSize: 14 }}
        >
          Sign out
        </Link>
      </Box>
    </Box>
  );
}

export default function AppShell() {
  const [open, setOpen] = useState(false);
  return (
    <Box sx={{ display: 'flex', minHeight: '100vh' }}>
      <Box
        component="aside"
        sx={{ width: WIDTH, flex: 'none', borderRight: `1px solid ${tokens.line}`, display: { xs: 'none', md: 'block' }, position: 'sticky', top: 0, height: '100vh' }}
      >
        <SidebarContent />
      </Box>
      <Drawer open={open} onClose={() => setOpen(false)} sx={{ display: { md: 'none' } }} slotProps={{ paper: { sx: { width: WIDTH } } }}>
        <SidebarContent onNavigate={() => setOpen(false)} />
      </Drawer>
      <Box sx={{ flex: 1, minWidth: 0 }}>
        <AppBar position="static" color="inherit" elevation={0} sx={{ display: { md: 'none' }, borderBottom: `1px solid ${tokens.line}` }}>
          <Toolbar>
            <IconButton edge="start" aria-label="Open menu" onClick={() => setOpen(true)}><MenuIcon /></IconButton>
            <Typography sx={{ ml: 1, fontFamily: "'Space Grotesk'", fontWeight: 700, color: tokens.brand }}>Payslip Wizard</Typography>
          </Toolbar>
        </AppBar>
        <Box component="main" sx={{ p: { xs: 2, md: '32px clamp(16px,4vw,48px)' }, display: 'flex', flexDirection: 'column', gap: 3 }}>
          <Outlet />
        </Box>
      </Box>
    </Box>
  );
}
