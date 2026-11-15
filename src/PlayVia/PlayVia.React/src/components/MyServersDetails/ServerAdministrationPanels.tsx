import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  useGetApiMyServersServerIdLogs,
  useGetApiMyServersServerIdOperators,
  useGetApiMyServersServerIdWhitelist,
  usePostApiMyServersServerIdOperators,
  usePostApiMyServersServerIdPlayersKick,
  usePostApiMyServersServerIdPlayersMessages,
  usePostApiMyServersServerIdWhitelist,
} from '../../api/generated/server-administration/server-administration'
import { useGetApiMyServersServerIdStatistics } from '../../api/generated/server-management/server-management'
import type {
  GameActionResultDto,
  ServerDetailsDto,
} from '../../api/generated/models'
import { getApiProblem } from '../../utils/api-problem'
import { formatDateTime } from '../../utils/format'
import { invalidateServerQueries } from '../../utils/server-queries'

// Controls of the administration features under Managed Config. Each is
// rendered only when the backend reports its feature as available; the
// backend validates and authorizes every request again.

export interface FeaturePanelProps {
  details: ServerDetailsDto
}

/**
 * The game's player-name and message limits, from the backend. Only generic
 * checks happen here; the backend validates every request through the game's
 * adapter and explains a rejected name.
 */
function rulesOf(details: ServerDetailsDto) {
  const rules = details.administration
  const maxName = rules?.maxPlayerNameLength ?? 64
  return {
    maxName,
    maxMessage: rules?.maxMessageLength ?? 256,
    nameHint: rules?.playerNameHint ?? undefined,
    isName: (value: string) =>
      value.length > 0 && value.length <= maxName && !/\s/.test(value),
  }
}

const input =
  'min-w-0 flex-1 rounded-md border border-border bg-secondary px-3 py-2 text-sm text-foreground placeholder:text-muted-foreground focus:border-primary disabled:opacity-50'
const primaryButton =
  'rounded-md bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-50'
const secondaryButton =
  'rounded-md border border-border bg-secondary px-3 py-2 text-sm font-medium text-secondary-foreground hover:text-foreground disabled:opacity-50'

type Outcome = { tone: 'success' | 'error' | 'info'; message: string } | null

/** Runs one administrative action and reports the game's feedback. */
function useAction(serverId: string) {
  const queryClient = useQueryClient()
  const [outcome, setOutcome] = useState<Outcome>(null)
  const run = async (action: () => Promise<GameActionResultDto>) => {
    setOutcome(null)
    try {
      const result = await action()
      setOutcome({
        tone:
          result.succeeded === true
            ? 'success'
            : result.succeeded === false
              ? 'error'
              : 'info',
        message: `${result.command}: ${result.message}`,
      })
    } catch (error) {
      setOutcome({
        tone: 'error',
        message: getApiProblem(error, 'The action could not be run.').message,
      })
    } finally {
      await invalidateServerQueries(queryClient, serverId)
    }
  }
  return { outcome, run }
}

function OutcomeMessage({ outcome }: { outcome: Outcome }) {
  if (!outcome) return null
  const color =
    outcome.tone === 'success'
      ? 'text-status-running'
      : outcome.tone === 'error'
        ? 'text-status-error'
        : 'text-secondary-foreground'
  return (
    <p className={`mt-2 text-sm ${color}`} role="status">
      {outcome.message}
    </p>
  )
}

/** Names of online players, when the player list is a supported statistic. */
function useOnlinePlayers(serverId: string) {
  const statistics = useGetApiMyServersServerIdStatistics(serverId, {
    query: { retry: false, staleTime: 10_000 },
  })
  return (
    statistics.data?.statistics.find(
      (item) => item.feature.key === 'player-list',
    )?.items ?? []
  )
}

