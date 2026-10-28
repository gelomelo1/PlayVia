import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import {
  cleanup,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react'
import { AxiosError, AxiosHeaders } from 'axios'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type {
  ServerDetailsDto,
  ServerFeatureDto,
} from '../api/generated/models'
import { MyServersDetailsPage } from './MyServersDetailsPage'

const id = '0199ef20-0000-7000-8000-0000000000aa'

const hooks = vi.hoisted(() => ({
  details: vi.fn(),
  stop: vi.fn(),
  restart: vi.fn(),
}))

const mutation = (mutateAsync = vi.fn(() => Promise.resolve({}))) => ({
  mutateAsync,
  isPending: false,
})
const query = (data: unknown) => ({
  data,
  isPending: false,
  isError: false,
  isFetching: false,
  dataUpdatedAt: Date.now(),
  errorUpdatedAt: 0,
})

vi.mock('../api/generated/server-management/server-management', () => ({
  useGetApiMyServersServerIdDetails: hooks.details,
  usePostApiMyServersServerIdRestart: () => mutation(hooks.restart),
  usePostApiMyServersServerIdOperationsOperationIdCancel: () => mutation(),
  useGetApiMyServersServerIdMetrics: () => query(undefined),
  useGetApiMyServersServerIdMods: () =>
    query({
      feature: feature(
        'mod-management',
        'unsupported',
        'Vanilla servers do not load mods.',
      ),
      activeDirectory: null,
      stagedDirectory: null,
      active: [],
      staged: [],
      limits: {
        maxArchiveBytes: 1000,
        maxTotalUncompressedBytes: 1000,
        maxEntryCount: 10,
      },
      listingError: null,
    }),
  usePostApiMyServersServerIdModsUploads: () => mutation(),
  usePostApiMyServersServerIdModsActivate: () => mutation(),
  usePostApiMyServersServerIdModsDeactivate: () => mutation(),
}))

vi.mock('../api/generated/my-servers/my-servers', () => ({
  getGetApiMyServersQueryKey: () => ['/api/my-servers'],
  usePostApiMyServersServerIdStart: () => mutation(),
  usePostApiMyServersServerIdStop: () => mutation(hooks.stop),
}))

function feature(
  key: string,
  availability: ServerFeatureDto['availability'],
  reason: string | null,
): ServerFeatureDto {
  return {
    key,
    name: key,
    description: '',
    category: 'content',
    availability,
    reason,
    unit: '',
    requiresRunningServer: false,
  }
}

function details(): ServerDetailsDto {
  return {
    server: {
      id,
      name: 'Alpha',
      game: { id: 'g', name: 'Minecraft', coverImage: '' },
      definition: { id: 'd', name: 'Sample', versionId: 'v', version: '1.0' },
      hostingMode: 'test',
      desiredState: 'running',
      runtimeState: 'running',
      status: 'running',
      uptimeSeconds: 3600,
      currentOperation: null,
      lastFailedOperation: null,
      actions: {
        canStart: false,
        canStop: true,
        canDelete: true,
        canRestart: true,
      },
      monitoring: {
        container: {
          availability: 'notRunning',
          message: null,
          isRunning: null,
          health: null,
          cpuPercent: null,
          memoryUsageBytes: null,
          memoryLimitBytes: null,
          observedAt: null,
        },
        game: {
          availability: 'notRunning',
          message: null,
          monitorType: null,
          onlinePlayers: null,
          maxPlayers: null,
          version: null,
          protocol: null,
          motd: null,
          responseTimeMs: null,
          observedAt: null,
        },
      },
      createdAt: '2026-10-28T10:00:00Z',
    },
    definition: {
      id: 'd',
      name: 'Sample',
      versionId: 'v',
      version: '1.0',
      publisherType: 'community',
      isOfficial: false,
    },
    adapter: {
      key: 'minecraft',
      name: 'Minecraft',
      status: 'available',
      featuresVerifiedAt: '2026-10-28T10:00:00Z',
    },
    features: [
      feature(
        'mod-management',
        'unsupported',
        'Vanilla servers do not load mods.',
      ),
    ],
    actions: {
      canStart: false,
      canStop: true,
      canRestart: true,
      canDelete: true,
      gracefulShutdownSupported: true,
      shutdownCountdownSupported: true,
      canCancelCurrentOperation: false,
      shutdownNotice: null,
    },
    configurationRevision: 1,
    runningSince: '2026-10-28T10:00:00Z',
    generatedAt: '2026-10-28T11:00:00Z',
  }
}

function renderPage(path = `/my-servers/${id}`) {
  return render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route
            path="/my-servers/:serverId"
            element={<MyServersDetailsPage />}
          />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

describe('MyServersDetailsPage', () => {
  beforeEach(() => {
    hooks.details.mockReset()
    hooks.stop.mockReset().mockResolvedValue({})
  })
  afterEach(cleanup)

  it('shows a skeleton while the server loads', () => {
    hooks.details.mockReturnValue({ ...query(undefined), isPending: true })
    renderPage()
    expect(screen.getByRole('status', { name: 'Loading server' })).toBeTruthy()
  })

  it('rejects invalid identifiers without requesting anything', () => {
    hooks.details.mockReturnValue(query(undefined))
    renderPage('/my-servers/not-a-guid')
    expect(screen.getByText('The server address is invalid.')).toBeTruthy()
    expect(hooks.details).toHaveBeenCalledWith(
      'not-a-guid',
      expect.objectContaining({
        query: expect.objectContaining({ enabled: false }),
      }),
    )
  })

  it('explains missing or inaccessible servers', () => {
    const error = new AxiosError('missing', '404', undefined, undefined, {
      status: 404,
      statusText: 'Not Found',
      data: {},
      headers: {},
      config: { headers: new AxiosHeaders() },
    })
    hooks.details.mockReturnValue({ ...query(undefined), isError: true, error })
    renderPage()
    expect(screen.getByText('Server not found')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Retry' })).toBeNull()
  })

  it('warns about community definitions and explains unsupported features', () => {
    hooks.details.mockReturnValue(query(details()))
    renderPage(`/my-servers/${id}?tab=mods`)

    expect(screen.getByText('Alpha')).toBeTruthy()
    expect(screen.getByText('Community definition')).toBeTruthy()
    expect(screen.getByText(/Vanilla servers do not load mods/)).toBeTruthy()
    const upload = screen.getByLabelText(/Upload mods/) as HTMLInputElement
    expect(upload.disabled).toBe(true)
  })

  it('confirms a stop before sending it with the chosen mode', async () => {
    hooks.details.mockReturnValue(query(details()))
    renderPage()

    fireEvent.click(screen.getByRole('button', { name: 'Stop…' }))
    expect(hooks.stop).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('checkbox'))
    fireEvent.click(screen.getByRole('button', { name: 'Stop gracefully' }))

    await waitFor(() => expect(hooks.stop).toHaveBeenCalledTimes(1))
    expect(hooks.stop).toHaveBeenCalledWith({
      serverId: id,
      data: expect.objectContaining({
        mode: 'graceful',
        warnPlayers: true,
        idempotencyKey: expect.any(String),
      }),
    })
  })
})
