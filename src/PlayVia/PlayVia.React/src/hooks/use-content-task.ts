import { useGetApiMyServersServerIdOperationsOperationId } from '../api/generated/my-servers/my-servers'
import type { ServerOperationProgressDto } from '../api/generated/models'
import {
  isSending,
  useContentTasksStore,
} from '../contexts/content-tasks-store'

const OPERATION_POLL_MS = 1000

function isFinished(operation: ServerOperationProgressDto | undefined) {
  return (
    operation !== undefined &&
    operation.status !== 'pending' &&
    operation.status !== 'running'
  )
}

/**
 * The server's current mod or world request together with the backend
 * progress of the operation it started. `active` stays true from the click
 * until that operation finished, so new requests can be blocked meanwhile.
 */
export function useContentTask(serverId: string) {
  const task = useContentTasksStore((state) => state.tasks[serverId] ?? null)
  const operationId = task?.phase === 'accepted' ? (task.operationId ?? '') : ''
  const query = useGetApiMyServersServerIdOperationsOperationId(
    serverId,
    operationId,
    {
      query: {
        enabled: operationId !== '',
        staleTime: 0,
        retry: 2,
        refetchInterval: (current) =>
          isFinished(current.state.data) ? false : OPERATION_POLL_MS,
      },
    },
  )
  const operation = operationId !== '' ? (query.data ?? null) : null
  const finished = isFinished(operation ?? undefined)
  // The progress could not be read (for example the server was deleted);
  // the server's own status shows what happened.
  const lost = operationId !== '' && operation === null && query.isError
  const active =
    task !== null &&
    (isSending(task) || (task.phase === 'accepted' && !finished && !lost))
  return { task, operation, finished, lost, active }
}