function PlayerInput({
  id,
  label,
  value,
  onChange,
  suggestions,
  maxLength,
  hint,
}: {
  id: string
  label: string
  value: string
  onChange: (value: string) => void
  suggestions: string[]
  maxLength: number
  /** The game's naming rule, shown as the field's description. */
  hint?: string
}) {
  return (
    <>
      <label htmlFor={id} className="sr-only">
        {label}
      </label>
      <input
        id={id}
        value={value}
        list={`${id}-players`}
        maxLength={maxLength}
        title={hint}
        onChange={(event) => onChange(event.target.value.trim())}
        placeholder="Player name"
        className={`${input} font-mono sm:max-w-48`}
      />
      <datalist id={`${id}-players`}>
        {suggestions.map((name) => (
          <option key={name} value={name} />
        ))}
      </datalist>
    </>
  )
}

export function KickPlayersPanel({ details }: FeaturePanelProps) {
  const serverId = details.server.id
  const rules = rulesOf(details)
  const online = useOnlinePlayers(serverId)
  const kick = usePostApiMyServersServerIdPlayersKick()
  const { outcome, run } = useAction(serverId)
  const [player, setPlayer] = useState('')
  const [message, setMessage] = useState('')
  const valid = rules.isName(player) && message.length <= rules.maxMessage

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault()
        if (!valid) return
        void run(() =>
          kick.mutateAsync({
            serverId,
            data: { player, message: message.trim() || null },
          }),
        )
      }}
    >
      <div className="flex flex-col gap-2 sm:flex-row">
        <PlayerInput
          maxLength={rules.maxName}
          hint={rules.nameHint}
          id="kick-player"
          label="Player to kick"
          value={player}
          onChange={setPlayer}
          suggestions={online}
        />
        <label htmlFor="kick-message" className="sr-only">
          Kick message
        </label>
        <input
          id="kick-message"
          value={message}
          maxLength={rules.maxMessage}
          onChange={(event) => setMessage(event.target.value)}
          placeholder="Message shown to the player (optional)"
          className={input}
        />
        <button
          type="submit"
          disabled={!valid || kick.isPending}
          className={primaryButton}
        >
          {kick.isPending ? 'Kicking…' : 'Kick'}
        </button>
      </div>
      <OutcomeMessage outcome={outcome} />
    </form>
  )
}

export function PlayerMessagesPanel({ details }: FeaturePanelProps) {
  const serverId = details.server.id
  const rules = rulesOf(details)
  const online = useOnlinePlayers(serverId)
  const send = usePostApiMyServersServerIdPlayersMessages()
  const { outcome, run } = useAction(serverId)
  const [player, setPlayer] = useState('')
  const [message, setMessage] = useState('')
  const text = message.trim()
  const valid =
    text.length > 0 &&
    text.length <= rules.maxMessage &&
    (player === '' || rules.isName(player))

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault()
        if (!valid) return
        void run(async () => {
          const result = await send.mutateAsync({
            serverId,
            data: { player: player || null, message: text },
          })
          setMessage('')
          return result
        })
      }}
    >
      <div className="flex flex-col gap-2 sm:flex-row">
        <PlayerInput
          maxLength={rules.maxName}
          hint={rules.nameHint}
          id="message-player"
          label="Recipient"
          value={player}
          onChange={setPlayer}
          suggestions={online}
        />
        <label htmlFor="message-text" className="sr-only">
          Message
        </label>
        <input
          id="message-text"
          value={message}
          maxLength={rules.maxMessage}
          onChange={(event) => setMessage(event.target.value)}
          placeholder={
            player ? `Private message to ${player}` : 'Message to all players'
          }
          className={input}
        />
        <button
          type="submit"
          disabled={!valid || send.isPending}
          className={primaryButton}
        >
          Send
        </button>
      </div>
      <p className="mt-1 text-xs text-muted-foreground">
        Leave the player empty to broadcast to everyone.
      </p>
      <OutcomeMessage outcome={outcome} />
    </form>
  )
}

