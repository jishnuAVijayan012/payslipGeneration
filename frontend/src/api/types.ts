export type Role = 'Admin' | 'HR' | 'Accountant';

export interface User {
  id: number;
  email: string;
  fullName: string;
  designation: string;
  role: Role;
  isActive: boolean;
  welcomeMailSent?: boolean | null;
  /** True once the user has created a password of their own (list only). */
  passwordCreated?: boolean | null;
  mustChangePassword: boolean;
  hasSignature: boolean;
  employeeCode?: string | null;
  mobile?: string | null;
  dateOfBirth?: string | null;
  city?: string | null;
  department?: string | null;
  dateOfJoining?: string | null;
  username?: string | null;
  permissions?: string[] | null;
}

export interface UserDetails {
  employeeCode?: string;
  mobile?: string;
  dateOfBirth?: string;
  city?: string;
  department?: string;
  dateOfJoining?: string;
  username?: string;
  permissions?: string[];
}

export interface ProfileUpdate {
  fullName: string;
  designation: string;
  mobile: string;
  department: string;
  city: string;
  /** Employee code and email are only read by the server for an Administrator. */
  employeeCode?: string;
  email?: string;
}

export interface Message {
  level: 'Error' | 'Warning' | 'Info';
  text: string;
}

export interface Component {
  code: string;
  label: string;
  side: 'Earning' | 'Deduction';
}

export interface MonthCol {
  month: number;
  year: number;
  label: string;
  id: number | null;
  hasData: boolean;
  rowVersion: number;
  isGenerated: boolean;
  /** An administrator cancelled the generated payslip; only an administrator can edit it until it is generated again. */
  isCancelled?: boolean;
  generatedAt: string | null;
  generatedBy: string | null;
  isEdited: boolean;
  lines: Record<string, number>;
  totalEarnings: number;
  totalDeductions: number;
  net: number;
  /** the name printed on this month's payslip; its PDF password is made from it */
  name?: string;
}

export interface EmployeeRef {
  id: number;
  code: string;
  name: string;
  designation: string;
}

export interface MonthsResponse {
  employee: EmployeeRef;
  year: string;
  components: Component[];
  months: MonthCol[];
}

export interface DashboardResponse {
  user: User;
  data: {
    lastUpload: {
      fileName: string;
      uploadedBy: string;
      uploadedAt: string;
      employeesAdded: number;
      monthsAdded: number;
    } | null;
    employees: number;
    months: number;
  };
}

export interface NewUserRequest extends UserDetails {
  fullName: string;
  email: string;
  role: Role;
  designation: string;
  password?: string;
  active?: boolean;
}

export interface UpdateUserRequest extends UserDetails {
  fullName: string;
  email?: string;
  role: Role;
  designation: string;
}

export interface GeneralSettings {
  companyName: string;
  payslipPrefix: string;
  pinLength: number;
  sessionMinutes: number;
  requirePinDownload: boolean;
  emailPayslip: boolean;
}

export interface SettingsStatus {
  pinSet: boolean;
  pinChangedAt: string | null;
  sealSet: boolean;
}

export interface EmailSettings {
  host: string;
  port: number;
  secure: boolean;
  user: string;
  sender: string;
  hasPassword: boolean;
}

export interface EmailSettingsRequest {
  host: string;
  port: number;
  secure: boolean;
  user: string;
  password?: string;
  sender: string;
}

export interface ImportResult {
  ok: true;
  sheetsRead: { name: string; employees: number }[];
  sheetsSkipped: string[];
  employeesAdded: number;
  monthsAdded: number;
  rowsAlreadyStored: number;
  messages: Message[];
}

export interface ImportFailure {
  ok: false;
  messages: Message[];
}

export interface Paged<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}

export interface ActivityItem {
  id: number;
  at: string;
  user: string;
  action: string;
  employeeCode: string | null;
  employeeName: string | null;
  period: string | null;
  field: string | null;
  oldValue: string | null;
  newValue: string | null;
  details: string | null;
  ip: string | null;
}

export interface SaveMonthsRequest {
  year: string;
  months: { id: number; rowVersion: number; lines: Record<string, number> }[];
}

export interface GenerateRequest {
  employeeId: number;
  salaryMonthIds: number[];
  pin: string;
}
