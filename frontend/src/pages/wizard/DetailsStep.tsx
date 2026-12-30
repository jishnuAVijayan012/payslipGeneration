import { useCallback, useEffect, useMemo, useState } from 'react';
import { useBlocker, useNavigate, useParams } from 'react-router-dom';
import {
  Alert, Box, Button, Card, Checkbox, Dialog, DialogActions, DialogContent, DialogContentText, DialogTitle, Snackbar,
  Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField, Typography,
} from '@mui/material';
import { PIcon, PdfIcon } from '../../components/icons';
import { ApiError, employees as api, payslips, years as yearsApi } from '../../api';
import type { MonthCol, MonthsResponse } from '../../api/types';
import { GeneratorLine, errorText } from '../../components/common';
import PinDialog from '../../components/PinDialog';
import { useAuth } from '../../auth/AuthContext';
import { formatDateTime } from '../../lib/dates';
import { canGenerate, computeTotals, draftLines, parseAmount, pdfPasswordText, PDF_NAME_LETTERS, validateDraft } from '../../lib/salary';
import { tokens } from '../../theme';
import { useWizard } from './WizardContext';

type Drafts = Record<number, Record<string, string>>;

const stickyCell = { position: 'sticky', left: 0, bgcolor: '#fff', zIndex: 1, minWidth: 220 } as const;

/** ₹58,709 (Indian grouping; paise only when there are some), as in the prototype. */
function rupees(n: number): string {
  return '₹' + n.toLocaleString('en-IN', { minimumFractionDigits: Number.isInteger(n) ? 0 : 2, maximumFractionDigits: 2 });
}

function baseEditable(m: MonthCol) {
  return m.hasData && !m.isGenerated && m.id != null;
}

