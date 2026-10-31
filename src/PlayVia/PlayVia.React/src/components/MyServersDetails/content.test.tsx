import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import {
  act,
  cleanup,
  fireEvent,
  render,
  screen,
  within,
} from '@testing-library/react'
import {
  AxiosError,
  CanceledError,
  type AxiosProgressEvent,
  type AxiosResponse,
} from 'axios'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type {
  ServerDetailsDto,
  ServerOperationProgressDto,
} from '../../api/generated/models'
import {
  startContentTask,
  useContentTasksStore,
} from '../../contexts/content-tasks-store'
import { MyServersModsSection } from './MyServersModsSection'
import { MyServersWorldsSection } from './MyServersWorldsSection'

interface Pending {
  resolve: (value: unknown) => void
  reject: (error: unknown) => void
  progress?: (event: AxiosProgressEvent) => void
  signal?: AbortSignal
  body: unknown
}

const api = vi.hoisted(() => ({
  requests: [] as Pending[],
  operation: undefined as ServerOperationProgressDto | undefined,
}))

function request(
  _serverId: string,
  body: unknown,
  options?: { onUploadProgress?: (event: AxiosProgressEvent) => void },
  signal?: AbortSignal,
) {
  return new Promise((resolve, reject) => {
    api.requests.push({
      resolve,
      reject,
      progress: options?.onUploadProgress,
      signal,
      body,
    })
  })
}

vi.mock('../../api/generated/server-management/server-management', () => ({
  useGetApiMyServersServerIdWorlds: () => ({
    isPending: false,
    data: {
      feature: { key: 'world-management', availability: 'available' },
      activeWorld: 'world',
      keepsWorldNames: true,
      listingError: null,
      limits: {
        maxArchiveBytes: 1000,
        maxTotalUncompressedBytes: 5000,
        maxEntryCount: 10,
      },
      worlds: [
        { name: 'world', isActive: true, modifiedAt: null },
        { name: 'castle', isActive: false, modifiedAt: null },
        { name: 'island', isActive: false, modifiedAt: null },
      ],
    },
  }),
  useGetApiMyServersServerIdMods: () => ({
    isPending: false,
    data: {
      feature: { key: 'mod-management', availability: 'available' },
      stagedDirectory: '/data/unloaded_mods',
      active: [],
      staged: [{ name: 'sodium.jar', sizeBytes: 10, modifiedAt: null }],
      listingError: null,
      limits: {
        maxArchiveBytes: 1000,
        maxTotalUncompressedBytes: 5000,
        maxEntryCount: 10,
      },
    },
  }),
  postApiMyServersServerIdWorldsUploads: request,
  postApiMyServersServerIdWorldsActivate: request,
  postApiMyServersServerIdModsUploads: request,
  postApiMyServersServerIdModsActivate: request,
  postApiMyServersServerIdModsDeactivate: request,
  postApiMyServersServerIdModsDelete: request,
  postApiMyServersServerIdWorldsDelete: request,
}))

vi.mock('../../api/generated/my-servers/my-servers', () => ({
  getGetApiMyServersQueryKey: () => ['/api/my-servers'],
  useGetApiMyServersServerIdOperationsOperationId: (
    _serverId: string,
    operationId: string,
  ) => ({
    data: operationId ? api.operation : undefined,
    isError: false,
  }),
}))

afterEach(cleanup)

const id = '0199ef20-0000-7000-8000-0000000000bb'

