import { useState } from 'react'
import { SupportSection } from '../components/Support/SupportSection'
import { useNavigate } from 'react-router'
import { useAuthStore } from '../contexts/auth-store'
import { useRequireLogin } from '../hooks/use-require-login'

const sections = [
  { id: 'what-is-playvia', label: 'What is PlayVia?' },
  { id: 'getting-started', label: 'Getting Started' },
  { id: 'definitions', label: 'Server Definitions' },
  { id: 'versions', label: 'Definition Versions' },
  { id: 'managing', label: 'Managing Servers' },
  { id: 'hosting', label: 'Hosting Options' },
  { id: 'faq', label: 'FAQ' },
]

const faqs = [
  [
    'What is a server definition?',
    'A server definition is a reusable deployment template. It describes the runtime, supported configuration, and setup PlayVia needs to create a game server.',
  ],
  [
    'Can anyone publish a definition?',
    'PlayVia supports both officially maintained and community definitions. Publishing and visibility controls determine who can discover and deploy each definition.',
  ],
  [
    'Which version should I choose?',
    'Choose the recommended published version unless you need compatibility with an existing world or modpack. Draft and deprecated versions are clearly identified and cannot be deployed as normal releases.',
  ],
  [
    'Can I change settings after creation?',
    'Yes. Deployed server instances expose supported configuration fields, lifecycle controls, and command-line access from the My Servers area.',
  ],
  [
    'Are PlayVia Hosted and BYOC available now?',
    'These are planned hosting models. Availability will be communicated in the creation experience; PlayVia does not present unfinished hosting capabilities as currently available.',
  ],
]

