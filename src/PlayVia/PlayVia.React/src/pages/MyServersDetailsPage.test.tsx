import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import {
  act,
  cleanup,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react'
import { AxiosError, AxiosHeaders } from 'axios'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type {
  HostingMode,
  ServerDetailsDto,
  ServerFeatureDto,
  ServerLiveStatisticsDto,
  ServerSessionServerMessage,
} from '../api/generated/models'
import { MyServersDetailsPage } from './MyServersDetailsPage'

const id = '0199ef20-0000-7000-8000-0000000000aa'

const hooks = vi.hoisted(() => ({
  details: vi.fn(),
  statistics: vi.fn(),
  stop: vi.fn(),
  restart: vi.fn(),
  files: vi.fn(),
  deleteFile: vi.fn(),
}))

/** xterm.js needs a real browser; the tests drive a stand-in terminal. */
const terminals = vi.hoisted(() => {
  class FakeTerminal {
    static instances: FakeTerminal[] = []
    cols = 80
    rows = 24
    written = ''
    private dataHandlers: ((data: string) => void)[] = []
    private resizeHandlers: ((size: { cols: number; rows: number }) => void)[] =
      []
    constructor() {
      FakeTerminal.instances.push(this)
    }
    loadAddon() {}
    open() {}
    focus() {}
    clear() {}
    dispose() {}
    reset() {
      this.written = ''
    }
    write(data: string) {
      this.written += data
    }
    onData(handler: (data: string) => void) {
      this.dataHandlers.push(handler)
      return {
        dispose: () =>
          (this.dataHandlers = this.dataHandlers.filter(
            (item) => item !== handler,
          )),
      }
    }
    onResize(handler: (size: { cols: number; rows: number }) => void) {
      this.resizeHandlers.push(handler)
      return {
        dispose: () =>
          (this.resizeHandlers = this.resizeHandlers.filter(
            (item) => item !== handler,
          )),
      }
    }
    type(data: string) {
      this.dataHandlers.forEach((handler) => handler(data))
    }
    resize(cols: number, rows: number) {
      this.cols = cols
      this.rows = rows
      this.resizeHandlers.forEach((handler) => handler({ cols, rows }))
    }
  }
  return FakeTerminal
})

vi.mock('@xterm/xterm', () => ({ Terminal: terminals }))
vi.mock('@xterm/addon-fit', () => ({
  FitAddon: class {
    fit() {}
  },
}))
vi.mock('@xterm/xterm/css/xterm.css', () => ({}))

vi.mock('../api/generated/server-files/server-files', () => ({
  useGetApiMyServersServerIdFiles: hooks.files,
  usePostApiMyServersServerIdFilesDirectories: () => mutation(),
  usePostApiMyServersServerIdFilesMove: () => mutation(),
  usePostApiMyServersServerIdFilesDelete: () => mutation(hooks.deleteFile),
  getApiMyServersServerIdFilesDownload: vi.fn(),
  postApiMyServersServerIdFilesUpload: vi.fn(),
  useGetApiMyServersServerIdFilesText: () => query(undefined),
  usePutApiMyServersServerIdFilesText: () => mutation(),
  getGetApiMyServersServerIdFilesTextQueryKey: () => ['/text'],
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
  refetch: vi.fn(),
})

const history = (metric: string, label: string, unit: string) => ({
  metric,
  label,
  unit,
  from: '2026-10-27T11:00:00Z',
  to: '2026-10-28T11:00:00Z',
  sampleIntervalSeconds: 300,
  availability: 'available',
  message: null,
  points: [{ observedAt: '2026-10-28T10:00:00Z', value: 2 }],
})

vi.mock('../api/generated/server-management/server-management', () => ({
  useGetApiMyServersServerIdDetails: hooks.details,
  useGetApiMyServersServerIdStatistics: hooks.statistics,
  useGetApiMyServersServerIdResources: () =>
    query({
      capability: { availability: 'available', reason: null },
      state: 'available',
      cpuPercent: 12.5,
      memoryUsageBytes: 512 * 1024 * 1024,
      memoryLimitBytes: 2 * 1024 * 1024 * 1024,
      memoryPercent: 25,
      message: null,
      observedAt: '2026-10-28T11:00:00Z',
    }),
  useGetApiMyServersServerIdMetricsHistory: (
    _: string,
    params: { metric: string },
  ) =>
    query(
      params.metric === 'cpu-percent'
        ? history('cpu-percent', 'CPU usage', '% of one CPU core')
        : params.metric === 'memory-bytes'
          ? history('memory-bytes', 'Memory usage', 'bytes')
          : history('player-count', 'Players online', 'players'),
    ),
  useGetApiMyServersServerIdConfiguration: () =>
    query({
      revision: 3,
      fields: [],
      warning: null,
      feature: feature('managed-configuration', 'available', null),
      applyBehavior: 'Saving restarts the server.',
      limitations: [],
    }),
  usePutApiMyServersServerIdConfiguration: () => mutation(),
  useGetApiMyServersServerIdBackups: () =>
    query({
      isMock: true,
      notice: 'Backups are not implemented yet.',
      backups: [],
    }),
  usePostApiMyServersServerIdRestart: () => mutation(hooks.restart),
  usePostApiMyServersServerIdOperationsOperationIdCancel: () => mutation(),
  usePostApiMyServersServerIdMaintenanceStart: () => mutation(),
  usePostApiMyServersServerIdMaintenanceStop: () => mutation(),
  useGetApiMyServersServerIdMods: () => query(undefined),
  usePostApiMyServersServerIdModsUploads: () => mutation(),
  usePostApiMyServersServerIdModsActivate: () => mutation(),
  usePostApiMyServersServerIdModsDeactivate: () => mutation(),
  useGetApiMyServersServerIdWorlds: () => query(undefined),
  usePostApiMyServersServerIdWorldsUploads: () => mutation(),
  usePostApiMyServersServerIdWorldsActivate: () => mutation(),
}))

vi.mock('../api/generated/server-administration/server-administration', () => ({
  usePostApiMyServersServerIdPlayersKick: () => mutation(),
  usePostApiMyServersServerIdPlayersMessages: () => mutation(),
  useGetApiMyServersServerIdWhitelist: () => query(undefined),
  usePostApiMyServersServerIdWhitelist: () => mutation(),
  useGetApiMyServersServerIdOperators: () => query(undefined),
  usePostApiMyServersServerIdOperators: () => mutation(),
  useGetApiMyServersServerIdLogs: () => query(undefined),
}))

vi.mock('../api/generated/my-servers/my-servers', () => ({
  getGetApiMyServersQueryKey: () => ['/api/my-servers'],
  usePostApiMyServersServerIdStart: () => mutation(),
  usePostApiMyServersServerIdStop: () => mutation(hooks.stop),
}))

/** A WebSocket the tests drive: they see what the page sends and push frames. */
class FakeWebSocket {
  static readonly OPEN = 1
  static instances: FakeWebSocket[] = []
  readyState = FakeWebSocket.OPEN
  sent: unknown[] = []
  onmessage: ((event: { data: string }) => void) | null = null
  onclose: (() => void) | null = null
  url: string
  constructor(url: string) {
    this.url = url
    FakeWebSocket.instances.push(this)
  }
  send(data: string) {
    this.sent.push(JSON.parse(data))
  }
  close() {
    this.readyState = 3
  }
  push(message: Partial<ServerSessionServerMessage>) {
    act(() =>
      this.onmessage?.({
        data: JSON.stringify({ at: '2026-10-28T11:00:00Z', ...message }),
      }),
    )
  }
}

function feature(
  key: string,
  availability: ServerFeatureDto['availability'],
  reason: string | null,
  overrides: Partial<ServerFeatureDto> = {},
): ServerFeatureDto {
  return {
    key,
    name: `Feature ${key}`,
    description: `${key} description`,
    category: 'content',
    kind: 'management',
    displayOrder: 100,
    implemented: true,
    versionSupport: availability === 'available' ? 'verified' : 'notDeclared',
    availability,
    reason,
    unit: '',
    requiresRunningServer: false,
    ...overrides,
  }
}

function details(
  overrides: Partial<ServerDetailsDto> = {},
  hostingMode: HostingMode = 'test',
): ServerDetailsDto {
  return {
    server: {
      id,
      name: 'Alpha',
      game: { id: 'g1', name: 'Minecraft', coverImage: '' },
      definition: { id: 'd1', name: 'Sample', versionId: 'v1', version: '1.0' },
      hostingMode,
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
          availability: 'available',
          message: null,
          isRunning: true,
          health: null,
          cpuPercent: null,
          memoryUsageBytes: null,
          memoryLimitBytes: null,
          observedAt: null,
        },
        game: {
          availability: 'available',
          message: null,
          monitorType: 'minecraft-slp',
          onlinePlayers: 3,
          maxPlayers: 8,
          version: '1.21.10',
          protocol: null,
          motd: null,
          responseTimeMs: null,
          observedAt: null,
        },
      },
      createdAt: '2026-10-28T10:00:00Z',
    },
    definition: {
      id: 'd1',
      name: 'Sample',
      versionId: 'v1',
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
    gameVersion: { reported: '1.21.10', declared: 'latest' },
    connection: {
      ipAddress: '127.0.0.1',
      port: 55888,
      address: '127.0.0.1:55888',
      unavailableReason: null,
      note: 'Reachable only from that machine.',
    },
    hosting: {
      hostingMode,
      provider: 'Local test runtime',
      region: 'Local machine (development environment)',
      instance: 'Local Docker runtime',
      billing: {
        available: false,
        monthlyCost: null,
        currency: null,
        message: 'Not billed: test servers run locally.',
      },
    },
    features: [
      feature('game-commands', 'available', null, {
        kind: 'console',
        displayOrder: 100,
        name: 'Game server console',
      }),
      // Deliberately out of order: the page sorts by displayOrder.
      feature(
        'mod-management',
        'unsupported',
        'Vanilla servers do not load mods.',
        {
          displayOrder: 290,
        },
      ),
      feature('player-kick', 'available', null, { displayOrder: 200 }),
      feature(
        'server-password',
        'unsupported',
        'Not implemented by the adapter.',
        {
          displayOrder: 210,
          implemented: false,
        },
      ),
    ],
    containerTerminal: { availability: 'available', reason: null },
    resourceMetrics: { availability: 'available', reason: null },
    fileManager: { availability: 'available', reason: null },
    actions: {
      canStart: false,
      canStop: true,
      canRestart: true,
      canDelete: true,
      gracefulShutdownSupported: true,
      shutdownCountdownSupported: true,
      canCancelCurrentOperation: false,
      shutdownNotice: null,
      shutdownWarningSeconds: 300,
      gracefulStopTimeoutSeconds: 60,
      maxWarningMessageLength: 120,
    },
    configurationRevision: 1,
    runningSince: '2026-10-28T10:00:00Z',
    generatedAt: '2026-10-28T11:00:00Z',
    ...overrides,
  }
}

const statistics: ServerLiveStatisticsDto = {
  generatedAt: '2026-10-28T11:00:00Z',
  statistics: [
    {
      feature: feature('player-count', 'available', null, {
        kind: 'query',
        name: 'Current player count',
        unit: 'players',
      }),
      state: 'available',
      value: 3,
      maximum: 8,
      items: [],
      message: null,
      observedAt: null,
    },
    {
      feature: feature(
        'loaded-chunks',
        'unsupported',
        'Only Paper servers report loaded chunks.',
        {
          kind: 'query',
          name: 'Loaded chunks',
          requirements:
            'Loaded chunks requires RCON to be enabled and configured for this server.',
        },
      ),
      state: 'unsupported',
      value: null,
      maximum: null,
      items: [],
      message: 'Only Paper servers report loaded chunks.',
      observedAt: null,
    },
  ],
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

const rowLabels = (card: HTMLElement) =>
  Array.from(
    card.querySelectorAll('span.text-muted-foreground.flex-shrink-0'),
  ).map((label) => label.textContent)

describe('MyServersDetailsPage', () => {
  beforeEach(() => {
    hooks.details.mockReset()
    hooks.statistics.mockReset().mockReturnValue(query(statistics))
    hooks.stop.mockReset().mockResolvedValue({})
    FakeWebSocket.instances = []
    terminals.instances = []
    hooks.files.mockReset()
    hooks.deleteFile.mockReset().mockResolvedValue({ message: 'Deleted.' })
    vi.stubGlobal('WebSocket', FakeWebSocket)
    vi.stubGlobal(
      'ResizeObserver',
      class {
        observe() {}
        disconnect() {}
      },
    )
  })
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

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

  it('always shows the six tabs in the fixed order', () => {
    hooks.details.mockReturnValue(query(details({ features: [] })))
    renderPage()
    const tabs = within(screen.getByRole('tablist', { name: 'Server details' }))
      .getAllByRole('tab')
      .map((tab) => tab.textContent)
    expect(tabs).toEqual([
      'General',
      'Performance',
      'Billing',
      'Backup',
      'Config',
      'Management',
    ])
  })

  it('shows the same card rows for every hosting mode, with explicit placeholders', () => {
    hooks.details.mockReturnValue(query(details()))
    const { unmount } = renderPage()
    const cards = screen.getByTestId('server-info-cards')
    const testLabels = rowLabels(cards)
    expect(testLabels).toEqual([
      'Name',
      'Game',
      'Version',
      'Status',
      'Created',
      'Server Definition',
      'Server Definition Version',
      'IP Address',
      'Port',
      'Address',
      'Provider',
      'Region',
      'Players',
      'Uptime',
      'Instance',
      'Monthly Cost',
    ])
    expect(within(cards).getByText('127.0.0.1:55888')).toBeTruthy()
    expect(within(cards).getByText('3 / 8')).toBeTruthy()
    unmount()

    const stopped = details(
      {
        connection: {
          ipAddress: null,
          port: null,
          address: null,
          unavailableReason: 'Not assigned: the server is not running.',
          note: null,
        },
        hosting: {
          hostingMode: 'byoc',
          provider:
            'Not known yet: the cloud provider integration is not implemented',
          region:
            'Not known yet: the cloud provider integration is not implemented',
          instance:
            'Not known yet: the cloud provider integration is not implemented',
          billing: {
            available: false,
            monthlyCost: null,
            currency: null,
            message: 'Not available: no access to your cloud billing.',
          },
        },
      },
      'byoc',
    )
    stopped.server.uptimeSeconds = null
    stopped.server.monitoring.game.availability = 'notRunning'
    hooks.details.mockReturnValue(query(stopped))
    renderPage()
    const byoc = screen.getByTestId('server-info-cards')
    expect(rowLabels(byoc)).toEqual(testLabels)
    expect(within(byoc).getAllByText('Not assigned')).toHaveLength(2)
    expect(
      within(byoc).getByText('Not assigned: the server is not running.'),
    ).toBeTruthy()
    expect(within(byoc).getByText('Not running')).toBeTruthy()
    expect(within(byoc).getByText('Not available')).toBeTruthy()
  })

  it('links the exact server definition and version', () => {
    hooks.details.mockReturnValue(query(details()))
    renderPage()
    expect(
      screen.getByRole('link', { name: 'Sample' }).getAttribute('href'),
    ).toBe('/games/g1/server-definitions/d1')
    expect(screen.getByRole('link', { name: '1.0' }).getAttribute('href')).toBe(
      '/games/g1/server-definitions/d1#version-v1',
    )
  })

  it('renders the backend statistics in a full-width Live Game Statistics card', () => {
    hooks.details.mockReturnValue(query(details()))
    renderPage()
    const card = screen.getByTestId('live-game-statistics')
    expect(within(card).getByText('Live Game Statistics')).toBeTruthy()
    expect(
      within(card).getByTestId('statistic-player-count').textContent,
    ).toContain('3 / 8')
    const chunks = within(card).getByTestId('statistic-loaded-chunks')
    expect(chunks.textContent).toContain('Not supported')
    // RCON requirements are stated where a value is missing.
    expect(chunks.textContent).toContain(
      'Loaded chunks requires RCON to be enabled and configured for this server.',
    )
    // Outside the three-column grid, so it spans the full width.
    expect(screen.getByTestId('server-info-cards').contains(card)).toBe(false)
  })

  it('renders every management feature as an accordion in registry order', () => {
    hooks.details.mockReturnValue(query(details()))
    renderPage(`/my-servers/${id}?tab=management&section=managed`)
    const accordions = within(screen.getByTestId('managed-config'))
      .getAllByRole('button', { expanded: undefined })
      .filter((button) => button.hasAttribute('aria-expanded'))
    expect(accordions.map((button) => button.textContent)).toEqual([
      expect.stringContaining('Feature player-kick'),
      expect.stringContaining('Feature server-password'),
      expect.stringContaining('Feature mod-management'),
    ])
    // Supported features start expanded with their controls.
    expect(accordions[0].getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByRole('button', { name: 'Kick' })).toBeTruthy()
    // Unsupported features start collapsed and explain themselves when opened.
    expect(accordions[1].getAttribute('aria-expanded')).toBe('false')
    expect(screen.queryByText(/Not implemented by the adapter/)).toBeNull()
    fireEvent.click(accordions[1])
    expect(screen.getByText(/Not implemented by the adapter/)).toBeTruthy()
    expect(screen.getByText('Not implemented')).toBeTruthy()
    expect(accordions[2].getAttribute('aria-expanded')).toBe('false')
  })

  it('offers the container CLI independently of the game adapter', () => {
    hooks.details.mockReturnValue(
      query(details({ adapter: null, features: [] })),
    )
    renderPage(`/my-servers/${id}?tab=management`)
    const subtabs = within(screen.getByRole('tablist', { name: 'Management' }))
      .getAllByRole('tab')
      .map((tab) => tab.textContent)
    expect(subtabs).toEqual([
      'Command Line CLI',
      'File Manager',
      'Game Server Console',
      'Managed Config',
    ])

    fireEvent.click(screen.getByRole('button', { name: 'Open terminal' }))
    const socket = FakeWebSocket.instances[0]
    const terminal = terminals.instances[0]
    // The session opens with the terminal's size.
    expect(socket.url).toContain(`/api/my-servers/${id}/terminal/session`)
    expect(socket.url).toContain('columns=80&rows=24')
    socket.push({ event: 'ready', sessionId: 's1', service: 'minecraft' })
    expect(socket.sent).toEqual([{ action: 'resize', columns: 80, rows: 24 }])

    // Raw terminal output, control sequences included, goes to the emulator.
    socket.push({
      event: 'output',
      data: '\u001b[2J\u001b[H  GNU nano 7.2',
      stream: 'standardOutput',
    })
    expect(terminal.written).toContain('\u001b[2J\u001b[H  GNU nano 7.2')
  })

  it('sends keystrokes, control keys and size changes as they happen', async () => {
    hooks.details.mockReturnValue(query(details()))
    renderPage(`/my-servers/${id}?tab=management`)
    fireEvent.click(screen.getByRole('button', { name: 'Open terminal' }))
    const socket = FakeWebSocket.instances[0]
    const terminal = terminals.instances[0]
    socket.push({ event: 'ready', sessionId: 's1', service: 'minecraft' })
    socket.sent = []

    // Ctrl+O, Ctrl+X and an arrow key are sent unchanged (batched briefly).
    act(() => {
      terminal.type('l')
      terminal.type('s')
      terminal.type('\r')
      terminal.type('\u000f\u0018\u001b[A')
    })
    await waitFor(() =>
      expect(socket.sent).toEqual([
        { action: 'input', data: 'ls\r\u000f\u0018\u001b[A' },
      ]),
    )

    act(() => terminal.resize(132, 43))
    expect(socket.sent.at(-1)).toEqual({
      action: 'resize',
      columns: 132,
      rows: 43,
    })

    // The end of a session is shown, including why it ended.
    socket.push({
      event: 'exit',
      code: 'shell_unavailable',
      message: 'The shell could not be started.',
    })
    expect(
      screen.getByText(/Session ended: The shell could not be started/),
    ).toBeTruthy()
  })

  it('lists the server storage and confirms deletions in the file manager', async () => {
    hooks.details.mockReturnValue(query(details()))
    hooks.files.mockImplementation(
      (_: string, params: { root?: string; path?: string }) =>
        query({
          capability: { availability: 'available', reason: null },
          roots: [{ id: 'minecraft-data', containerPath: '/data' }],
          root: 'minecraft-data',
          path: params.path ?? '',
          entries:
            params.path === 'world'
              ? [
                  {
                    name: 'level.dat',
                    path: 'world/level.dat',
                    type: 'file',
                    isDirectoryLink: false,
                    sizeBytes: 2048,
                    modifiedAt: '2026-10-28T10:00:00Z',
                    protected: false,
                  },
                ]
              : [
                  {
                    name: 'world',
                    path: 'world',
                    type: 'directory',
                    isDirectoryLink: false,
                    sizeBytes: null,
                    modifiedAt: null,
                    protected: false,
                  },
                  {
                    name: '.rcon-cli.env',
                    path: '.rcon-cli.env',
                    type: 'file',
                    isDirectoryLink: false,
                    sizeBytes: 30,
                    modifiedAt: null,
                    protected: true,
                  },
                ],
          truncated: false,
          serverRunning: true,
          changesBlocked: false,
          changesBlockedReason: null,
          limits: {
            maxUploadBytes: 256 * 1024 * 1024,
            maxDownloadBytes: 512 * 1024 * 1024,
            maxTextBytes: 1024 * 1024,
            maxEntries: 2000,
          },
        }),
    )
    renderPage(`/my-servers/${id}?tab=management&section=files`)

    const files = within(screen.getByRole('table', { name: 'Files' }))
    expect(files.getByText('world/')).toBeTruthy()
    expect(files.getByText('Protected: holds credentials')).toBeTruthy()
    expect(screen.getByText(/The server is running/)).toBeTruthy()

    fireEvent.click(files.getByText('world/'))
    const world = within(screen.getByRole('table', { name: 'Files' }))
    expect(world.getByText('level.dat')).toBeTruthy()
    expect(world.getByText('2.0 KiB')).toBeTruthy()

    fireEvent.click(world.getByRole('button', { name: 'Delete' }))
    expect(hooks.deleteFile).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Delete permanently' }))
    await waitFor(() =>
      expect(hooks.deleteFile).toHaveBeenCalledWith({
        serverId: id,
        data: { root: 'minecraft-data', path: 'world/level.dat' },
      }),
    )
  })

  it('keeps the CLI subtab and explains an unavailable runtime', () => {
    hooks.details.mockReturnValue(
      query(
        details({
          containerTerminal: {
            availability: 'unavailable',
            reason: 'Start the server to use this.',
          },
        }),
      ),
    )
    renderPage(`/my-servers/${id}?tab=management`)
    expect(screen.getByText('Start the server to use this.')).toBeTruthy()
    expect(
      (
        screen.getByRole('button', {
          name: 'Open terminal',
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true)
  })

  it('enables the game console only for an available feature and streams results', async () => {
    hooks.details.mockReturnValue(
      query(
        details({
          features: [
            feature(
              'game-commands',
              'unsupported',
              'This version does not declare it.',
              {
                kind: 'console',
              },
            ),
          ],
        }),
      ),
    )
    const { unmount } = renderPage(
      `/my-servers/${id}?tab=management&section=console`,
    )
    expect(screen.getByText(/This version does not declare it/)).toBeTruthy()
    expect(
      (screen.getByLabelText('Game command') as HTMLInputElement).disabled,
    ).toBe(true)
    expect(FakeWebSocket.instances).toHaveLength(0)
    unmount()

    hooks.details.mockReturnValue(query(details()))
    renderPage(`/my-servers/${id}?tab=management&section=console`)
    const socket = FakeWebSocket.instances[0]
    expect(socket.url).toContain(`/api/my-servers/${id}/console/session`)
    socket.push({ event: 'ready', logStreaming: true })
    socket.push({ event: 'log', data: '[INFO]: Steve joined the game' })

    const input = screen.getByLabelText('Game command')
    await waitFor(() =>
      expect((input as HTMLInputElement).disabled).toBe(false),
    )
    fireEvent.change(input, { target: { value: 'list' } })
    fireEvent.submit(input)
    const sent = socket.sent[0] as { commandId: number }
    expect(socket.sent[0]).toEqual({
      action: 'command',
      command: 'list',
      commandId: expect.any(Number),
    })
    socket.push({
      event: 'result',
      commandId: sent.commandId,
      command: 'list',
      data: 'There are 1 of a max of 8 players online: Steve',
    })
    expect(screen.getByText('[INFO]: Steve joined the game')).toBeTruthy()
    expect(screen.getByText(/There are 1 of a max of 8/)).toBeTruthy()
  })

  it('keeps the definition configuration on the Config tab', () => {
    hooks.details.mockReturnValue(query(details()))
    renderPage(`/my-servers/${id}?tab=config`)
    expect(screen.getByText('Server configuration')).toBeTruthy()
    expect(screen.queryByTestId('managed-config')).toBeNull()
  })

  it('shows current resource usage and three 24-hour charts', () => {
    hooks.details.mockReturnValue(query(details()))
    renderPage(`/my-servers/${id}?tab=performance`)
    expect(screen.getByTestId('current-cpu').textContent).toContain('12.5 %')
    expect(screen.getByTestId('current-ram').textContent).toContain('512 MiB')
    expect(screen.getByTestId('current-ram').textContent).toContain('25.0 %')
    for (const metric of ['player-count', 'cpu-percent', 'memory-bytes']) {
      expect(
        screen.getByTestId(`history-${metric}`).querySelector('svg'),
      ).toBeTruthy()
    }
  })

  it('explains billing and labels backups as a mock', () => {
    hooks.details.mockReturnValue(query(details()))
    const { unmount } = renderPage(`/my-servers/${id}?tab=billing`)
    expect(
      screen.getByText('Not billed: test servers run locally.'),
    ).toBeTruthy()
    unmount()
    renderPage(`/my-servers/${id}?tab=backup`)
    expect(screen.getByText('Backups are a mock')).toBeTruthy()
  })

  it('confirms a stop before sending it with the chosen mode', async () => {
    hooks.details.mockReturnValue(query(details()))
    renderPage()

    fireEvent.click(screen.getByRole('button', { name: 'Stop…' }))
    expect(hooks.stop).not.toHaveBeenCalled()
    fireEvent.click(screen.getByLabelText(/Gracefully, after a 5-minute/))
    fireEvent.change(screen.getByPlaceholderText(/Back in a few minutes/), {
      target: { value: 'Maintenance' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Stop in 5 minutes' }))

    await waitFor(() => expect(hooks.stop).toHaveBeenCalledTimes(1))
    expect(hooks.stop).toHaveBeenCalledWith({
      serverId: id,
      data: expect.objectContaining({
        mode: 'graceful',
        warnPlayers: true,
        warningMessage: 'Maintenance',
        idempotencyKey: expect.any(String),
      }),
    })
  })
})
