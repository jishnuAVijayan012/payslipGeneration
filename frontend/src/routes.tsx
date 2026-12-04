import { Navigate, createBrowserRouter, createMemoryRouter, type RouteObject } from 'react-router-dom';
import { AdminRoute, ProtectedRoute, PublicOnlyRoute } from './auth/guards';

/** After a new version is deployed the old page files no longer exist; a tab opened before that still asks for them.
 *  When a page file cannot be loaded, reload once to pick up the new version (the guard stops a reload loop). */
const page = (load: () => Promise<{ default: React.ComponentType }>) => ({
  lazy: async () => {
    try {
      const m = await load();
      sessionStorage.removeItem('payslip.reloaded');
      return { Component: m.default };
    } catch (e) {
      if (!sessionStorage.getItem('payslip.reloaded')) { sessionStorage.setItem('payslip.reloaded', '1'); window.location.reload(); return new Promise<never>(() => {}); }
      throw e;
    }
  },
});

export const routes: RouteObject[] = [
  {
    element: <PublicOnlyRoute />,
    children: [
      { path: '/login', ...page(() => import('./pages/LoginPage')) },
      { path: '/forgot', ...page(() => import('./pages/ForgotPage')) },
      { path: '/set-password', ...page(() => import('./pages/SetPasswordPage')) },
    ],
  },
  {
    element: <ProtectedRoute />,
    children: [
      { path: '/change-password', ...page(() => import('./pages/ChangePasswordPage')) },
      { path: '/dashboard', ...page(() => import('./pages/DashboardPage')) },
      { path: '/profile', ...page(() => import('./pages/ProfilePage')) },
      {
        path: '/wizard',
        ...page(() => import('./pages/wizard/WizardLayout')),
        children: [
          { index: true, element: <Navigate to="upload" replace /> },
          { path: 'upload', ...page(() => import('./pages/wizard/UploadStep')) },
          { path: 'employees', ...page(() => import('./pages/wizard/SelectEmployeeStep')) },
          { path: 'details/:employeeId', ...page(() => import('./pages/wizard/DetailsStep')) },
        ],
      },
      {
        element: <AdminRoute />,
        children: [
          { path: '/users', ...page(() => import('./pages/UsersPage')) },
          { path: '/users/new', ...page(() => import('./pages/UserFormPage')) },
          { path: '/users/:id/edit', ...page(() => import('./pages/UserFormPage')) },
          { path: '/settings', ...page(() => import('./pages/SettingsPage')) },
          { path: '/activity-log', ...page(() => import('./pages/ActivityLogPage')) },
        ],
      },
    ],
  },
  { path: '*', element: <Navigate to="/dashboard" replace /> },
];

export const createRouter = () => createBrowserRouter(routes);
export const createTestRouter = (initial: string[]) => createMemoryRouter(routes, { initialEntries: initial });
