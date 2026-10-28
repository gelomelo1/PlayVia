import { useCallback, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { useNavigate, useSearchParams } from 'react-router'
import {
  useDeleteApiMyServersServerId,
  useGetApiMyServers,
  usePostApiMyServersServerIdStart,
  usePostApiMyServersServerIdStop,
} from '../api/generated/my-servers/my-servers'
import {
  getGetApiMyServersDraftsQueryKey,
  useDeleteApiMyServersDraftsDraftId,
  useGetApiMyServersDrafts,
  usePostApiMyServersDraftsDraftIdLaunch,
} from '../api/generated/server-drafts/server-drafts'
import { usePostApiMyServersServerIdRestart } from '../api/generated/server-management/server-management'
import type {
  ServerCardDto,
  ServerDraftDto,
  ServerShutdownRequest,
} from '../api/generated/models'
import {
  ShutdownDialog,
  type ShutdownKind,
} from '../components/MyServersDetails/ShutdownDialog'
import { InlineAlert } from '../components/Common/InlineAlert'
import { NotFoundMessage } from '../components/Common/NotFoundMessage'
import { RefreshButton } from '../components/Common/RefreshButton'
import { MyServersDraftListSection } from '../components/MyServers/MyServersDraftListSection'
import { MyServersPageHeaderSection } from '../components/MyServers/MyServersPageHeaderSection'
import { MyServersServerListSection } from '../components/MyServers/MyServersServerListSection'
import { MyServersSkeleton } from '../components/MyServers/MyServersSkeleton'
import { MyServersSummaryStatsSection } from '../components/MyServers/MyServersSummaryStatsSection'
import {
  MyServersTabs,
  type MyServersTab,
} from '../components/MyServers/MyServersTabs'
import { RefreshIntervalSelect } from '../components/MyServers/RefreshIntervalSelect'
import type { ServerAction } from '../components/MyServers/ServerCard'
import type { DraftAction } from '../components/MyServers/ServerDraftCard'
import { usePreferencesStore } from '../contexts/preferences-store'
import { getCreateServerPath } from '../hooks/use-create-server-navigation'
import { usePollingRefresh } from '../hooks/use-polling-refresh'
import { createIdempotencyKey, getApiProblem } from '../utils/api-problem'
import { formatDateTime } from '../utils/format'

const ACTION_LABELS: Record<ServerAction, string> = {
  start: 'Starting',
  stop: 'Stopping',
  restart: 'Restarting',
  delete: 'Deleting',
}

export function MyServersPage() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [searchParams, setSearchParams] = useSearchParams()
  const tab: MyServersTab =
    searchParams.get('tab') === 'drafts' ? 'drafts' : 'servers'
  const refreshIntervalSeconds = usePreferencesStore(
    (state) => state.serverRefreshIntervalSeconds,
  )
  const setRefreshIntervalSeconds = usePreferencesStore(
    (state) => state.setServerRefreshIntervalSeconds,
  )

  const overview = useGetApiMyServers({
    query: { retry: false, staleTime: 0 },
  })
  const drafts = useGetApiMyServersDrafts({ query: { staleTime: 0 } })
  const { refetch: refetchOverview } = overview
  const refreshOverview = useCallback(
    () => refetchOverview({ cancelRefetch: false }),
    [refetchOverview],
  )
  const polling = usePollingRefresh({
    intervalMs: refreshIntervalSeconds * 1000,
    refresh: refreshOverview,
    enabled: tab === 'servers' && !overview.isPending,
    lastUpdatedAt: Math.max(overview.dataUpdatedAt, overview.errorUpdatedAt),
  })
  const isRefreshing =
    polling.isRefreshing || (overview.isFetching && !overview.isPending)

  const [pendingServerActions, setPendingServerActions] = useState<
    Record<string, ServerAction | undefined>
  >({})
  const [pendingDraftActions, setPendingDraftActions] = useState<
    Record<string, DraftAction | undefined>
  >({})
  const [notice, setNotice] = useState<{
    tone: 'error' | 'success'
    message: string
  } | null>(null)

  const [shutdown, setShutdown] = useState<{
    server: ServerCardDto
    kind: ShutdownKind
  } | null>(null)
  const startServer = usePostApiMyServersServerIdStart()
  const restartServer = usePostApiMyServersServerIdRestart()
  const stopServer = usePostApiMyServersServerIdStop()
  const deleteServer = useDeleteApiMyServersServerId()
  const launchDraft = usePostApiMyServersDraftsDraftIdLaunch()
  const deleteDraft = useDeleteApiMyServersDraftsDraftId()

  const selectTab = (next: MyServersTab) => {
    setSearchParams(next === 'servers' ? {} : { tab: next }, { replace: true })
  }

  const handleServerAction = async (
    server: ServerCardDto,
    action: ServerAction,
    shutdownRequest?: ServerShutdownRequest,
  ) => {
    if (pendingServerActions[server.id]) return
    // Stop and restart are disruptive: they are confirmed in a dialog first.
    if ((action === 'stop' || action === 'restart') && !shutdownRequest) {
      setShutdown({ server, kind: action })
      return
    }
    setPendingServerActions((current) => ({ ...current, [server.id]: action }))
    setNotice(null)
    const idempotencyKey = createIdempotencyKey()
    try {
      if (action === 'start') {
        await startServer.mutateAsync({
          serverId: server.id,
          data: { idempotencyKey },
        })
      } else if (action === 'stop') {
        await stopServer.mutateAsync({
          serverId: server.id,
          data: { ...shutdownRequest, idempotencyKey },
        })
      } else if (action === 'restart') {
        await restartServer.mutateAsync({
          serverId: server.id,
          data: { ...shutdownRequest, idempotencyKey },
        })
      } else {
        await deleteServer.mutateAsync({
          serverId: server.id,
          params: { idempotencyKey },
        })
      }
    } catch (error) {
      const problem = getApiProblem(
        error,
        'The request could not be completed.',
      )
      setNotice({
        tone: 'error',
        message: `${ACTION_LABELS[action]} "${server.name}" failed: ${problem.message}`,
      })
    } finally {
      setPendingServerActions((current) => ({
        ...current,
        [server.id]: undefined,
      }))
      polling.refreshNow()
    }
  }

  const handleDraftAction = async (
    draft: ServerDraftDto,
    action: DraftAction,
  ) => {
    if (action === 'resume') {
      const path = getCreateServerPath({
        gameId: draft.game.id,
        serverDefinitionId: draft.definition.id,
        versionId: draft.isLaunchable ? draft.definition.versionId : undefined,
      })
      navigate(`${path}?draft=${draft.id}`)
      return
    }

    if (pendingDraftActions[draft.id]) return
    setPendingDraftActions((current) => ({ ...current, [draft.id]: action }))
    setNotice(null)
    try {
      if (action === 'launch') {
        await launchDraft.mutateAsync({
          draftId: draft.id,
          data: { idempotencyKey: createIdempotencyKey() },
        })
        setNotice({
          tone: 'success',
          message: `Server creation has started for "${draft.name}". Its progress is shown on its server card.`,
        })
        selectTab('servers')
        polling.refreshNow()
      } else {
        await deleteDraft.mutateAsync({ draftId: draft.id })
      }
    } catch (error) {
      const problem = getApiProblem(
        error,
        'The request could not be completed.',
      )
      const details = problem.issues
        .filter((issue) => issue.message !== problem.message)
        .map((issue) => issue.message)
      setNotice({
        tone: 'error',
        message:
          action === 'launch'
            ? `"${draft.name}" could not be launched: ${[problem.message, ...details].join(' ')} Resume editing to fix it.`
            : `"${draft.name}" could not be deleted: ${problem.message}`,
      })
    } finally {
      setPendingDraftActions((current) => ({
        ...current,
        [draft.id]: undefined,
      }))
      void queryClient.invalidateQueries({
        queryKey: getGetApiMyServersDraftsQueryKey(),
      })
    }
  }

  const data = overview.data

  return (
    <div className="flex-1 max-w-screen-2xl mx-auto w-full px-4 sm:px-6 py-6">
      <MyServersPageHeaderSection
        totalServers={data?.summary.totalServers ?? null}
        runningServers={data?.summary.runningServers ?? null}
        actions={
          tab === 'servers' &&
          data && (
            <>
              <RefreshIntervalSelect
                value={refreshIntervalSeconds}
                onChange={setRefreshIntervalSeconds}
              />
              <RefreshButton
                isRefreshing={isRefreshing}
                secondsUntilRefresh={polling.secondsUntilRefresh}
                onRefresh={polling.refreshNow}
              />
            </>
          )
        }
      />
      <MyServersTabs
        active={tab}
        onChange={selectTab}
        draftCount={drafts.data?.length}
      />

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

      {tab === 'servers' ? (
        <section
          id="my-servers-panel-servers"
          role="tabpanel"
          aria-labelledby="my-servers-tab-servers"
        >
          {overview.isPending ? (
            <MyServersSkeleton />
          ) : !data ? (
            <NotFoundMessage
              title="Unable to load your servers"
              message="There was a problem retrieving your servers. Try again in a moment."
              onBack={() => navigate('/games')}
              onRetry={polling.refreshNow}
              retrying={isRefreshing}
            />
          ) : (
            <>
              {overview.isError && (
                <div className="mb-4">
                  <InlineAlert
                    tone="error"
                    title="Refreshing failed"
                    action={
                      <button
                        type="button"
                        onClick={polling.refreshNow}
                        disabled={isRefreshing}
                        className="rounded-md border border-status-error/40 px-3 py-1.5 text-xs font-semibold hover:bg-status-error/10 disabled:opacity-60"
                      >
                        Retry now
                      </button>
                    }
                  >
                    Showing data from {formatDateTime(data.generatedAt)}.
                    PlayVia will try again automatically.
                  </InlineAlert>
                </div>
              )}
              <MyServersSummaryStatsSection summary={data.summary} />
              <MyServersServerListSection
                servers={data.servers}
                pendingActions={pendingServerActions}
                onAction={(server, action) =>
                  void handleServerAction(server, action)
                }
              />
            </>
          )}
        </section>
      ) : (
        <section
          id="my-servers-panel-drafts"
          role="tabpanel"
          aria-labelledby="my-servers-tab-drafts"
        >
          <MyServersDraftListSection
            drafts={drafts.data}
            isLoading={drafts.isPending}
            isError={drafts.isError}
            isRetrying={drafts.isFetching}
            onRetry={() => void drafts.refetch()}
            pendingActions={pendingDraftActions}
            onAction={(draft, action) => void handleDraftAction(draft, action)}
          />
        </section>
      )}

      <ShutdownDialog
        kind={shutdown?.kind ?? null}
        serverName={shutdown?.server.name ?? ''}
        onClose={() => setShutdown(null)}
        onConfirm={(kind, request) => {
          const target = shutdown?.server
          setShutdown(null)
          if (target) void handleServerAction(target, kind, request)
        }}
      />
    </div>
  )
}