export function WhitelistPanel({ details }: FeaturePanelProps) {
  const serverId = details.server.id
  const rules = rulesOf(details)
  const whitelist = useGetApiMyServersServerIdWhitelist(serverId, {
    query: { retry: false, staleTime: 0 },
  })
  const change = usePostApiMyServersServerIdWhitelist()
  const { outcome, run } = useAction(serverId)
  const [player, setPlayer] = useState('')
  const data = whitelist.data

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap gap-2">
        <button
          type="button"
          disabled={change.isPending}
          className={secondaryButton}
          onClick={() =>
            void run(() =>
              change.mutateAsync({
                serverId,
                data: { action: 'enable', player: null },
              }),
            )
          }
        >
          Turn enforcement on
        </button>
        <button
          type="button"
          disabled={change.isPending}
          className={secondaryButton}
          onClick={() =>
            void run(() =>
              change.mutateAsync({
                serverId,
                data: { action: 'disable', player: null },
              }),
            )
          }
        >
          Turn enforcement off
        </button>
      </div>
      <p className="text-xs text-muted-foreground">
        The game does not report whether enforcement is currently on, so PlayVia
        does not show it.
      </p>
      <form
        className="flex flex-col gap-2 sm:flex-row"
        onSubmit={(event) => {
          event.preventDefault()
          if (!rules.isName(player)) return
          void run(async () => {
            const result = await change.mutateAsync({
              serverId,
              data: { action: 'add', player },
            })
            setPlayer('')
            return result
          })
        }}
      >
        <PlayerInput
          maxLength={rules.maxName}
          hint={rules.nameHint}
          id="whitelist-player"
          label="Player to whitelist"
          value={player}
          onChange={setPlayer}
          suggestions={[]}
        />
        <button
          type="submit"
          disabled={!rules.isName(player) || change.isPending}
          className={primaryButton}
        >
          Add
        </button>
      </form>
      {whitelist.isPending ? (
        <div className="h-10 animate-pulse rounded bg-secondary" />
      ) : !data ? (
        <p className="text-sm text-status-error">
          The whitelist could not be loaded.
        </p>
      ) : data.message ? (
        <p className="text-sm text-status-error">{data.message}</p>
      ) : data.players.length === 0 ? (
        <p className="text-sm text-muted-foreground">Nobody is whitelisted.</p>
      ) : (
        <ul className="divide-y divide-border/60 rounded-md border border-border">
          {data.players.map((name) => (
            <li
              key={name}
              className="flex items-center justify-between px-3 py-1.5"
            >
              <span className="font-mono text-sm text-foreground">{name}</span>
              <button
                type="button"
                disabled={change.isPending}
                className="text-xs font-medium text-status-error hover:underline disabled:opacity-50"
                onClick={() =>
                  void run(() =>
                    change.mutateAsync({
                      serverId,
                      data: { action: 'remove', player: name },
                    }),
                  )
                }
              >
                Remove
              </button>
            </li>
          ))}
        </ul>
      )}
      <OutcomeMessage outcome={outcome} />
    </div>
  )
}

