import { useEffect, useState } from 'react'
import './App.css'

type ApiHealth = { status: string; service: string }
type Connection =
  | { state: 'checking' }
  | { state: 'ready'; health: ApiHealth }
  | { state: 'error'; message: string }

function App() {
  const [connection, setConnection] = useState<Connection>({
    state: 'checking',
  })

  useEffect(() => {
    const controller = new AbortController()

    async function checkApi() {
      try {
        const response = await fetch('/api/health', {
          signal: controller.signal,
        })
        if (!response.ok)
          throw new Error(`API returned HTTP ${response.status}`)
        const health: unknown = await response.json()
        if (
          typeof health !== 'object' ||
          health === null ||
          !('status' in health) ||
          !('service' in health) ||
          typeof health.status !== 'string' ||
          typeof health.service !== 'string'
        ) {
          throw new Error('The API returned an unexpected health response.')
        }
        if (health.status !== 'Healthy')
          throw new Error(`API is ${health.status}`)
        setConnection({
          state: 'ready',
          health: { status: health.status, service: health.service },
        })
      } catch (error) {
        if (controller.signal.aborted) return
        setConnection({
          state: 'error',
          message: error instanceof Error ? error.message : 'API unavailable',
        })
      }
    }

    void checkApi()
    return () => controller.abort()
  }, [])

  return (
    <main className="shell">
      <header className="header">
        <a className="wordmark" href="/">
          Play<span>Via</span>
        </a>
        <span className="badge">Development foundation</span>
      </header>
      <section className="intro">
        <p className="eyebrow">The starting point</p>
        <h1>
          Ready for the
          <br />
          next build.
        </h1>
        <p className="description">
          React and the PlayVia API, connected. A small foundation for the
          features we build next.
        </p>
      </section>
      <section className="connection" aria-labelledby="connection-title">
        <div>
          <p className="eyebrow">API connection</p>
          <h2 id="connection-title">PlayVia.Api</h2>
        </div>
        <div className={`status ${connection.state}`} role="status">
          <span className="status-dot" aria-hidden="true" />
          {connection.state === 'checking' && 'Checking connection…'}
          {connection.state === 'ready' && connection.health.status}
          {connection.state === 'error' && 'API unavailable'}
        </div>
        {connection.state === 'error' && (
          <p className="error">
            {connection.message}. Start the API, then refresh this page.
          </p>
        )}
      </section>
      <footer>PlayVia · Foundation 0.1.0</footer>
    </main>
  )
}

export default App