function details(): ServerDetailsDto {
  return {
    server: {
      id,
      name: 'Alpha',
      runtimeState: 'stopped',
      currentOperation: null,
    },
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

function operation(
  status: ServerOperationProgressDto['status'],
  message: string,
): ServerOperationProgressDto {
  return {
    operationId: 'op-1',
    type: 'manageWorlds',
    status,
    stage: 'applyingFileChanges',
    stageCode: 'applying_file_changes',
    message,
    steps: [],
    errorCode: status === 'failed' ? 'content_conflict' : null,
    errorMessage:
      status === 'failed' ? 'A world named castle already exists.' : null,
    issues: [],
    createdAt: '2026-10-30T00:00:00Z',
    startedAt: null,
    updatedAt: '2026-10-30T00:00:00Z',
    completedAt: null,
  }
}

function renderWorlds() {
  return render(
    <QueryClientProvider client={new QueryClient()}>
      <MyServersWorldsSection details={details()} />
    </QueryClientProvider>,
  )
}

function uploadWorld(name: string) {
  fireEvent.change(screen.getByPlaceholderText('castle'), {
    target: { value: name },
  })
  fireEvent.change(screen.getByLabelText(/Upload a world/), {
    target: { files: [new File(['zip'], 'castle.zip')] },
  })
  fireEvent.click(screen.getByRole('button', { name: 'Upload and validate' }))
}

// Disabled while a request of the server is in progress.
const makeActive = () =>
  screen.getAllByRole('button', {
    name: 'Make active…',
  })[0] as HTMLButtonElement

describe('world and mod requests', () => {
  beforeEach(() => {
    api.requests.length = 0
    api.operation = undefined
    useContentTasksStore.setState({ tasks: {} })
  })

  it('shows an upload from the first byte until the staging operation finished', async () => {
    const view = renderWorlds()
    uploadWorld('fortress')

    expect(api.requests).toHaveLength(1)
    expect(api.requests[0].body).toMatchObject({ name: 'fortress' })
    expect(screen.getByRole('status').textContent).toContain('uploading')
    expect(makeActive().disabled).toBe(true)

    act(() => api.requests[0].progress?.({ loaded: 50, total: 100 } as never))
    expect(screen.getByRole('progressbar').getAttribute('aria-valuenow')).toBe(
      '50',
    )

    // Every byte arrived; the API is still inspecting and validating.
    act(() => api.requests[0].progress?.({ loaded: 100, total: 100 } as never))
    expect(screen.getByRole('status').textContent).toContain(
      'inspecting, extracting and validating',
    )
    expect(makeActive().disabled).toBe(true)

    // Accepted: the operation's own progress is shown and still blocks new requests.
    api.operation = operation(
      'running',
      'Copying the world into the staging folder',
    )
    await act(async () =>
      api.requests[0].resolve({
        operation: { operationId: 'op-1' },
        files: [],
        notes: [],
      }),
    )
    expect(
      screen.getByText('Copying the world into the staging folder'),
    ).toBeTruthy()
    expect(makeActive().disabled).toBe(true)

    api.operation = operation('succeeded', 'Done')
    view.rerender(
      <QueryClientProvider client={new QueryClient()}>
        <MyServersWorldsSection details={details()} />
      </QueryClientProvider>,
    )
    expect(screen.getByRole('status').textContent).toContain(
      'The world "fortress" was uploaded, validated and staged.',
    )
    expect(makeActive().disabled).toBe(false)
    fireEvent.click(screen.getByRole('button', { name: 'Dismiss' }))
    expect(screen.queryByRole('status')).toBeNull()
  })

  it('reports a failed operation and a rejected request, and ends the loading state', async () => {
    const view = renderWorlds()
    uploadWorld('fortress')
    api.operation = operation('failed', 'Staging the world')
    await act(async () =>
      api.requests[0].resolve({
        operation: { operationId: 'op-1' },
        notes: [],
      }),
    )
    view.rerender(
      <QueryClientProvider client={new QueryClient()}>
        <MyServersWorldsSection details={details()} />
      </QueryClientProvider>,
    )
    expect(screen.getByRole('alert').textContent).toContain(
      'A world named castle already exists.',
    )
    expect(makeActive().disabled).toBe(false)

    fireEvent.click(screen.getByRole('button', { name: 'Dismiss' }))
    uploadWorld('fortress')
    await act(async () =>
      api.requests[1].reject(
        new AxiosError('Conflict', 'ERR_BAD_REQUEST', undefined, undefined, {
          status: 409,
          data: {
            detail: 'Another operation is already in progress for this server.',
          },
        } as AxiosResponse),
      ),
    )
    expect(screen.getByRole('alert').textContent).toContain(
      'Another operation is already in progress for this server.',
    )
    expect(makeActive().disabled).toBe(false)
  })

  it('cancels an upload that is still being sent', async () => {
    renderWorlds()
    uploadWorld('fortress')
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(api.requests[0].signal?.aborted).toBe(true)
    await act(async () => api.requests[0].reject(new CanceledError()))
    expect(screen.getByRole('status').textContent).toContain('was cancelled')
    expect(makeActive().disabled).toBe(false)
  })

  it('never sends a second request of the same server while one is being sent', () => {
    const send = vi.fn(() => new Promise<{ operationId: string }>(() => {}))
    const options = {
      kind: 'mods' as const,
      title: 'Uploading mods.zip',
      successMessage: 'Staged.',
      failure: 'Rejected.',
      send,
    }
    expect(startContentTask(id, options)).toBe(true)
    expect(startContentTask(id, options)).toBe(false)
    expect(send).toHaveBeenCalledTimes(1)
  })

  it('keeps the replaced world under the name the owner chooses', async () => {
    renderWorlds()
    fireEvent.click(screen.getAllByRole('button', { name: 'Make active…' })[0])
    const dialog = screen.getByRole('dialog')
    const keepAs = within(dialog).getByLabelText('Keep the current world as')
    expect((keepAs as HTMLInputElement).value).toBe('world')
    const confirm = within(dialog).getByRole('button', {
      name: 'Replace the active world',
    }) as HTMLButtonElement

    fireEvent.change(keepAs, { target: { value: 'castle' } })
    expect(dialog.textContent).toContain(
      'other than the world that replaces it',
    )
    expect(confirm.disabled).toBe(true)
    fireEvent.change(keepAs, { target: { value: 'island' } })
    expect(dialog.textContent).toContain('already contains "island"')
    fireEvent.change(keepAs, { target: { value: '../escape' } })
    expect(confirm.disabled).toBe(true)

    fireEvent.change(keepAs, { target: { value: 'overworld-2025' } })
    expect(confirm.disabled).toBe(false)
    fireEvent.click(within(dialog).getByRole('checkbox'))
    fireEvent.click(confirm)

    expect(api.requests[0].body).toMatchObject({
      name: 'castle',
      confirmReplace: true,
      previousWorldName: 'overworld-2025',
      backup: { backupRequested: true, proceedWithoutBackup: false },
    })
    expect(screen.getByRole('status').textContent).toContain(
      'Making "castle" the active world',
    )
    expect(makeActive().disabled).toBe(true)
  })

  it('shows a world request in progress on the mods section and blocks it', () => {
    startContentTask(id, {
      kind: 'worlds',
      title: 'Making "castle" the active world',
      successMessage: 'Done.',
      failure: 'Rejected.',
      send: () => new Promise(() => {}),
    })
    render(
      <QueryClientProvider client={new QueryClient()}>
        <MyServersModsSection details={details()} />
      </QueryClientProvider>,
    )
    expect(screen.getByRole('status').textContent).toContain(
      'A world request of this server is in progress',
    )
    expect(
      (screen.getByRole('button', { name: 'Activate…' }) as HTMLButtonElement)
        .disabled,
    ).toBe(true)
  })

  it('deletes a staged world or mod only after confirmation', () => {
    renderWorlds()
    fireEvent.click(screen.getByRole('button', { name: 'Delete castle' }))
    expect(screen.queryByRole('button', { name: 'Delete world' })).toBeNull()
    const dialog = screen.getByRole('dialog')
    expect(dialog.textContent).toContain('cannot be undone')
    fireEvent.click(
      within(dialog).getByRole('button', { name: 'Delete permanently' }),
    )
    expect(api.requests[0].body).toMatchObject({
      name: 'castle',
      confirmDelete: true,
    })
    expect(screen.getByRole('status').textContent).toContain(
      'Deleting the world "castle"',
    )

    cleanup()
    useContentTasksStore.setState({ tasks: {} })
    render(
      <QueryClientProvider client={new QueryClient()}>
        <MyServersModsSection details={details()} />
      </QueryClientProvider>,
    )
    fireEvent.click(screen.getByRole('button', { name: 'Delete sodium.jar' }))
    fireEvent.click(
      within(screen.getByRole('dialog')).getByRole('button', {
        name: 'Delete permanently',
      }),
    )
    expect(api.requests[1].body).toMatchObject({
      name: 'sodium.jar',
      confirmDelete: true,
    })
  })
})
