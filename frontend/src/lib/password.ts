export interface PasswordCheck {
  ok: boolean;
  problems: string[];
}

/** Rule: at least 8 characters, an upper case letter, a lower case letter and a digit. */
export function checkPassword(pw: string): PasswordCheck {
  const problems: string[] = [];
  if (pw.length < 8) problems.push('at least 8 characters');
  if (!/[A-Z]/.test(pw)) problems.push('an upper case letter');
  if (!/[a-z]/.test(pw)) problems.push('a lower case letter');
  if (!/\d/.test(pw)) problems.push('a digit');
  return { ok: problems.length === 0, problems };
}

export function passwordHelp(pw: string): string {
  const c = checkPassword(pw);
  return c.ok ? '' : `Password needs ${c.problems.join(', ')}.`;
}

export const PASSWORD_RULE = 'At least 8 characters with an upper case letter, a lower case letter and a digit.';

export const isValidPin = (pin: string): boolean => /^\d{4,10}$/.test(pin);
export const isValidEmail = (e: string): boolean => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(e.trim());