export function OperatorsPanel({ details }: FeaturePanelProps) {
  const serverId = details.server.id
  const rules = rulesOf(details)
  const operators = useGetApiMyServersServerIdOperators(serverId, {
    query: { retry: false, staleTime: 0 },
  })
  const change = usePostApiMyServersServerIdOperators()
  const { outcome, run } = useAction(serverId)
  const online = useOnlinePlayers(serverId)
  const [player, setPlayer] = useState('')
  const data = operators.data

  return (
    <div className="space-y-3">
      <form
        className="flex flex-col gap-2 sm:flex-row"
        onSubmit={(event) => {
          event.preventDefault()
          if (!rules.isName(player)) return
          void run(async () => {
            const result = await change.mutateAsync({
              serverId,
              data: { action: 'grant', player },
            })
            setPlayer('')
            return result
          })
        }}
      >
        <PlayerInput
          maxLength={rules.maxName}
          hint={rules.nameHint}
          id="operator-player"
          label="Player to make operator"
          value={player}
          onChange={setPlayer}
          suggestions={online}
        />
        <button
          type="submit"
          disabled={!rules.isName(player) || change.isPending}
          className={primaryButton}
        >
          Grant operator
        </button>
      </form>
      <p className="text-xs text-status-starting">
        Operators can run every game command, including changing other
        players&apos; permissions.
      </p>
      {operators.isPending ? (
        <div className="h-10 animate-pulse rounded bg-secondary" />
      ) : !data ? (
        <p className="text-sm text-status-error">
          The operators could not be loaded.
        </p>
      ) : data.message ? (
        <p className="text-sm text-status-error">{data.message}</p>
      ) : data.operators.length === 0 ? (
        <p className="text-sm text-muted-foreground">There are no operators.</p>
      ) : (
        <ul className="divide-y divide-border/60 rounded-md border border-border">
          {data.operators.map((operator) => (
            <li
              key={operator.name}
              className="flex items-center justify-between px-3 py-1.5"
            >
              <span className="font-mono text-sm text-foreground">
                {operator.name}
                {operator.level !== null && (
                  <span className="ml-2 text-xs text-muted-foreground">
                    level {operator.level}
                  </span>
                )}
              </span>
              <button
                type="button"
                disabled={change.isPending}
                className="text-xs font-medium text-status-error hover:underline disabled:opacity-50"
                onClick={() =>
                  void run(() =>
                    change.mutateAsync({
                      serverId,
                      data: { action: 'revoke', player: operator.name },
                    }),
                  )
                }
              >
                Revoke
              </button>
            </li>
          ))}
        </ul>
      )}
      <OutcomeMessage outcome={outcome} />
    </div>
  )
}

const LOG_LINES = 200

export function ServerLogPanel({ details }: FeaturePanelProps) {
  const log = useGetApiMyServersServerIdLogs(
    details.server.id,
    { lines: LOG_LINES },
    { query: { retry: false, staleTime: 0 } },
  )
  const data = log.data

  return (
    <div className="space-y-2">
      <div className="flex items-center justify-between gap-2">
        <p className="text-xs text-muted-foreground">
          The last {LOG_LINES} lines
          {data?.observedAt ? `, read ${formatDateTime(data.observedAt)}` : ''}.
          The Game Server Console streams new lines live.
        </p>
        <button
          type="button"
          onClick={() => void log.refetch()}
          disabled={log.isFetching}
          className={secondaryButton}
        >
          {log.isFetching ? 'Reading…' : 'Reload'}
        </button>
      </div>
      {log.isPending ? (
        <div className="h-40 animate-pulse rounded bg-secondary" />
      ) : !data ? (
        <p className="text-sm text-status-error">
          The server log could not be loaded.
        </p>
      ) : data.message ? (
        <p className="text-sm text-status-error">{data.message}</p>
      ) : (
        <pre
          className="max-h-80 overflow-auto whitespace-pre-wrap break-words rounded-md border border-border bg-background p-3 font-mono text-xs text-foreground"
          aria-label="Server log"
        >
          {data.lines.length > 0 ? data.lines.join('\n') : '(empty)'}
        </pre>
      )}
    </div>
  )
}

export function GracefulShutdownPanel({ details }: FeaturePanelProps) {
  return (
    <p className="text-sm text-secondary-foreground">
      Stop and Restart save the world before the server stops
      {details.actions.shutdownCountdownSupported
        ? ', and can warn players with an in-game five-minute countdown (with your own message) first'
        : ''}
      . Use the Stop and Restart buttons at the top of this page; changes that
      need a restart offer the same choices.
    </p>
  )
}

export function ManagedConfigurationPanel({
  onOpenConfig,
}: FeaturePanelProps & { onOpenConfig: () => void }) {
  return (
    <div className="flex flex-wrap items-center justify-between gap-3">
      <p className="text-sm text-secondary-foreground">
        The definition&apos;s configuration values are edited on the Config tab.
        Saving recreates the container with the same storage.
      </p>
      <button type="button" onClick={onOpenConfig} className={secondaryButton}>
        Open the Config tab
      </button>
    </div>
  )
}
