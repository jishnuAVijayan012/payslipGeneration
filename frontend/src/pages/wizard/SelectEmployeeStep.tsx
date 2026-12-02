import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Alert, Autocomplete, Box, Button, Card, MenuItem, TextField } from '@mui/material';
import { employees as api, years as yearsApi } from '../../api';
import type { EmployeeRef } from '../../api/types';
import { GeneratorLine, errorText } from '../../components/common';
import { useWizard } from './WizardContext';

/** One searchable box, as in the prototype: type the first letters of a name or code and pick from the list. */
export default function SelectEmployeeStep() {
  const navigate = useNavigate();
  const { year, setYear, employee, setEmployee } = useWizard();
  const [years, setYears] = useState<string[]>([]);
  const [options, setOptions] = useState<EmployeeRef[]>([]);
  const [input, setInput] = useState(employee ? employee.name : '');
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
    const typed = employee && input === employee.name ? '' : input.trim();
    const t = setTimeout(() => {
      setLoading(true);
      setError(null);
      api.list(year, 1, typed)
        .then((r) => setOptions(r.items))
        .catch((e) => setError(errorText(e)))
        .finally(() => setLoading(false));
    }, 200);
    return () => clearTimeout(t);
  }, [year, input, employee]);

  return (
    <Card sx={{ p: 3, display: 'flex', flexDirection: 'column', gap: 2.25 }}>
      <GeneratorLine />
      {error && <Alert severity="error" role="alert">{error}</Alert>}
      {years.length === 0 && !error && !hideNoData && <Alert severity="info" onClose={() => setHideNoData(true)}>No data loaded yet. Go back and upload a workbook.</Alert>}
      <Box sx={{ display: 'flex', gap: 2, flexWrap: 'wrap', alignItems: 'flex-start' }}>
        {years.length > 1 && <TextField
          select label="Financial year" value={years.includes(year) ? year : ''} sx={{ maxWidth: 200 }}
          onChange={(e) => { setYear(e.target.value); setEmployee(null); setInput(''); }}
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
          getOptionLabel={(o) => o.name}
          isOptionEqualToValue={(a, b) => a.id === b.id}
          noOptionsText="No employee found"
          onInputChange={(_, v, reason) => { if (reason !== 'reset') { setInput(v); if (employee) setEmployee(null); } }}
          onChange={(_, v) => { setEmployee(v); setInput(v ? v.name : ''); }}
          renderOption={(props, o) => {
            const { key, ...rest } = props as typeof props & { key: string };
            return <li key={key} {...rest}>{o.name} · {o.code}</li>;
          }}
          renderInput={(p) => <TextField {...p} label="Employee" placeholder="Type a name or code" />}
        />
      </Box>
      <Box sx={{ display: 'flex', gap: 1.5, justifyContent: 'space-between' }}>
        <Button variant="outlined" onClick={() => navigate('/wizard/upload')}>Back</Button>
        <Button variant="contained" disabled={!employee} onClick={() => employee && navigate(`/wizard/details/${employee.id}`)}>Next: view details</Button>
      </Box>
    </Card>
  );
}