export default function DetailsStep() {
  const { employeeId } = useParams();
  const id = Number(employeeId);
  const navigate = useNavigate();
  const { user } = useAuth();
  /** A month cancelled by the administrator can be edited by an administrator only; HR and Accountant edit months that were never generated. */
  const monthEditable = (m: MonthCol) => baseEditable(m) && (!m.isCancelled || user?.role === 'Admin');
  const { year, setYear, setEmployee } = useWizard();

  const [data, setData] = useState<MonthsResponse | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [ticked, setTicked] = useState<Set<number>>(new Set());
  const [editingIds, setEditingIds] = useState<Set<number>>(new Set());
  const editing = editingIds.size > 0;
  const [drafts, setDrafts] = useState<Drafts>({});
  const [saving, setSaving] = useState(false);
  const [pinOpen, setPinOpen] = useState(false);
  const [dlMonth, setDlMonth] = useState<MonthCol | null>(null);
  const [toast, setToast] = useState<string | null>(null);
  const [unlock, setUnlock] = useState<MonthCol | null>(null);
  const [reason, setReason] = useState('');
  const [unlockBusy, setUnlockBusy] = useState(false);
  const [unlockError, setUnlockError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoadError(null);
    try {
      let y = year;
      if (!y) {
        const ys = await yearsApi.list();
        y = ys[0] ?? '';
        setYear(y);
      }
      const r = await api.months(id, y);
      setData(r);
      setEmployee(r.employee);
      setTicked(new Set());
      setEditingIds(new Set());
      setDrafts({});
      setConflict(false);
    } catch (e) {
      setLoadError(errorText(e));
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id, year]);

  useEffect(() => { void load(); }, [load]);

  const dirty = useMemo(() => {
    if (!editing || !data) return false;
    return data.months.some((m) => {
      if (!monthEditable(m)) return false;
      const dm = drafts[m.id as number];
      return !!dm && data.components.some((c) => parseAmount(dm[c.code] ?? '') !== (m.lines[c.code] ?? 0));
    });
  }, [editing, data, drafts]);

  const blocker = useBlocker(({ currentLocation, nextLocation }) => dirty && currentLocation.pathname !== nextLocation.pathname);

  useEffect(() => {
    if (!dirty) return;
    const h = (e: BeforeUnloadEvent) => { e.preventDefault(); };
    window.addEventListener('beforeunload', h);
    return () => window.removeEventListener('beforeunload', h);
  }, [dirty]);

  const draftError = data ? validateDraft(drafts, data.components, data.months) : null;

  const startEdit = (m: MonthCol) => {
    if (!data || m.id == null) return;
    const id0 = m.id;
    setDrafts((d) => ({ ...d, [id0]: Object.fromEntries(data.components.map((c) => [c.code, String(m.lines[c.code] ?? 0)])) }));
    setEditingIds((s0) => new Set(s0).add(id0));
    setError(null);
    setTicked(new Set());
  };
  const stopEdit = (id0: number) => {
    setEditingIds((s0) => { const n = new Set(s0); n.delete(id0); return n; });
    setDrafts((d) => { const n = { ...d }; delete n[id0]; return n; });
  };
  const discardAll = () => { setEditingIds(new Set()); setDrafts({}); setError(null); setConflict(false); };

  /** Save one month (the save icon above it) or, with no argument, every month being edited. */
  const save = async (only?: MonthCol): Promise<boolean> => {
    if (!data) return false;
    if (draftError) { setError(draftError); return false; }
    const pool = only ? [only] : data.months.filter((m) => m.id != null && editingIds.has(m.id));
    const changed = pool.filter((m) => {
      if (!monthEditable(m)) return false;
      const dm = drafts[m.id as number];
      return dm && data.components.some((c) => parseAmount(dm[c.code]) !== (m.lines[c.code] ?? 0));
    });
    if (changed.length === 0) { pool.forEach((m) => m.id != null && stopEdit(m.id)); return true; }
    setSaving(true);
    setError(null);
    try {
      const r = await api.saveMonths(id, {
        year: data.year,
        months: changed.map((m) => ({
          id: m.id as number,
          rowVersion: m.rowVersion,
          lines: draftLines(drafts[m.id as number], data.components),
        })),
      });
      setData(r);
      pool.forEach((m) => m.id != null && stopEdit(m.id));
      setToast('Saved.');
      return true;
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) setConflict(true);
      setError(errorText(e));
      return false;
    } finally {
      setSaving(false);
    }
  };

  const generate = async (pin: string) => {
    if (!data) return;
    const ids = data.months.filter((m) => m.id != null && ticked.has(m.id)).map((m) => m.id as number);
    const name = await payslips.generate({ employeeId: id, salaryMonthIds: ids, pin });
    setPinOpen(false);
    setToast(`Downloaded ${name}. The PDF opens with the password ${pdfPasswordText(data.months, ids, data.employee.code)}.`);
    await load();
  };

  const redownload = async (pin: string) => {
    if (!data || !dlMonth || dlMonth.id == null) return;
    const name = await payslips.redownload({ employeeId: id, salaryMonthIds: [dlMonth.id], pin });
    setDlMonth(null);
    setToast(`Downloaded ${name}. The PDF opens with the password ${pdfPasswordText(data.months, [dlMonth.id], data.employee.code)}.`);
  };

  const doUnlock = async () => {
    if (!unlock?.id) return;
    setUnlockBusy(true);
    setUnlockError(null);
    try {
      await payslips.cancel(unlock.id, reason.trim());
      setUnlock(null);
      setReason('');
      setToast('Payslip cancelled. The month is open for generation again.');
      await load();
    } catch (e) {
      setUnlockError(errorText(e));
    } finally {
      setUnlockBusy(false);
    }
  };

  const toggle = (m: MonthCol) => {
    if (m.id == null) return;
    setTicked((s) => {
      const n = new Set(s);
      if (n.has(m.id as number)) n.delete(m.id as number); else n.add(m.id as number);
      return n;
    });
  };

  if (loadError) {
    return (
      <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2 }}>
        <Alert severity="error" role="alert">{loadError}</Alert>
        <Box><Button onClick={() => navigate('/wizard/employees')}>Back</Button></Box>
      </Card>
    );
  }
  if (!data) return <Typography role="status">Loading…</Typography>;

  const shown = data.months.filter((m) => m.hasData);
  const tickedMonths = data.months.filter((m) => m.id != null && ticked.has(m.id));
  const generateEnabled = canGenerate(data.months, ticked, editing || dirty);
  const earnings = data.components.filter((c) => c.side === 'Earning');
  const deductions = data.components.filter((c) => c.side === 'Deduction');

  const cellFor = (m: MonthCol, code: string) => {
    if (!m.hasData) return '–';
    if (m.id != null && editingIds.has(m.id) && monthEditable(m)) {
      const text = drafts[m.id as number]?.[code] ?? '';
      const bad = parseAmount(text) === null;
      const comp = data.components.find((c) => c.code === code)!;
      return (
        <TextField
          value={text} error={bad} size="small" sx={{ width: 124, display: 'block', ml: 'auto' }}
          onChange={(e) => {
            // numbers only: digits and a single decimal point
            const raw = e.target.value.replace(/[^\d.]/g, '');
            const i = raw.indexOf('.');
            const v = i < 0 ? raw : raw.slice(0, i + 1) + raw.slice(i + 1).replace(/\./g, '');
            setDrafts((d) => ({ ...d, [m.id as number]: { ...d[m.id as number], [code]: v } }));
          }}
          slotProps={{ htmlInput: { inputMode: 'decimal', 'aria-label': `${m.label} ${comp.label}`, style: { textAlign: 'center', padding: '6px 10px', width: '100%' } } }}
        />
      );
    }
    return rupees(m.lines[code] ?? 0);
  };

  const totalsFor = (m: MonthCol) => {
    if (!m.hasData) return null;
    if (m.id != null && editingIds.has(m.id) && monthEditable(m)) return computeTotals(draftLines(drafts[m.id as number] ?? {}, data.components), data.components);
    return { totalEarnings: m.totalEarnings, totalDeductions: m.totalDeductions, net: m.net };
  };

  const numCell = { textAlign: 'center' as const, minWidth: 190 };   // month columns: everything is centred under the month
  const labelCell = { ...stickyCell, fontWeight: 400 };

  const groupRows = (label: string, comps: typeof earnings, totalLabel: string, totalKey: 'totalEarnings' | 'totalDeductions') => (
    <>
      <TableRow><TableCell colSpan={shown.length + 1} sx={{ ...stickyCell, fontWeight: 700 }}>{label}</TableCell></TableRow>
      {comps.map((c) => (
        <TableRow key={c.code}>
          <TableCell sx={labelCell} component="th" scope="row">{c.label}</TableCell>
          {shown.map((m) => <TableCell key={m.month} sx={numCell}>{cellFor(m, c.code)}</TableCell>)}
        </TableRow>
      ))}
      <TableRow>
        <TableCell sx={{ ...labelCell, fontWeight: 700 }} component="th" scope="row">{totalLabel}</TableCell>
        {shown.map((m) => {
          const t = totalsFor(m);
          return <TableCell key={m.month} sx={{ ...numCell, fontWeight: 700 }}>{t ? rupees(t[totalKey]) : '\u2013'}</TableCell>;
        })}
      </TableRow>
    </>
  );

  const pill = (text: string, ok: boolean) => (
    <Typography component="span" sx={{ bgcolor: ok ? tokens.okSoft : tokens.warnSoft, color: ok ? tokens.ok : tokens.warn, borderRadius: 99, px: 1.5, py: 0.25, fontWeight: 600, fontSize: 13, whiteSpace: 'nowrap' }}>{text}</Typography>
  );

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
      {error && (
        <Alert severity="error" role="alert" action={conflict ? <Button color="inherit" size="small" onClick={() => void load()}>Reload</Button> : undefined}>
          {error}
        </Alert>
      )}
      {editing && !error && draftError && <Alert severity="warning">{draftError}</Alert>}

      <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2 }}>
        <GeneratorLine />
        <Box sx={{ display: 'flex', gap: 4, flexWrap: 'wrap', fontSize: 15 }}>
          <span>Employee ID: <b>{data.employee.code}</b></span>
          <span>Employee Name: <b>{data.employee.name}</b></span>
          <span>Designation: <b>{data.employee.designation}</b></span>
        </Box>
        {/* Review of 5 December 2026: the month header and the Component column stay in view while scrolling (down and across);
            the tick to generate a month is in the header, the edit pencil is in the Status row at the bottom. */}
        <TableContainer sx={{ maxHeight: 'calc(100vh - 260px)', minHeight: 320 }}>
          <Table stickyHeader aria-label="Salary details by month" sx={{ minWidth: 900, '& .MuiTableCell-root': { py: '12px' } }}>
            <TableHead>
              <TableRow>
                <TableCell sx={{ ...labelCell, top: 0, zIndex: 4 }}>Component</TableCell>
                {shown.map((m) => (
                  <TableCell key={m.month} scope="col" sx={{ ...numCell, top: 0, zIndex: 3 }}>
                    <Box sx={{ display: 'inline-flex', alignItems: 'center', gap: 0.5 }}>
                      {m.label}
                      {!m.isGenerated && m.hasData && (
                        <Checkbox
                          size="small" checked={m.id != null && ticked.has(m.id)} onChange={() => toggle(m)} disabled={editing}
                          slotProps={{ input: { 'aria-label': `Generate ${m.label}` } }}
                        />
                      )}
                    </Box>
                  </TableCell>
                ))}
              </TableRow>
            </TableHead>
            <TableBody>
              {groupRows('Earnings', earnings, 'Total Earnings', 'totalEarnings')}
              {groupRows('Deductions', deductions, 'Total Deductions', 'totalDeductions')}
              <TableRow>
                <TableCell sx={{ ...labelCell, fontWeight: 700 }} component="th" scope="row">Net pay</TableCell>
                {shown.map((m) => {
                  const t = totalsFor(m);
                  return <TableCell key={m.month} sx={{ ...numCell, fontWeight: 700, color: t && t.net < 0 ? tokens.bad : undefined }}>{t ? rupees(t.net) : '\u2013'}</TableCell>;
                })}
              </TableRow>
              <TableRow>
                <TableCell sx={labelCell} component="th" scope="row">Status</TableCell>
                {shown.map((m) => (
                  <TableCell key={m.month} sx={{ ...numCell, whiteSpace: 'normal', fontSize: 12 }}>
                    {m.isGenerated ? (
                      <Box>
                        {/* only the tile takes space, so it is centred like the text below it; the PDF icon hangs to its right */}
                        <Box sx={{ position: 'relative', display: 'inline-flex', alignItems: 'center', minHeight: 30 }}>
                          {pill('Generated', true)}
                          <Box
                            component="button" type="button"
                            title="Download the PDF (PIN required)" aria-label={`Download payslip PDF ${m.label}`}
                            onClick={() => setDlMonth(m)}
                            sx={{ position: 'absolute', left: 'calc(100% + 8px)', width: 30, height: 30, display: 'grid', placeItems: 'center', p: 0, cursor: 'pointer', borderRadius: '6px', border: `1px solid ${tokens.line}`, bgcolor: '#fff', '&:hover': { bgcolor: tokens.brandSoft }, '& svg': { fontSize: 20 } }}
                          >
                            <PdfIcon />
                          </Box>
                        </Box>
                        <Box sx={{ color: tokens.muted, mt: 0.5 }}>{formatDateTime(m.generatedAt)}<br />{m.generatedBy}</Box>
                        {user?.role === 'Admin' && (
                          <Box><Button size="small" sx={{ whiteSpace: 'nowrap' }} onClick={() => { setUnlock(m); setReason(''); setUnlockError(null); }} aria-label={`Cancel payslip ${m.label}`}>Cancel payslip</Button></Box>
                        )}
                      </Box>
                    ) : m.hasData ? (
                      <Box sx={{ display: 'inline-flex', flexDirection: 'column', alignItems: 'center', gap: 0.75 }}>
                        <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 0.25 }}>
                          {pill(m.isCancelled ? 'Cancelled' : 'Not Generated', false)}
                          {m.isCancelled && <Box sx={{ color: tokens.muted }}>Administrator cancelled this payslip{user?.role === 'Admin' ? '' : '. Only an administrator can edit it'}</Box>}
                        </Box>
                        {monthEditable(m) && (() => {
                          const isEd = m.id != null && editingIds.has(m.id);
                          return (
                            <Box
                              component="button" type="button" disabled={saving}
                              aria-label={isEd ? `Save ${m.label}` : `Edit ${m.label}`}
                              onClick={() => (isEd ? void save(m) : startEdit(m))}
                              sx={{
                                width: 30, height: 30, display: 'grid', placeItems: 'center', p: 0, cursor: 'pointer', borderRadius: '6px',
                                border: `1px solid ${tokens.line}`, bgcolor: '#fff', color: tokens.brand, '&:hover': { bgcolor: tokens.brandSoft },
                                '& svg': { fontSize: 16 },
                              }}
                            >
                              <PIcon name={isEd ? 'save' : 'pen'} />
                            </Box>
                          );
                        })()}
                      </Box>
                    ) : '\u2013'}
                  </TableCell>
                ))}
              </TableRow>
            </TableBody>
          </Table>
        </TableContainer>
        <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1.5 }}>
          <Button variant="outlined" onClick={() => navigate('/wizard/employees')}>Back</Button>
          <Button variant="contained" disabled={!generateEnabled} onClick={() => setPinOpen(true)} sx={{ px: 3 }}>Generate</Button>
        </Box>
        <Typography variant="body2" sx={{ color: tokens.muted }}>Tick the months you want under their name at the top, then press Generate. The pencil in the Status row edits a month and turns into a save icon. Only uploaded months are shown. Every payslip PDF opens with a password: the first {PDF_NAME_LETTERS} letters of the employee's name and the employee code, in capitals (shown after you generate).</Typography>
      </Card>

      <PinDialog
        open={pinOpen}
        monthLabels={tickedMonths.map((m) => m.label)}
        hasSignature={!!user?.hasSignature}
        onSubmit={generate}
        onClose={() => setPinOpen(false)}
      />

      <PinDialog
        open={!!dlMonth}
        mode="download"
        monthLabels={dlMonth ? [dlMonth.label] : []}
        hasSignature
        onSubmit={redownload}
        onClose={() => setDlMonth(null)}
      />

      <Dialog open={!!unlock} onClose={() => !unlockBusy && setUnlock(null)} aria-labelledby="unlock-title">
        <form onSubmit={(e) => { e.preventDefault(); void doUnlock(); }}>
          <DialogTitle id="unlock-title">Cancel payslip {unlock?.label}</DialogTitle>
          <DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
            <DialogContentText>Cancelling reopens this month for generation. Only an administrator can edit a cancelled payslip. The activity log records that the administrator cancelled it, with the reason.</DialogContentText>
            {unlockError && <Alert severity="error" role="alert">{unlockError}</Alert>}
            <TextField label="Reason" value={reason} onChange={(e) => setReason(e.target.value)} multiline minRows={2} autoFocus required />
          </DialogContent>
          <DialogActions sx={{ px: 3, pb: 2 }}>
            <Button onClick={() => setUnlock(null)} disabled={unlockBusy}>Cancel</Button>
            <Button type="submit" variant="contained" disabled={unlockBusy || !reason.trim()}>Cancel payslip</Button>
          </DialogActions>
        </form>
      </Dialog>

      <Dialog open={blocker.state === 'blocked'} aria-labelledby="leave-title">
        <DialogTitle id="leave-title">Unsaved changes</DialogTitle>
        <DialogContent>
          <DialogContentText>You have unsaved edits. Save them or discard them before leaving this page?</DialogContentText>
          {error && <Alert severity="error" sx={{ mt: 2 }}>{error}</Alert>}
        </DialogContent>
        <DialogActions sx={{ px: 3, pb: 2 }}>
          <Button onClick={() => blocker.reset?.()}>Stay</Button>
          <Button color="error" onClick={() => { discardAll(); setTimeout(() => blocker.proceed?.(), 0); }}>Discard</Button>
          <Button variant="contained" onClick={async () => { if (await save()) blocker.proceed?.(); }}>Save</Button>
        </DialogActions>
      </Dialog>

      <Snackbar open={!!toast} autoHideDuration={12000} onClose={() => setToast(null)} message={toast ?? ''} />
    </Box>
  );
}
