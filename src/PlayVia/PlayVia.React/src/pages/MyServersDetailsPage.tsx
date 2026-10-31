import { useCallback, useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { isAxiosError } from 'axios'
import { useNavigate, useParams, useSearchParams } from 'react-router'
import { usePostApiMyServersServerIdStart } from '../api/generated/my-servers/my-servers'
import { usePostApiMyServersServerIdStop } from '../api/generated/my-servers/my-servers'
import {
  useGetApiMyServersServerIdDetails,
  usePostApiMyServersServerIdMaintenanceStart,
  usePostApiMyServersServerIdMaintenanceStop,
  usePostApiMyServersServerIdOperationsOperationIdCancel,
  usePostApiMyServersServerIdRestart,
} from '../api/generated/server-management/server-management'
import type { ServerShutdownRequest } from '../api/generated/models'
import { InlineAlert } from '../components/Common/InlineAlert'
import { NotFoundMessage } from '../components/Common/NotFoundMessage'
import { MyServersBackupsSection } from '../components/MyServersDetails/MyServersBackupsSection'
import { MyServersBillingSection } from '../components/MyServersDetails/MyServersBillingSection'
import { MyServersConfigSection } from '../components/MyServersDetails/MyServersConfigSection'
import { MyServersDetailsTabs } from '../components/MyServersDetails/MyServersDetailsTabs'
import { MyServersDetailsSkeleton } from '../components/MyServersDetails/MyServersDetailsSkeleton'
import { MyServersGeneralSection } from '../components/MyServersDetails/MyServersGeneralSection'
import { MaintenanceDialog } from '../components/MyServersDetails/MaintenanceDialog'
import { MyServersHeaderSection } from '../components/MyServersDetails/MyServersHeaderSection'
import { MyServersManagementSection } from '../components/MyServersDetails/MyServersManagementSection'
import { MyServersPerformanceSection } from '../components/MyServersDetails/MyServersPerformanceSection'
import {
  ShutdownDialog,
  type ShutdownKind,
} from '../components/MyServersDetails/ShutdownDialog'
import { UUID_PATTERN } from '../constants/guid-regex'
import {
  isDetailsTab,
  isManagementTab,
  type DetailsTab,
  type ManagementTab,
} from '../constants/server-details-tabs'
import { usePreferencesStore } from '../contexts/preferences-store'
import { usePollingRefresh } from '../hooks/use-polling-refresh'
import { createIdempotencyKey, getApiProblem } from '../utils/api-problem'
import type { DetailsNotice } from '../types/server-details'
import { formatDateTime } from '../utils/format'
import {
  invalidateServerQueries,
  refreshServerQueries,
} from '../utils/server-queries'

// While an operation runs, progress is refreshed more often than the preference.
const OPERATION_REFRESH_SECONDS = 5

export function MyServersDetailsPage() {
  const { serverId = '' } = useParams<{ serverId: string }>()
  const validId = UUID_PATTERN.test(serverId)
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [searchParams, setSearchParams] = useSearchParams()
  const requestedTab = searchParams.get('tab')
  const tab: DetailsTab = isDetailsTab(requestedTab) ? requestedTab : 'general'
  const requestedSection = searchParams.get('section')
  const section: ManagementTab = isManagementTab(requestedSection)
    ? requestedSection
    : 'cli'
  const preferredSeconds = usePreferencesStore(
    (state) => state.serverRefreshIntervalSeconds,
  )

  const details = useGetApiMyServersServerIdDetails(serverId, {
    query: { enabled: validId, retry: false, staleTime: 0 },
  })
  const data = details.data
  const currentOperation = data?.server.currentOperation ?? null
  const intervalSeconds = currentOperation
    ? Math.min(OPERATION_REFRESH_SECONDS, preferredSeconds)
    : preferredSeconds

  const refresh = useCallback(
    () => refreshServerQueries(queryClient, serverId),
    [queryClient, serverId],
  )
  const polling = usePollingRefresh({
    intervalMs: intervalSeconds * 1000,
    refresh,
    enabled: validId && data !== undefined,
    lastUpdatedAt: Math.max(details.dataUpdatedAt, details.errorUpdatedAt),
  })
  const refreshEverything = useCallback(() => {
    void invalidateServerQueries(queryClient, serverId)
    polling.refreshNow()
  }, [polling, queryClient, serverId])

  // When an operation finishes, everything it may have changed is reloaded.
  const previousOperation = useRef<string | null>(null)
  useEffect(() => {
    const id = currentOperation?.operationId ?? null
    if (previousOperation.current && previousOperation.current !== id) {
      void invalidateServerQueries(queryClient, serverId)
    }
    previousOperation.current = id
  }, [currentOperation?.operationId, queryClient, serverId])

  const [notice, setNotice] = useState<DetailsNotice | null>(null)
  const [shutdown, setShutdown] = useState<ShutdownKind | null>(null)
  const start = usePostApiMyServersServerIdStart()
  const stop = usePostApiMyServersServerIdStop()
  const restart = usePostApiMyServersServerIdRestart()
  const cancel = usePostApiMyServersServerIdOperationsOperationIdCancel()
  const startMaintenance = usePostApiMyServersServerIdMaintenanceStart()
  const stopMaintenance = usePostApiMyServersServerIdMaintenanceStop()
  const [confirmMaintenance, setConfirmMaintenance] = useState(false)
  const busy =
    start.isPending ||
    stop.isPending ||
    restart.isPending ||
    cancel.isPending ||
    startMaintenance.isPending ||
    stopMaintenance.isPending

  const report = useCallback(
    async (action: () => Promise<unknown>, failure: string) => {
      setNotice(null)
      try {
        await action()
      } catch (error) {
        const problem = getApiProblem(
          error,
          'The request could not be completed.',
        )
        setNotice({ tone: 'error', message: `${failure}: ${problem.message}` })
      } finally {
        await invalidateServerQueries(queryClient, serverId)
      }
    },
    [queryClient, serverId],
  )

  const handleShutdown = (
    kind: ShutdownKind,
    request: ServerShutdownRequest,
  ) => {
    setShutdown(null)
    const data = { ...request, idempotencyKey: createIdempotencyKey() }
    void report(
      () =>
        kind === 'stop'
          ? stop.mutateAsync({ serverId, data })
          : restart.mutateAsync({ serverId, data }),
      kind === 'stop' ? 'Stopping failed' : 'Restarting failed',
    )
  }

  if (!validId) {
    return (
      <NotFoundMessage
        title="Server not found"
        message="The server address is invalid."
        onBack={() => navigate('/my-servers')}
      />
    )
  }

  if (details.isPending) {
    return <MyServersDetailsSkeleton />
  }

  if (!data) {
    const missing =
      isAxiosError(details.error) && details.error.response?.status === 404
    return (
      <NotFoundMessage
        title={missing ? 'Server not found' : 'Unable to load the server'}
        message={
          missing
            ? 'This server does not exist, was deleted, or belongs to another account.'
            : 'There was a problem retrieving this server. Try again in a moment.'
        }
        onBack={() => navigate('/my-servers')}
        onRetry={missing ? undefined : polling.refreshNow}
        retrying={details.isFetching}
      />
    )
  }

  const selectTab = (next: DetailsTab) =>
    setSearchParams(next === 'general' ? {} : { tab: next }, { replace: true })
  const selectSection = (next: ManagementTab) =>
    setSearchParams({ tab: 'management', section: next }, { replace: true })

  return (
    <div className="mx-auto flex w-full max-w-screen-xl flex-1 flex-col px-4 py-6 sm:px-6">
      <MyServersHeaderSection
        details={data}
        busy={busy}
        isRefreshing={
          polling.isRefreshing || (details.isFetching && !details.isPending)
        }
        secondsUntilRefresh={polling.secondsUntilRefresh}
        lastUpdatedAt={details.dataUpdatedAt}
        onRefresh={refreshEverything}
        onBack={() => navigate('/my-servers')}
        onStart={() =>
          void report(
            () =>
              start.mutateAsync({
                serverId,
                data: { idempotencyKey: createIdempotencyKey() },
              }),
            'Starting failed',
          )
        }
        onStop={() => setShutdown('stop')}
        onRestart={() => setShutdown('restart')}
        onStartMaintenance={() => setConfirmMaintenance(true)}
        onStopMaintenance={() =>
          void report(
            () =>
              stopMaintenance.mutateAsync({
                serverId,
                data: { idempotencyKey: createIdempotencyKey() },
              }),
            'Ending maintenance mode failed',
          )
        }
        onCancelOperation={(operationId) =>
          void report(
            () => cancel.mutateAsync({ serverId, operationId }),
            'Cancelling failed',
          )
        }
      />

      {details.isError && (
        <div className="mb-4">
          <InlineAlert tone="error" title="Refreshing failed">
            Showing data from {formatDateTime(data.generatedAt)}. PlayVia will
            try again automatically.
          </InlineAlert>
        </div>
      )}

      {notice && (
        <div className="mb-4">
          <InlineAlert
            tone={notice.tone}
            action={
              <button
                type="button"
                onClick={() => setNotice(null)}
                className="text-xs font-medium underline-offset-2 hover:underline"
              >
                Dismiss
              </button>
            }
          >
            {notice.message}
          </InlineAlert>
        </div>
      )}

      <MyServersDetailsTabs active={tab} onChange={selectTab} />

      <section
        id={`server-panel-${tab}`}
        role="tabpanel"
        aria-labelledby={`server-tab-${tab}`}
        className="min-w-0"
      >
        {tab === 'general' && <MyServersGeneralSection details={data} />}
        {tab === 'performance' && (
          <MyServersPerformanceSection details={data} />
        )}
        {tab === 'billing' && (
          <MyServersBillingSection hosting={data.hosting} />
        )}
        {tab === 'backup' && <MyServersBackupsSection serverId={serverId} />}
        {tab === 'config' && (
          <MyServersConfigSection
            details={data}
            busy={data.server.currentOperation !== null}
            onNotice={setNotice}
          />
        )}
        {tab === 'management' && (
          <MyServersManagementSection
            details={data}
            active={section}
            onChange={selectSection}
            onNotice={setNotice}
            onOpenConfig={() => selectTab('config')}
          />
        )}
      </section>

      <ShutdownDialog
        kind={shutdown}
        serverName={data.server.name}
        actions={data.actions}
        busy={busy}
        onConfirm={handleShutdown}
        onClose={() => setShutdown(null)}
      />
      <MaintenanceDialog
        open={confirmMaintenance}
        serverName={data.server.name}
        busy={busy}
        onClose={() => setConfirmMaintenance(false)}
        onConfirm={() => {
          setConfirmMaintenance(false)
          void report(async () => {
            await startMaintenance.mutateAsync({
              serverId,
              data: { idempotencyKey: createIdempotencyKey() },
            })
            // The terminal is what maintenance mode is for.
            selectSection('cli')
          }, 'Starting maintenance mode failed')
        }}
      />
    </div>
  )
}
