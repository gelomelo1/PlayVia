import { isCancel, type AxiosProgressEvent } from 'axios'
import { create } from 'zustand'
import { describeProblem } from '../utils/server-content'

export type ContentKind = 'mods' | 'worlds'

/**
 * - sending: the request (and an uploaded file) is being sent.
 * - processing: every byte arrived; the API inspects, extracts and validates
 *   the archive before it answers.
 * - accepted: the API started an operation; its own progress follows.
 * - rejected / cancelled: the request ended without an operation.
 */
export type ContentTaskPhase =
  'sending' | 'processing' | 'accepted' | 'rejected' | 'cancelled'

/** One mod or world request of a server, from the click until its operation ends. */
export interface ContentTask {
  kind: ContentKind
  /** What is happening, e.g. 'Uploading castle.zip'. */
  title: string
  /** The uploaded file; null for requests without one. */
  fileName: string | null
  phase: ContentTaskPhase
  sentBytes: number
  totalBytes: number | null
  operationId: string | null
  /** Shown when the accepted operation succeeds. */
  successMessage: string
  /** Remarks from the validation, e.g. about mod compatibility. */
  notes: string[]
  error: string | null
  controller: AbortController
}

export interface ContentTaskRequest {
  signal: AbortSignal
  onUploadProgress: (event: AxiosProgressEvent) => void
}

export interface StartContentTask {
  kind: ContentKind
  title: string
  fileName?: string | null
  successMessage: string
  /** The message when the API rejects the request without details. */
  failure: string
  send: (
    request: ContentTaskRequest,
  ) => Promise<{ operationId: string; notes?: string[] }>
}

interface ContentTasksState {
  /** At most one per server: a server runs one operation at a time. */
  tasks: Record<string, ContentTask>
}

export const useContentTasksStore = create<ContentTasksState>()(() => ({
  tasks: {},
}))

/** Changes a task only while it is still the server's current one. */
function patch(
  serverId: string,
  controller: AbortController,
  changes: Partial<ContentTask>,
) {
  useContentTasksStore.setState((state) => {
    const task = state.tasks[serverId]
    if (task?.controller !== controller) return state
    return { tasks: { ...state.tasks, [serverId]: { ...task, ...changes } } }
  })
}

export function isSending(task: ContentTask | null | undefined) {
  return task?.phase === 'sending' || task?.phase === 'processing'
}

/**
 * Sends a mod or world request and keeps its state outside the component,
 * so it survives switching tabs. Returns false (and sends nothing) while
 * another request of the server is still being sent; the caller also blocks
 * new requests while an accepted operation runs.
 */
export function startContentTask(
  serverId: string,
  options: StartContentTask,
): boolean {
  if (isSending(useContentTasksStore.getState().tasks[serverId])) return false
  const controller = new AbortController()
  useContentTasksStore.setState((state) => ({
    tasks: {
      ...state.tasks,
      [serverId]: {
        kind: options.kind,
        title: options.title,
        fileName: options.fileName ?? null,
        phase: 'sending',
        sentBytes: 0,
        totalBytes: null,
        operationId: null,
        successMessage: options.successMessage,
        notes: [],
        error: null,
        controller,
      },
    },
  }))

  void options
    .send({
      signal: controller.signal,
      onUploadProgress: (event) => {
        const total = event.total ?? null
        patch(serverId, controller, {
          sentBytes: event.loaded,
          totalBytes: total,
          phase:
            total !== null && event.loaded >= total ? 'processing' : 'sending',
        })
      },
    })
    .then(
      (accepted) =>
        patch(serverId, controller, {
          phase: 'accepted',
          operationId: accepted.operationId,
          notes: accepted.notes ?? [],
        }),
      (error: unknown) =>
        patch(
          serverId,
          controller,
          isCancel(error)
            ? { phase: 'cancelled' }
            : {
                phase: 'rejected',
                error: describeProblem(error, options.failure),
              },
        ),
    )
  return true
}

/** Stops sending; an operation the API already started is not affected. */
export function cancelContentTask(serverId: string) {
  const task = useContentTasksStore.getState().tasks[serverId]
  if (isSending(task)) task?.controller.abort()
}

export function dismissContentTask(serverId: string) {
  useContentTasksStore.setState((state) => {
    const { [serverId]: removed, ...rest } = state.tasks
    return removed && !isSending(removed) ? { tasks: rest } : state
  })
}
