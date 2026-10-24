import { Outlet } from 'react-router'
import { Header } from '../components/Layout/Header'
import { CreateServerWizardProvider } from '../contexts/create-server-wizard-context'

export function Layout() {
  return (
    <div className="app">
      <Header />
      <main>
        <CreateServerWizardProvider>
          <Outlet />
        </CreateServerWizardProvider>
      </main>
    </div>
  )
}
