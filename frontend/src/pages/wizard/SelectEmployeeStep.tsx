import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Alert, Autocomplete, Box, Button, Card, MenuItem, TextField } from '@mui/material';
import { employees as api, years as yearsApi } from '../../api';
import type { EmployeeRef } from '../../api/types';
import { GeneratorLine, errorText } from '../../components/common';
import { useWizard } from './WizardContext';

/** Shown both in the drop-down list and in the field once picked, so the two can't drift apart. */
const employeeLabel = (o: EmployeeRef) => `${o.name} · ${o.code}`;

/** One searchable box, as in the prototype: type the first letters of a name or code and pick from the list. */
export default function SelectEmployeeStep() {
  const navigate = useNavigate();
  const { year, setYear, employee, setEmployee } = useWizard();
  const [years, setYears] = useState<string[]>([]);
  const [options, setOptions] = useState<EmployeeRef[]>([]);
  const [input, setInput] = useState(employee ? employeeLabel(employee) : '');
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [hideNoData, setHideNoData] = useState(false);

  useEffect(() => {
    yearsApi.list().then((ys) => {
      setYears(ys);
      if (!year || !ys.includes(year)) setYear(ys[0] ?? '');
    }).catch((e) => setError(errorText(e)));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    if (!year) return;
    // an edited selection still carries "· code", which the server can't match: search on the name part
    const typed = employee && input === employeeLabel(employee) ? '' : input.split('·')[0].trim();
    let stale = false;   // a newer search has started: drop what this one still brings back
    const t = setTimeout(async () => {
      setLoading(true);
      setError(null);
      try {
        // the server answers one page at a time, so ask until everyone matching is in the list
        const items: EmployeeRef[] = [];
        for (let page = 1; !stale; page++) {
          const r = await api.list(year, page, typed);
          items.push(...r.items);
          if (r.items.length === 0 || items.length >= r.total) break;
        }
        if (!stale) setOptions(items);
      } catch (e) {
        if (!stale) setError(errorText(e));
      } finally {
        if (!stale) setLoading(false);
      }
    }, 200);
    return () => { stale = true; clearTimeout(t); };
  }, [year, input, employee]);

  return (
    <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2.25 }}>
      <GeneratorLine />
      {error && <Alert severity="error" role="alert">{error}</Alert>}
      {years.length === 0 && !error && !hideNoData && <Alert severity="info" onClose={() => setHideNoData(true)}>No data loaded yet. Go back and upload a workbook.</Alert>}
      <Box sx={{ display: 'flex', gap: 2, flexWrap: 'wrap', alignItems: 'flex-start' }}>
        {years.length > 0 && <TextField
          select label="Financial year" value={years.includes(year) ? year : ''} sx={{ maxWidth: 200 }}
          onChange={(e) => { setYear(e.target.value); setEmployee(null); setInput(''); setOptions([]); }}   // last year's list must not stay pickable while the new one loads
        >
          {years.map((y) => <MenuItem key={y} value={y}>{y}</MenuItem>)}
        </TextField>}
        <Autocomplete
          sx={{ flex: 1, minWidth: 280, maxWidth: 420, '& input::placeholder': { opacity: 1 } }}
          forcePopupIcon={false}
          openOnFocus
          options={options}
          loading={loading}
          value={employee}
          inputValue={input}
          filterOptions={(x) => x}
          getOptionLabel={employeeLabel}
          isOptionEqualToValue={(a, b) => a.id === b.id}
          noOptionsText="No employee found"
          onInputChange={(_, v, reason) => { if (reason !== 'reset') { setInput(v); if (employee) setEmployee(null); } }}
          onChange={(_, v) => { setEmployee(v); setInput(v ? employeeLabel(v) : ''); }}
          renderOption={(props, o) => {
            const { key, ...rest } = props as typeof props & { key: string };
            return <li key={key} {...rest}>{employeeLabel(o)}</li>;
          }}
          // multiline so a long name wraps instead of pushing the code out of sight; Enter must not add a line break, which would drop the selection
          renderInput={(p) => <TextField {...p} label="Employee" placeholder="Type a name or code" multiline onKeyDown={(e) => { if (e.key === 'Enter') e.preventDefault(); }} />}
        />
      </Box>
      <Box sx={{ display: 'flex', gap: 1.5, justifyContent: 'space-between' }}>
        <Button variant="outlined" onClick={() => navigate('/wizard/upload')}>Back</Button>
        <Button variant="contained" disabled={!employee} onClick={() => employee && navigate(`/wizard/details/${employee.id}`)}>Next: view details</Button>
      </Box>
    </Card>
  );
}
