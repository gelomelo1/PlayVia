import { createBrowserRouter, redirect } from 'react-router'
import { RequireAuth } from './components/Common/RequireAuth'
import { Layout } from './pages/Layout'

export const router = createBrowserRouter([
  {
    Component: Layout,
    children: [
      {
        index: true,
        loader: () => redirect('/games'),
      },
      {
        path: '/games',
        lazy: () =>
          import('./pages/GamesPage').then((module) => ({
            Component: module.GamesPage,
          })),
      },
      {
        path: '/my-servers',
        lazy: () =>
          import('./pages/MyServersPage').then((module) => {
            const MyServersPage = module.MyServersPage
            return {
              Component: () => (
                <RequireAuth>
                  <MyServersPage />
                </RequireAuth>
              ),
            }
          }),
      },
      {
        path: '/myservers/:serverId',
        loader: ({ params }) =>
          redirect(`/my-servers/${params.serverId ?? ''}`),
      },
      {
        path: '/my-servers/:serverId',
        lazy: () =>
          import('./pages/MyServersDetailsPage').then((module) => {
            const MyServersDetailsPage = module.MyServersDetailsPage
            return {
              Component: () => (
                <RequireAuth>
                  <MyServersDetailsPage />
                </RequireAuth>
              ),
            }
          }),
      },
      {
        path: '/create',
        lazy: async () => {
          const module = await import('./pages/CreateServerPage')
          return {
            Component: () => (
              <RequireAuth>
                <module.CreateServerPage />
              </RequireAuth>
            ),
          }
        },
      },
      {
        path: '/games/:gameId',
        lazy: () =>
          import('./pages/GameDetailsPage').then((module) => ({
            Component: module.GameDetailsPage,
          })),
      },
      {
        path: '/games/:gameId/create',
        lazy: async () => {
          const module = await import('./pages/CreateServerWithGamePage')
          return {
            Component: () => (
              <RequireAuth>
                <module.CreateServerWithGamePage />
              </RequireAuth>
            ),
          }
        },
      },
      {
        path: '/games/:gameId/server-definitions/:serverDefinitionId',
        lazy: () =>
          import('./pages/ServerDefinitionDetailsPage').then((module) => ({
            Component: module.ServerDefinitionDetailsPage,
          })),
      },
      {
        path: '/games/:gameId/server-definitions/:serverDefinitionId/create',
        lazy: async () => {
          const module =
            await import('./pages/CreateServerWithServerDefinitionPage')
          return {
            Component: () => (
              <RequireAuth>
                <module.CreateServerWithServerDefinitionPage />
              </RequireAuth>
            ),
          }
        },
      },
      {
        path: '/games/:gameId/server-definitions/:serverDefinitionId/create/:versionId',
        lazy: async () => {
          const module = await import('./pages/CreateServerWithVersionPage')
          return {
            Component: () => (
              <RequireAuth>
                <module.CreateServerWithVersionPage />
              </RequireAuth>
            ),
          }
        },
      },
      {
        path: '/login',
        lazy: () =>
          import('./pages/LoginPage').then((module) => ({
            Component: module.LoginPage,
          })),
      },
      {
        path: '/forgot-password',
        lazy: () =>
          import('./pages/ForgotPasswordPage').then((module) => ({
            Component: module.ForgotPasswordPage,
          })),
      },
      {
        path: '/reset-password',
        lazy: () =>
          import('./pages/ResetPasswordPage').then((module) => ({
            Component: module.ResetPasswordPage,
          })),
      },
      {
        path: '/register',
        lazy: () =>
          import('./pages/RegisterPage').then((module) => ({
            Component: module.RegisterPage,
          })),
      },
      {
        path: '/registration-sent',
        lazy: () =>
          import('./pages/RegistrationSentPage').then((module) => ({
            Component: module.RegistrationSentPage,
          })),
      },
      {
        path: '/complete-registration',
        lazy: () =>
          import('./pages/CompleteRegistrationPage').then((module) => ({
            Component: module.CompleteRegistrationPage,
          })),
      },
      {
        path: '/support',
        lazy: () =>
          import('./pages/SupportPage').then((module) => ({
            Component: module.SupportPage,
          })),
      },
    ],
  },
])
