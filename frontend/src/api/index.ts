import { download, rawRequest, refreshCsrf, request, ApiError } from './client';
import type { GeneralSettings,
  ActivityItem, DashboardResponse, EmailSettings, EmailSettingsRequest, EmployeeRef, GenerateRequest,
  ImportFailure, ImportResult, MonthsResponse, NewUserRequest, Paged, SaveMonthsRequest, SettingsStatus,
  ProfileUpdate, UpdateUserRequest, User,
} from './types';

export { ApiError, refreshCsrf, rawRequest };

export const auth = {
  me: () => request<User>('/auth/me', { quiet401: true }),
  /** keeps the session alive while the user is active; an expired session is handled like any other request */
  keepAlive: () => request<User>('/auth/me'),
  login: async (email: string, password: string) => {
    const u = await request<User>('/auth/login', { json: { email, password } });
    await refreshCsrf();
    return u;
  },
  logout: async () => {
    try {
      await request<void>('/auth/logout', { method: 'POST' });
    } finally {
      await refreshCsrf().catch(() => undefined);
    }
  },
  changePassword: (current: string, next: string) =>
    request<void>('/auth/change-password', { json: { current, new: next } }),
  forgot: (email: string) => request<{ message: string }>('/auth/forgot', { json: { email } }),
  verifyOtp: (email: string, otp: string) =>
    request<{ resetToken: string }>('/auth/verify-otp', { json: { email, otp } }),
  reset: (email: string, resetToken: string, password: string) =>
    request<void>('/auth/reset', { json: { email, resetToken, password } }),
};

export const profile = {
  get: () => request<User>('/profile'),
  uploadSignature: (file: File) => {
    const form = new FormData();
    form.append('file', file);
    return request<User>('/profile/signature', { form });
  },
  update: (b: ProfileUpdate) => request<User>('/profile', { method: 'PUT', json: b }),
  signatureUrl: (bust: number) => `/api/profile/signature?t=${bust}`,
};

export const dashboard = { get: () => request<DashboardResponse>('/dashboard') };

export const users = {
  list: () => request<User[]>('/users'),
  create: (b: NewUserRequest) => request<User>('/users', { json: b }),
  update: (id: number, b: UpdateUserRequest) => request<User>(`/users/${id}`, { method: 'PUT', json: b }),
  remove: (id: number) => request<void>(`/users/${id}`, { method: 'DELETE' }),
  setActive: (id: number, active: boolean) => request<User>(`/users/${id}/active`, { json: { active } }),
  resendWelcome: (id: number) => request<{ sent: boolean; reason?: string | null }>(`/users/${id}/welcome-email`, { method: 'POST' }),
  resetPassword: (id: number) => request<{ password: string }>(`/users/${id}/reset-password`, { method: 'POST' }),
};

export const settings = {
  status: () => request<SettingsStatus>('/settings/status'),
  revealPin: () => request<{ pin: string | null }>('/settings/pin'),
  setPin: (pin: string, confirm: string) => request<void>('/settings/pin', { method: 'PUT', json: { pin, confirm } }),
  pinLength: () => request<{ pinLength: number; sealSet?: boolean; signatureSet?: boolean }>('/settings/pin-length'),
  getGeneral: () => request<GeneralSettings>('/settings/general'),
  setGeneral: (b: GeneralSettings) => request<void>('/settings/general', { method: 'PUT', json: b }),
  getEmail: () => request<EmailSettings>('/settings/email'),
  setEmail: (b: EmailSettingsRequest) => request<void>('/settings/email', { method: 'PUT', json: b }),
  testEmail: (to: string) => request<{ message: string }>('/settings/email/test', { json: { to } }),
  uploadSeal: (file: File) => {
    const form = new FormData();
    form.append('file', file);
    return request<void>('/settings/seal', { form });
  },
  removeSeal: () => request<void>('/settings/seal', { method: 'DELETE' }),
  sealUrl: (bust: number) => `/api/settings/seal?t=${bust}`,
};

export async function importWorkbook(file: File): Promise<ImportResult | ImportFailure> {
  const form = new FormData();
  form.append('file', file);
  try {
    return await request<ImportResult>('/import', { form });
  } catch (e) {
    if (e instanceof ApiError && e.status === 422) {
      return { ok: false, messages: e.messages ?? [{ level: 'Error', text: e.message }] };
    }
    throw e;
  }
}

export const years = { list: () => request<string[]>('/years') };

export const employees = {
  list: (year: string, page: number, search = '') =>
    request<Paged<EmployeeRef>>(`/employees?year=${encodeURIComponent(year)}&page=${page}${search ? `&search=${encodeURIComponent(search)}` : ''}`),
  months: (id: number, year: string) =>
    request<MonthsResponse>(`/employees/${id}/months?year=${encodeURIComponent(year)}`),
  saveMonths: (id: number, b: SaveMonthsRequest) =>
    request<MonthsResponse>(`/employees/${id}/months`, { method: 'PUT', json: b }),
};

export const payslips = {
  generate: (b: GenerateRequest) => download('/payslips/generate', { json: b }, 'payslip'),
  /** Download an already generated payslip again (PIN required). */
  redownload: (b: GenerateRequest) => download('/payslips/download', { json: b }, 'payslip'),
  cancel: (salaryMonthId: number, reason: string) =>
    request<void>(`/payslips/${salaryMonthId}/cancel`, { json: { reason } }),
};

export const activity = {
  list: (q: { user?: string; action?: string; employee?: string; from?: string; to?: string; page: number; pageSize?: number }) => {
    const p = new URLSearchParams();
    p.set('user', q.user ?? '');
    p.set('action', q.action ?? '');
    p.set('employee', q.employee ?? '');
    p.set('from', q.from ?? '');
    p.set('to', q.to ?? '');
    p.set('page', String(q.page));
    p.set('pageSize', String(q.pageSize ?? 20));
    return request<Paged<ActivityItem>>(`/activity-log?${p.toString()}`);
  },
  actions: () => request<string[]>('/activity-log/actions'),
};
