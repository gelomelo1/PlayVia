import { createBrowserRouter } from 'react-router'
import { Layout } from './pages/Layout'

export const router = createBrowserRouter([
  {
    Component: Layout,
    children: [
      {
        index: true,
        lazy: () =>
          import('./pages/GamesPage').then((module) => ({
            Component: module.GamesPage,
          })),
      },
      {
        path: '/my-servers',
        lazy: () =>
          import('./pages/MyServersPage').then((module) => ({
            Component: module.MyServersPage,
          })),
      },
    ],
  },
])