export function SupportPage() {
  const [openFaq, setOpenFaq] = useState(0)
  const navigate = useNavigate()
  const user = useAuthStore((state) => state.user)
  const requireLogin = useRequireLogin()
  const scrollTo = (id: string) =>
    document
      .getElementById(id)
      ?.scrollIntoView({ behavior: 'smooth', block: 'start' })

  const handleCreateServer = () => {
    if (!requireLogin('/support')) {
      return
    }
    console.log('Create Server clicked')
  }

  const handleGames = () => {
    navigate('/games')
  }

  return (
    <div className="flex-1">
      <section className="border-b border-border bg-card/50">
        <div className="max-w-screen-xl mx-auto px-4 sm:px-6 py-10 sm:py-14 text-center">
          <p className="text-xs uppercase tracking-[0.2em] text-accent font-semibold mb-3">
            PlayVia support center
          </p>
          <h1 className="font-display font-extrabold text-3xl sm:text-5xl text-foreground">
            Build your server with confidence.
          </h1>
          <p className="text-secondary-foreground max-w-2xl mx-auto mt-3 leading-relaxed">
            Learn how games, server definitions, versions, and deployed server
            instances fit together.
          </p>
          <div className="flex justify-center flex-wrap gap-3 mt-6">
            <button
              onClick={handleCreateServer}
              title={!user ? 'Log in to create a server' : undefined}
              className={`rounded-md px-5 py-2.5 text-sm font-semibold ${
                user
                  ? 'bg-primary text-primary-foreground hover:bg-primary/90'
                  : 'border border-primary/25 bg-primary/10 text-primary/80 hover:bg-primary/20'
              }`}
            >
              Create a Server
            </button>
            <button
              onClick={handleGames}
              className="px-5 py-2.5 rounded-md bg-secondary border border-border text-secondary-foreground text-sm font-semibold hover:text-foreground"
            >
              Browse Games
            </button>
          </div>
        </div>
      </section>

      <div className="max-w-screen-xl mx-auto px-4 sm:px-6 py-8 grid grid-cols-1 lg:grid-cols-[15rem_1fr] gap-8 items-start">
        <aside className="lg:sticky lg:top-20 bg-card border border-border rounded-lg p-3">
          <p className="px-3 pt-2 pb-3 text-[10px] uppercase tracking-[0.18em] text-muted-foreground font-semibold">
            On this page
          </p>
          {sections.map((section) => (
            <button
              key={section.id}
              onClick={() => scrollTo(section.id)}
              className="w-full text-left px-3 py-2 rounded-md text-sm text-secondary-foreground hover:text-primary hover:bg-primary/5"
            >
              {section.label}
            </button>
          ))}
        </aside>

        <main className="min-w-0 space-y-5">
          <SupportSection
            id="what-is-playvia"
            eyebrow="Platform overview"
            title="What is PlayVia?"
          >
            PlayVia is a single interface for discovering supported games,
            choosing reusable server definitions, configuring a deployment, and
            managing the complete lifecycle of your game servers. It keeps the
            game catalog, deployment specification, and the server instances you
            own clearly separated.
          </SupportSection>

          <SupportSection
            id="getting-started"
            eyebrow="Your first deployment"
            title="Getting Started"
          >
            <ol className="grid sm:grid-cols-2 gap-3 mt-5">
              {[
                'Browse or search for a game.',
                'Open the game and explore its server definitions.',
                'Choose a definition and a published version.',
                'Configure the server and hosting settings.',
                'Review your choices and create the server.',
                'Manage it from My Servers.',
              ].map((step, index) => (
                <li
                  key={step}
                  className="flex gap-3 bg-secondary/50 border border-border rounded-lg p-3"
                >
                  <span className="w-6 h-6 rounded-full bg-primary/15 text-primary flex items-center justify-center text-xs font-bold flex-shrink-0">
                    {index + 1}
                  </span>
                  <span className="text-sm text-card-foreground">{step}</span>
                </li>
              ))}
            </ol>
          </SupportSection>

          <div className="grid md:grid-cols-2 gap-5">
            <SupportSection
              id="definitions"
              eyebrow="Reusable templates"
              title="Understanding Server Definitions"
            >
              A server definition describes how one particular type of game
              server should be configured and deployed. Official definitions are
              maintained by PlayVia; community definitions are maintained by
              their listed publishers. Visibility and status determine who can
              discover and deploy them.
            </SupportSection>
            <SupportSection
              id="versions"
              eyebrow="Safe evolution"
              title="Server Definition Versions"
            >
              Definitions can have multiple versions. Each version may add
              configuration fields, update the runtime, or improve deployment
              behavior. Published versions are deployable, while draft and
              deprecated versions remain visibly distinct.
            </SupportSection>
          </div>

          <SupportSection
            id="managing"
            eyebrow="Server instances"
            title="Managing Your Servers"
          >
            Once created, a server becomes an instance in My Servers. From there
            you can view its status, start or stop it, restart it, adjust
            supported configuration, review billing information, and use the
            command-line terminal where available.
          </SupportSection>

          <SupportSection
            id="hosting"
            eyebrow="Planned deployment models"
            title="Hosting Options"
          >
            <div className="grid sm:grid-cols-2 gap-3 mt-5">
              <div className="bg-secondary/50 border border-border rounded-lg p-4">
                <h3 className="font-display font-bold text-foreground">
                  PlayVia Hosted
                </h3>
                <p className="text-sm text-muted-foreground mt-1">
                  A planned managed option intended to handle infrastructure
                  through PlayVia.
                </p>
                <span className="inline-block mt-3 text-[10px] uppercase tracking-wider text-status-starting border border-status-starting/25 bg-status-starting/10 rounded px-2 py-1">
                  Planned
                </span>
              </div>
              <div className="bg-secondary/50 border border-border rounded-lg p-4">
                <h3 className="font-display font-bold text-foreground">
                  Bring Your Own Cloud
                </h3>
                <p className="text-sm text-muted-foreground mt-1">
                  A planned option for deploying into infrastructure you
                  control.
                </p>
                <span className="inline-block mt-3 text-[10px] uppercase tracking-wider text-status-starting border border-status-starting/25 bg-status-starting/10 rounded px-2 py-1">
                  Planned
                </span>
              </div>
            </div>
          </SupportSection>

          <section
            id="faq"
            className="scroll-mt-20 bg-card border border-border rounded-lg p-5 sm:p-6"
          >
            <p className="text-xs uppercase tracking-[0.18em] text-primary font-semibold mb-1">
              Common questions
            </p>
            <h2 className="font-display font-bold text-2xl text-foreground mb-4">
              Frequently Asked Questions
            </h2>
            <div className="divide-y divide-border">
              {faqs.map(([question, answer], index) => (
                <div key={question}>
                  <button
                    onClick={() => setOpenFaq(openFaq === index ? -1 : index)}
                    className="w-full flex items-center justify-between gap-4 py-4 text-left"
                  >
                    <span className="font-medium text-card-foreground">
                      {question}
                    </span>
                    <svg
                      className={`w-4 h-4 text-primary flex-shrink-0 transition-transform ${openFaq === index ? 'rotate-180' : ''}`}
                      fill="none"
                      viewBox="0 0 24 24"
                      stroke="currentColor"
                      strokeWidth={2}
                    >
                      <path
                        strokeLinecap="round"
                        strokeLinejoin="round"
                        d="M6 9l6 6 6-6"
                      />
                    </svg>
                  </button>
                  {openFaq === index && (
                    <p className="text-sm text-muted-foreground leading-relaxed pb-4 pr-8">
                      {answer}
                    </p>
                  )}
                </div>
              ))}
            </div>
          </section>
        </main>
      </div>
    </div>
  )
}
