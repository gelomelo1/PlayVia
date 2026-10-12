import { createBrowserRouter } from 'react-router'
import { RequireAuth } from './components/Common/RequireAuth'
import { Layout } from './pages/Layout'

export const router = createBrowserRouter([
  {
    Component: Layout,
    children: [
      {
        index: true,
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
        path: '/login',
        lazy: () =>
          import('./pages/LoginPage').then((module) => ({
            Component: module.LoginPage,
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
        path: '/support',
        lazy: () =>
          import('./pages/SupportPage').then((module) => ({
            Component: module.SupportPage,
          })),
      },
    ],
  },
])
