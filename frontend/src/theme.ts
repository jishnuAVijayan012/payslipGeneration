import { createTheme } from '@mui/material/styles';

export const tokens = {
  brand: '#0176d3',
  brandSoft: '#eaf5fe',
  ink: '#181818',
  muted: '#5c5c5c',
  line: '#dddbda',
  ok: '#2e844a',
  okSoft: '#ebf7e6',
  warn: '#8c4b02',
  warnSoft: '#fff3dc',
  bad: '#ba0517',
  badSoft: '#fef1ee',
  page: '#f3f3f3',
};

const display = "'Space Grotesk', system-ui, sans-serif";
const body = "'Inter', system-ui, sans-serif";

export const theme = createTheme({
  palette: {
    primary: { main: tokens.brand, contrastText: '#fff' },
    success: { main: tokens.ok },
    warning: { main: tokens.warn },
    error: { main: tokens.bad },
    text: { primary: tokens.ink, secondary: tokens.muted },
    divider: tokens.line,
    background: { default: '#ffffff', paper: '#ffffff' },
  },
  shape: { borderRadius: 10 },
  typography: {
    fontFamily: body,
    fontSize: 15,
    h1: { fontFamily: display, fontSize: 28, fontWeight: 700 },
    h2: { fontFamily: display, fontSize: 21, fontWeight: 700 },
    h3: { fontFamily: display, fontSize: 17, fontWeight: 700 },
    h4: { fontFamily: display, fontSize: 22, fontWeight: 700 },
    button: { textTransform: 'none', fontWeight: 600 },
  },
  components: {
    MuiCssBaseline: {
      styleOverrides: {
        body: { color: tokens.ink },
        ':focus-visible': { outline: `3px solid ${tokens.brand}`, outlineOffset: 2 },
      },
    },
    MuiButton: {
      defaultProps: { disableElevation: true },
      styleOverrides: { root: { borderRadius: 8, padding: '10px 20px' } },
    },
    MuiCard: {
      styleOverrides: { root: { borderRadius: 16, border: `1px solid ${tokens.line}`, boxShadow: 'none' } },
    },
    MuiPaper: { styleOverrides: { rounded: { borderRadius: 16 } } },
    // Labels sit above the input, as in the prototype (not floating inside the border).
    MuiInputLabel: {
      styleOverrides: {
        root: {
          position: 'static', transform: 'none', marginBottom: 6, fontSize: 14, fontWeight: 500, color: tokens.ink,
          '&.Mui-focused': { color: tokens.ink }, '&.Mui-error': { color: tokens.ink }, '&.Mui-disabled': { color: tokens.ink },
        },
        asterisk: { color: tokens.bad },
      },
    },
    MuiOutlinedInput: {
      styleOverrides: {
        root: {
          borderRadius: 8, fontSize: 14,
          '& .MuiOutlinedInput-notchedOutline': { top: 0, borderColor: '#dde2e7', '& legend': { display: 'none' } },
          '& .MuiOutlinedInput-input': { padding: '11px 14px' },
          '&.Mui-disabled': { backgroundColor: '#f7f8fa' },
        },
      },
    },
    MuiFormHelperText: { styleOverrides: { root: { marginLeft: 0, marginRight: 0, fontSize: 12.5 } } },
    MuiTextField: { defaultProps: { size: 'small', fullWidth: true } },
    MuiTableCell: {
      styleOverrides: {
        root: { borderBottom: '1px solid #e6eaee', whiteSpace: 'nowrap', padding: '16px 14px' },
        head: { fontWeight: 700, fontSize: 12.5, letterSpacing: '.06em', textTransform: 'uppercase', color: '#4a5563' },
      },
    },
    MuiSwitch: {
      styleOverrides: {
        root: { width: 48, height: 28, padding: 0, marginRight: 8 },
        switchBase: {
          padding: 2,
          '&.Mui-checked': { transform: 'translateX(20px)', color: '#fff' },
          '&.Mui-checked + .MuiSwitch-track': { backgroundColor: tokens.ok, opacity: 1 },
          '&.Mui-disabled + .MuiSwitch-track': { opacity: 0.5 },
        },
        thumb: { width: 24, height: 24, boxShadow: 'none' },
        track: { borderRadius: 14, backgroundColor: '#c9d0d6', opacity: 1 },
      },
    },
    MuiChip: { styleOverrides: { root: { fontWeight: 600 } } },
    MuiDialog: { defaultProps: { fullWidth: true, maxWidth: 'sm' } },
  },
});
