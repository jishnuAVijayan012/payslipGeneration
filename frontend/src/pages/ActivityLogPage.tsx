import { useCallback, useEffect, useState } from 'react';
import {
  Alert, Box, Button, Card, MenuItem, Pagination, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography,
} from '@mui/material';
import { activity, users as usersApi } from '../api';
import type { ActivityItem, User } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { PageHeader, errorText } from '../components/common';
import { tokens } from '../theme';

interface Filters { from: string; to: string; user: string }
const NONE: Filters = { from: '', to: '', user: '' };
const SIZES = [10, 20, 30, 50];

/** 2026-11-28 09:42, as in the prototype. */
function stamp(iso: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}`;
}

/** A sentence a person can read, e.g. "Edited: Anita Rao's OCT2026 entry, Basic salary". */
function describe(r: ActivityItem): string {
  if (r.employeeName && r.period) return `${r.action}: ${r.employeeName}'s ${r.period} entry${r.field ? `, ${r.field}` : ''}`;
  if (r.employeeName) return `${r.action}: ${r.employeeName}${r.field ? `, ${r.field}` : ''}`;
  return r.details ? `${r.action}: ${r.details}` : r.action;
}

export default function ActivityLogPage() {
  const [filters, setFilters] = useState<Filters>(NONE);
  const [applied, setApplied] = useState<Filters>(NONE);
  const [page, setPage] = useState(1);
  const [rows, setRows] = useState<ActivityItem[]>([]);
  const [total, setTotal] = useState(0);
  const [pageSize, setPageSize] = useState(20);
  const [people, setPeople] = useState<User[]>([]);
  const { user: me } = useAuth();
  useEffect(() => { usersApi.list().then(setPeople).catch(() => undefined); }, []);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const load = useCallback(() => {
    setLoading(true);
    setError(null);
    activity.list({ action: '', employee: '', ...applied, page, pageSize })
      .then((r) => { setRows(r.items); setTotal(r.total); })
      .catch((e) => setError(errorText(e)))
      .finally(() => setLoading(false));
  }, [applied, page, pageSize]);
  useEffect(load, [load]);

  const dateBad = !!filters.from && !!filters.to && filters.from > filters.to;
  const pages = Math.max(1, Math.ceil(total / pageSize));
  const set = (k: keyof Filters) => (e: { target: { value: string } }) => setFilters({ ...filters, [k]: e.target.value });
  const dash = (v: string | null | undefined) => (v ? v : '\u2014');

  return (
    <>
      <PageHeader title="Activity Log" subtitle="Filter by date range and user." />
      <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 1 }}>
        <Box component="form" onSubmit={(e) => { e.preventDefault(); if (!dateBad) { setPage(1); setApplied(filters); } }}
          sx={{ display: 'flex', gap: 1.5, alignItems: 'flex-end', flexWrap: 'wrap' }}>
          <TextField label="From" type="date" value={filters.from} onChange={set('from')} sx={{ width: 170 }} />
          <TextField label="To" type="date" value={filters.to} onChange={set('to')} error={dateBad} sx={{ width: 170 }} />
          <TextField select label="User" value={filters.user} onChange={set('user')} sx={{ width: 220 }}>
            <MenuItem value="">All users</MenuItem>
            {me && <MenuItem value={String(me.id)}>{me.fullName} (you)</MenuItem>}
            {people.map((p) => <MenuItem key={p.id} value={String(p.id)}>{p.fullName}</MenuItem>)}
          </TextField>
          <Button type="submit" variant="contained" disabled={dateBad} sx={{ height: 44, px: 3 }}>Apply</Button>
          <Button variant="outlined" onClick={() => { setFilters(NONE); setApplied(NONE); setPage(1); }} sx={{ height: 44, px: 3 }}>Clear</Button>
        </Box>
        {dateBad && <Typography sx={{ color: tokens.bad, fontSize: 13 }}>"To" is before "From".</Typography>}
        {error && <Alert severity="error" role="alert">{error}</Alert>}
        <Box sx={{ overflowX: 'auto', opacity: loading ? 0.6 : 1 }}>
          <Table aria-label="Activity log">
            <TableHead>
              <TableRow>
                {['Date and time', 'User', 'Action', 'Previous', 'Current'].map((h) => <TableCell key={h}>{h}</TableCell>)}
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((r) => (
                <TableRow key={r.id} hover>
                  <TableCell>{stamp(r.at)}</TableCell>
                  <TableCell>{r.user}</TableCell>
                  <TableCell sx={{ whiteSpace: 'normal', minWidth: 260 }}>{describe(r)}</TableCell>
                  <TableCell>{dash(r.oldValue)}</TableCell>
                  <TableCell>{dash(r.newValue)}</TableCell>
                </TableRow>
              ))}
              {rows.length === 0 && !loading && <TableRow><TableCell colSpan={5}>No entries.</TableCell></TableRow>}
            </TableBody>
          </Table>
        </Box>
      </Card>
      <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}>
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 2 }}>
          <Typography sx={{ color: tokens.muted }}>Page {page} of {pages} ({total} entries)</Typography>
          <TextField select size="small" label="Rows per page" value={pageSize} onChange={(e) => { setPage(1); setPageSize(Number(e.target.value)); }} sx={{ width: 140 }}>
            {SIZES.map((n) => <MenuItem key={n} value={n}>{n}</MenuItem>)}
          </TextField>
        </Box>
        <Pagination count={pages} page={page} onChange={(_, p) => setPage(p)} color="primary" />
      </Box>
    </>
  );
}
