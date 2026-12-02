import type { Message } from './types';

export class ApiError extends Error {
  status: number;
  code?: string;
  messages?: Message[];
  constructor(status: number, message: string, code?: string, messages?: Message[]) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
    this.messages = messages;
  }
}

let csrfToken: string | null = null;
let csrfPromise: Promise<string> | null = null;
let sessionExpiredHandler: ((message: string) => void) | null = null;

export function onSessionExpired(handler: ((message: string) => void) | null) {
  sessionExpiredHandler = handler;
}

export async function refreshCsrf(): Promise<string> {
  const p = (async () => {
    const res = await fetch('/api/auth/csrf', { credentials: 'same-origin' });
    if (!res.ok) throw new ApiError(res.status, 'Could not start a secure session.');
    const body = (await res.json()) as { token: string };
    csrfToken = body.token;
    return body.token;
  })();
  csrfPromise = p;
  try {
    return await p;
  } finally {
    if (csrfPromise === p) csrfPromise = null;
  }
}

async function getCsrf(): Promise<string> {
  if (csrfToken) return csrfToken;
  if (csrfPromise) return csrfPromise;
  return refreshCsrf();
}

async function parseError(res: Response): Promise<ApiError> {
  let message = `Request failed (${res.status}).`;
  let code: string | undefined;
  let messages: Message[] | undefined;
  try {
    const body = await res.json();
    if (body && typeof body.error === 'string') message = body.error;
    if (body && typeof body.code === 'string') code = body.code;
    if (body && Array.isArray(body.messages)) messages = body.messages;
  } catch {
    /* no JSON body */
  }
  return new ApiError(res.status, message, code, messages);
}

export interface RequestOptions {
  method?: string;
  json?: unknown;
  form?: FormData;
  /** do not trigger the global session-expired handling (e.g. /auth/me at start) */
  quiet401?: boolean;
}

export async function rawRequest(path: string, opts: RequestOptions = {}): Promise<Response> {
  const method = opts.method ?? (opts.json !== undefined || opts.form ? 'POST' : 'GET');
  const headers: Record<string, string> = {};
  let body: BodyInit | undefined;
  if (opts.json !== undefined) {
    headers['Content-Type'] = 'application/json';
    body = JSON.stringify(opts.json);
  } else if (opts.form) {
    body = opts.form;
  }
  if (method !== 'GET') headers['X-XSRF-TOKEN'] = await getCsrf();
  const res = await fetch('/api' + path, { method, headers, body, credentials: 'same-origin' });
  if (!res.ok) {
    const err = await parseError(res);
    if (res.status === 401 && err.code === 'session' && !opts.quiet401) {
      sessionExpiredHandler?.(err.message);
    }
    throw err;
  }
  return res;
}

export async function request<T>(path: string, opts: RequestOptions = {}): Promise<T> {
  const res = await rawRequest(path, opts);
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export function filenameFromDisposition(header: string | null, fallback: string): string {
  if (!header) return fallback;
  const star = /filename\*\s*=\s*UTF-8''([^;]+)/i.exec(header);
  if (star) {
    try {
      return decodeURIComponent(star[1].trim());
    } catch {
      /* fall through */
    }
  }
  const plain = /filename\s*=\s*"?([^";]+)"?/i.exec(header);
  return plain ? plain[1].trim() : fallback;
}

/** fetch -> blob -> anchor download; returns the file name used. */
export async function download(path: string, opts: RequestOptions, fallbackName: string): Promise<string> {
  const res = await rawRequest(path, opts);
  const blob = await res.blob();
  const name = filenameFromDisposition(res.headers.get('Content-Disposition'), fallbackName);
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10000);
  return name;
}
