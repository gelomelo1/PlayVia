import { Outlet } from 'react-router'
import { Header } from '../components/Layout/Header'

export function Layout() {
  return (
    <div className="app">
      <Header />
      <main>
        <Outlet />
      </main>
    </div>
  )
}
