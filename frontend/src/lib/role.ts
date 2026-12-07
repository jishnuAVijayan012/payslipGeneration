import type { Role } from '../api/types';

/**
 * Review of 5 December 2026: HR and Accountant have identical access, so the role is not chosen or shown
 * for them for now. Set to true to bring the Role field in Users back (nothing else needs to change).
 */
export const ROLES_ENABLED = false;

/** The role as people read it: Administrator, HR or Accountant. */
export const roleLabel = (role: Role): string => (role === 'Admin' ? 'Administrator' : role);
