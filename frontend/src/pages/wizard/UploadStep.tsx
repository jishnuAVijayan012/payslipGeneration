import { useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Alert, Box, Button, Card, Table, TableBody, TableCell, TableHead, TableRow, Typography } from '@mui/material';
import { importWorkbook } from '../../api';
import type { ImportFailure, ImportResult, Message } from '../../api/types';
import UploadFileIcon from '@mui/icons-material/UploadFileOutlined';
import { GeneratorLine, errorText } from '../../components/common';
import { tokens } from '../../theme';
import { useWizard } from './WizardContext';

const MAX_BYTES = 5 * 1024 * 1024;

/** VAL-10, browser side. */
export function checkWorkbookFile(file: File): string | null {
  if (!/\.xlsx$/i.test(file.name)) return 'Select a valid .xlsx workbook of at most 5 MB.';
  if (file.size > MAX_BYTES) return 'Select a valid .xlsx workbook of at most 5 MB.';
  return null;
}

const CHIP = {
  Error: { label: 'Error', bg: '#FDECEC', fg: '#B42318' },
  Warning: { label: 'Skipped', bg: '#FFF4DD', fg: '#8A5A00' },
  Info: { label: 'Info', bg: '#E8F1FB', fg: '#175CD3' },
} as const;

/** Prototype layout: TYPE, ROW, EMPLOYEE, DETAIL (row and employee are read from the message text). */
function ResultTable({ messages }: { messages: Message[] }) {
  if (messages.length === 0) return null;
  return (
    <Table size="small" aria-label="Messages">
      <TableHead><TableRow><TableCell>Type</TableCell><TableCell>Row</TableCell><TableCell>Employee</TableCell><TableCell>Detail</TableCell></TableRow></TableHead>
      <TableBody>
        {messages.map((m, i) => {
          const row = /rows?\s+(\d+)/i.exec(m.text)?.[1] ?? '';
          const emp = /\(([A-Za-z0-9._-]+),/.exec(m.text)?.[1] ?? /code\s+([A-Za-z0-9._-]+)/i.exec(m.text)?.[1] ?? /:\s*([A-Za-z]{1,6}-?\d+)\s+is stored/.exec(m.text)?.[1] ?? '';
          const c = /already exist/i.test(m.text) ? CHIP.Warning : m.level === 'Warning' ? { ...CHIP.Warning, label: 'Warning' } : CHIP[m.level];
          return (
            <TableRow key={i}>
              <TableCell><Box component="span" sx={{ px: 1.25, py: 0.4, borderRadius: 99, fontSize: 12.5, fontWeight: 600, bgcolor: c.bg, color: c.fg }}>{c.label}</Box></TableCell>
              <TableCell>{row}</TableCell>
              <TableCell>{emp}</TableCell>
              <TableCell>{m.text}</TableCell>
            </TableRow>
          );
        })}
      </TableBody>
    </Table>
  );
}

function Tiles({ items }: { items: readonly (readonly [string, number])[] }) {
  return (
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr 1fr', md: 'repeat(4,1fr)' }, gap: 1.5 }}>
      {items.map(([l, n]) => (
        <Box key={l} sx={{ border: `1px solid ${tokens.line}`, borderRadius: '10px', px: 2, py: 1.5 }}>
          <Typography variant="caption" sx={{ color: tokens.muted }}>{l}</Typography>
          <Typography sx={{ fontSize: 24, fontWeight: 700 }}>{n}</Typography>
        </Box>
      ))}
    </Box>
  );
}

export default function UploadStep() {
  const navigate = useNavigate();
  const { setUploadDone } = useWizard();
  const ref = useRef<HTMLInputElement>(null);
  const [file, setFile] = useState<File | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<ImportResult | ImportFailure | null>(null);

  const choose = (f: File | undefined) => {
    setResult(null);
    if (!f) { setFile(null); return; }
    const problem = checkWorkbookFile(f);
    setError(problem);
    setFile(problem ? null : f);
    if (problem && ref.current) ref.current.value = '';
  };

  const upload = async () => {
    if (!file) return;
    setBusy(true); setError(null); setResult(null);
    try {
      const r = await importWorkbook(file);
      setResult(r);
      if (r.ok) setUploadDone(true);
    } catch (e) { setError(errorText(e)); } finally { setBusy(false); }
  };

  return (
    <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2.5 }}>
      <GeneratorLine />
      <Box
        component="label" htmlFor="wb-file"
        sx={{ border: `2px dashed ${tokens.line}`, borderRadius: '16px', py: 5, px: 2, textAlign: 'center', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 1.25, color: tokens.muted, cursor: 'pointer', '&:hover': { borderColor: tokens.brand } }}
      >
        <UploadFileIcon sx={{ fontSize: 48, color: tokens.brand }} />
        <Typography aria-live="polite" sx={{ fontWeight: 600, color: tokens.ink }}>{file ? file.name : 'Choose a salary data file'}</Typography>
        <span>.xlsx, one sheet per month</span>
        <input ref={ref} id="wb-file" type="file" hidden accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
          onChange={(e) => choose(e.target.files?.[0])} aria-label="Workbook file" />
      </Box>
      <Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>
        <Button variant="contained" disabled={!file || busy} onClick={() => void upload()}>{busy ? 'Uploading…' : 'Upload'}</Button>
      </Box>
      <Typography variant="body2" sx={{ color: tokens.muted }}>Only .xlsx, up to 5 MB, 12 sheets, 1000 employees a sheet. An upload only adds new rows; stored data is never changed.</Typography>
      {error && <Alert severity="error" role="alert">{error}</Alert>}

      {result && result.ok && (
        <Box component="section" aria-label="Upload result" sx={{ display: 'flex', flexDirection: 'column', gap: 1.5 }}>
          <Typography variant="h3">Upload result</Typography>
          <Tiles items={[['Rows in file', result.monthsAdded + result.rowsAlreadyStored], ['New rows to add', result.monthsAdded], ['Already existing (skipped)', result.rowsAlreadyStored], ['Errors', result.messages.filter((m) => m.level === 'Error').length]]} />
          <Typography variant="body2" sx={{ color: tokens.muted }}>
            Sheets read: {result.sheetsRead.length ? result.sheetsRead.map((s) => `${s.name} (${s.employees} employees)`).join(', ') : 'none'}. Sheets skipped: {result.sheetsSkipped.length ? result.sheetsSkipped.join(', ') : 'none'}.
            Existing rows are skipped and never overwritten.
          </Typography>
          <ResultTable messages={result.messages} />
          <Box sx={{ display: 'flex', justifyContent: 'flex-end' }}><Button variant="contained" onClick={() => navigate('/wizard/employees')}>Next: select employee</Button></Box>
        </Box>
      )}

      {result && !result.ok && (
        <Box component="section" aria-label="Upload errors" sx={{ display: 'flex', flexDirection: 'column', gap: 1.5 }}>
          <Alert severity="error">The file was not imported. Nothing was stored. Fix the problems below and upload again.</Alert>
          <Tiles items={[['Rows in file', 0], ['New rows to add', 0], ['Already existing (skipped)', 0], ['Errors', result.messages.filter((m) => m.level === 'Error').length]]} />
          <ResultTable messages={result.messages} />
        </Box>
      )}
    </Card>
  );
}
