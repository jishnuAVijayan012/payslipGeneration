import type { Role } from '../api/types';

/** The role as people read it: Administrator, HR or Accountant. */
export const roleLabel = (role: Role): string => (role === 'Admin' ? 'Administrator' : role);
