import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type {
  ServerDetailsDto,
  ServerOperationProgressDto,
} from '../../api/generated/models'
import { ServerOperationProgress } from '../MyServers/ServerOperationProgress'
import { MaintenanceDialog } from './MaintenanceDialog'
import { MyServersHeaderSection } from './MyServersHeaderSection'

afterEach(cleanup)

function details(
  overrides: Partial<ServerDetailsDto['actions']>,
  maintenanceSince: string | null,
): ServerDetailsDto {
  return {
    server: {
      id: '0199ef20-0000-7000-8000-0000000000cc',
      name: 'Alpha',
      game: { id: 'g', name: 'Minecraft', coverImage: '' },
      hostingMode: 'test',
      status: 'stopped',
      runtimeState: 'stopped',
      currentOperation: null,
      lastFailedOperation: null,
      lastNotedOperation: null,
      maintenanceSince,
    },
    definition: { name: 'Sample', version: '0.2.0', isOfficial: true },
    actions: {
      canStart: true,
      canStop: false,
      canRestart: false,
      canDelete: true,
      canCancelCurrentOperation: false,
      ...overrides,
    },
  } as unknown as ServerDetailsDto
}

function renderHeader(server: ServerDetailsDto) {
  const handlers = {
    onStartMaintenance: vi.fn(),
    onStopMaintenance: vi.fn(),
  }
  render(
    <MyServersHeaderSection
      details={server}
      busy={false}
      isRefreshing={false}
      secondsUntilRefresh={null}
      lastUpdatedAt={Date.now()}
      onRefresh={vi.fn()}
      onBack={vi.fn()}
      onStart={vi.fn()}
      onStop={vi.fn()}
      onRestart={vi.fn()}
      onCancelOperation={vi.fn()}
      {...handlers}
    />,
  )
  return handlers
}

describe('server recovery', () => {
  it('offers maintenance mode on a stopped server and shows when it is on', () => {
    const stopped = renderHeader(details({ canStartMaintenance: true }, null))
    fireEvent.click(screen.getByRole('button', { name: 'Maintenance…' }))
    expect(stopped.onStartMaintenance).toHaveBeenCalledOnce()
    expect(screen.queryByText('Maintenance mode')).toBeNull()
    cleanup()

    const active = renderHeader(
      details({ canStopMaintenance: true }, '2026-10-30T17:00:00Z'),
    )
    expect(screen.getByText('Maintenance mode')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Maintenance…' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'End maintenance' }))
    expect(active.onStopMaintenance).toHaveBeenCalledOnce()
  })

  it('explains maintenance mode before it starts', () => {
    const onConfirm = vi.fn()
    render(
      <MaintenanceDialog
        open
        serverName="Alpha"
        busy={false}
        onConfirm={onConfirm}
        onClose={vi.fn()}
      />,
    )
    expect(screen.getByRole('dialog').textContent).toContain('without the game')
    fireEvent.click(
      screen.getByRole('button', { name: 'Start maintenance mode' }),
    )
    expect(onConfirm).toHaveBeenCalledOnce()
  })

  it('shows the end of the server log when the game stopped while starting', () => {
    const operation = {
      operationId: 'op',
      type: 'manageMods',
      status: 'failed',
      stage: 'failed',
      stageCode: 'failed',
      message: 'The operation failed.',
      steps: [],
      errorCode: 'server_exited',
      errorMessage:
        'The server stopped while starting (exit code 1). The last lines of its log are below.',
      issues: [
        {
          code: 'server_log',
          message: '[main/ERROR]: Incompatible mods found!',
        },
        {
          code: 'server_log',
          message:
            " - Mod 'Nature's Compass' requires any version of fabric-api, which is missing!",
        },
        { code: 'cleanup_failed', message: 'Something else went wrong.' },
      ],
      createdAt: '2026-10-30T00:00:00Z',
      startedAt: null,
      updatedAt: '2026-10-30T00:00:00Z',
      completedAt: null,
    } as ServerOperationProgressDto
    render(<ServerOperationProgress operation={operation} expanded />)

    const log = screen.getByLabelText('The last lines of the server log')
    expect(log.textContent).toBe(
      "[main/ERROR]: Incompatible mods found!\n - Mod 'Nature's Compass' requires any version of fabric-api, which is missing!",
    )
    expect(screen.getByRole('listitem').textContent).toBe(
      'Something else went wrong.',
    )
  })
})
