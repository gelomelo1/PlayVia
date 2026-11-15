import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import {
  cleanup,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type {
  ServerDetailsDto,
  ServerOperationProgressDto,
} from '../../api/generated/models'
import { ServerOperationProgress } from '../MyServers/ServerOperationProgress'
import { MotdPanel } from './MotdPanel'

const hooks = vi.hoisted(() => ({ motd: vi.fn(), update: vi.fn() }))

vi.mock('../../api/generated/server-management/server-management', () => ({
  useGetApiMyServersServerIdMotd: hooks.motd,
  usePutApiMyServersServerIdMotd: () => ({
    mutateAsync: hooks.update,
    isPending: false,
  }),
}))

afterEach(cleanup)

const id = '0199ef20-0000-7000-8000-0000000000aa'

function details(runtimeState: 'running' | 'stopped'): ServerDetailsDto {
  return {
    server: { id, name: 'Alpha', runtimeState, currentOperation: null },
    actions: {
      gracefulShutdownSupported: true,
      shutdownCountdownSupported: true,
      shutdownNotice: null,
      shutdownWarningSeconds: 300,
      gracefulStopTimeoutSeconds: 60,
      maxWarningMessageLength: 120,
    },
  } as unknown as ServerDetailsDto
}

function renderMotd(runtimeState: 'running' | 'stopped') {
  const onNotice = vi.fn()
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MotdPanel details={details(runtimeState)} onNotice={onNotice} />
    </QueryClientProvider>,
  )
  return onNotice
}

describe('MotdPanel', () => {
  beforeEach(() => {
    hooks.update.mockReset().mockResolvedValue({})
    hooks.motd.mockReset().mockReturnValue({
      isPending: false,
      data: {
        feature: { key: 'motd', availability: 'available' },
        configured: 'Hello',
        live: 'Hello',
        appliesAfterRestart: true,
        restartPending: false,
        maxLength: 150,
        maxLines: 2,
        readError: null,
        applyBehavior: 'The game reads the MOTD when it starts.',
        inputHelp: 'Formatting codes such as &a are allowed.',
      },
    })
  })

  it('shows both values and asks how to restart a running server', async () => {
    const onNotice = renderMotd('running')
    expect(screen.getByText(/Requires a restart/)).toBeTruthy()
    expect(screen.getByText('Shown in the server list now')).toBeTruthy()
    expect(screen.getAllByText('Hello').length).toBeGreaterThanOrEqual(2)

    fireEvent.change(screen.getByRole('textbox'), {
      target: { value: '§aWelcome\nSecond line' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Change and restart…' }))
    expect(hooks.update).not.toHaveBeenCalled()
    expect(screen.getByText(/reads the MOTD only when it starts/)).toBeTruthy()

    fireEvent.click(screen.getByLabelText(/Gracefully, after a 5-minute/))
    fireEvent.click(
      screen.getByRole('button', { name: 'Restart in 5 minutes' }),
    )
    await waitFor(() => expect(hooks.update).toHaveBeenCalledTimes(1))
    expect(hooks.update).toHaveBeenCalledWith({
      serverId: id,
      data: {
        motd: '§aWelcome\nSecond line',
        restart: { mode: 'graceful', warnPlayers: true, warningMessage: null },
        idempotencyKey: expect.any(String),
      },
    })
    await waitFor(() =>
      expect(onNotice).toHaveBeenCalledWith(
        expect.objectContaining({ tone: 'success' }),
      ),
    )
  })

  it('changes a stopped server without a restart and validates the value', async () => {
    renderMotd('stopped')
    const input = screen.getByRole('textbox')
    fireEvent.change(input, { target: { value: 'one\ntwo\nthree' } })
    // The game's limits come from the backend.
    expect(screen.getByText('At most 2 lines.')).toBeTruthy()
    expect(
      screen.getByText(/Formatting codes such as &a are allowed\./),
    ).toBeTruthy()
    expect(
      (screen.getByRole('button', { name: 'Change MOTD' }) as HTMLButtonElement)
        .disabled,
    ).toBe(true)

    fireEvent.change(input, { target: { value: 'Opening soon' } })
    fireEvent.click(screen.getByRole('button', { name: 'Change MOTD' }))
    await waitFor(() =>
      expect(hooks.update).toHaveBeenCalledWith({
        serverId: id,
        data: {
          motd: 'Opening soon',
          restart: undefined,
          idempotencyKey: expect.any(String),
        },
      }),
    )
  })
})

describe('ServerOperationProgress', () => {
  const operation = (
    overrides: Partial<ServerOperationProgressDto>,
  ): ServerOperationProgressDto => ({
    operationId: 'o1',
    type: 'restart',
    status: 'running',
    stage: 'warningPlayers',
    stageCode: 'warning_players',
    message: 'Warning players in game.',
    steps: [],
    errorCode: null,
    errorMessage: null,
    issues: [],
    createdAt: '2026-10-28T10:00:00Z',
    startedAt: '2026-10-28T10:00:00Z',
    updatedAt: '2026-10-28T10:00:00Z',
    completedAt: null,
    ...overrides,
  })

  it('shows when a scheduled restart runs and what the operation reported', () => {
    const scheduledFor = new Date(Date.now() + 4 * 60_000 + 5_000).toISOString()
    const { rerender } = render(
      <ServerOperationProgress
        operation={operation({ scheduledFor })}
        expanded
      />,
    )
    expect(screen.getByRole('timer').textContent).toMatch(/4m left/)

    rerender(
      <ServerOperationProgress
        operation={operation({
          status: 'succeeded',
          stage: 'completed',
          notes: [
            'The server did not shut down within 60 seconds and was forced to stop.',
          ],
        })}
        expanded
      />,
    )
    expect(screen.queryByRole('timer')).toBeNull()
    expect(screen.getByText(/was forced to stop/)).toBeTruthy()
  })
})
