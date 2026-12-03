import { Navigate, createBrowserRouter, createMemoryRouter, type RouteObject } from 'react-router-dom';
import { AdminRoute, ProtectedRoute, PublicOnlyRoute } from './auth/guards';

const page = (load: () => Promise<{ default: React.ComponentType }>) => ({ lazy: async () => ({ Component: (await load()).default }) });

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
