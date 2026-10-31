import { useMemo, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  useGetApiMyServersServerIdConfiguration,
  usePutApiMyServersServerIdConfiguration,
} from '../../api/generated/server-management/server-management'
import type {
  BackupDecision,
  ServerDetailsDto,
  ServerRestartOptions,
} from '../../api/generated/models'
import { mapConfigurationFields } from '../../contexts/create-server-wizard-context'
import type { DetailsNotice } from '../../types/server-details'
import type { ConfigField } from '../../types/config-field'
import { useRestartChoice } from '../../hooks/use-restart-choice'
import { createIdempotencyKey, getApiProblem } from '../../utils/api-problem'
import { validateConfigField } from '../../utils/config-field-validation'
import { invalidateServerQueries } from '../../utils/server-queries'
import ConfigurationField from '../Common/ConfigurationField'
import { BackupDecisionDialog } from './BackupDecisionDialog'
import { FeatureNotice } from './FeatureNotice'
import { ShutdownDialog } from './ShutdownDialog'

/**
 * The Config tab: the definition version's declared configuration fields and
 * their save-and-apply workflow. Adapter features that act on the running
 * game (whitelist, operators, mods...) are under Management, Managed Config.
 */
export function MyServersConfigSection({
  details,
  busy,
  onNotice,
}: {
  details: ServerDetailsDto
  busy: boolean
  onNotice: (notice: DetailsNotice) => void
}) {
  const serverId = details.server.id
  const queryClient = useQueryClient()
  const restart = useRestartChoice()
  const configuration = useGetApiMyServersServerIdConfiguration(serverId, {
    query: { staleTime: 0, retry: false },
  })
  const save = usePutApiMyServersServerIdConfiguration()
  const [edits, setEdits] = useState<Record<string, ConfigField['value']>>({})
  const [confirming, setConfirming] = useState(false)
  const data = configuration.data

  const fields = useMemo(
    () =>
      mapConfigurationFields(data?.fields ?? []).map((field) =>
        Object.hasOwn(edits, field.id)
          ? { ...field, value: edits[field.id] }
          : field,
      ),
    [data, edits],
  )
  const errors = new Map(
    fields.map((field) => [field.id, validateConfigField(field)]),
  )
  const invalid = [...errors.values()].some((error) => error.invalid)
  const dirty = Object.keys(edits).length > 0
  const available = data?.feature.availability === 'available'

  const submit = async (
    backup: BackupDecision,
    restartOptions: ServerRestartOptions | undefined,
  ) => {
    if (!data) return
    try {
      await save.mutateAsync({
        serverId,
        data: {
          configuration: Object.fromEntries(
            fields.map((field) => [field.id, field.value]),
          ),
          expectedRevision: data.revision,
          backup,
          idempotencyKey: createIdempotencyKey(),
          restart: restartOptions,
        },
      })
      setEdits({})
      onNotice({
        tone: 'success',
        message:
          'The configuration was saved. Its progress is shown above; it counts as applied only when the operation completes.',
      })
    } catch (error) {
      const problem = getApiProblem(
        error,
        'The configuration could not be saved.',
      )
      onNotice({
        tone: 'error',
        message: [
          problem.message,
          ...problem.issues
            .filter((issue) => issue.message !== problem.message)
            .map((issue) => issue.message),
        ].join(' '),
      })
    } finally {
      await invalidateServerQueries(queryClient, serverId)
    }
  }

  const sections = [...new Set(fields.map((field) => field.section))]

  return (
    <div className="rounded-lg border border-border bg-card p-4">
      <div className="mb-3 flex flex-wrap items-start justify-between gap-3">
        <div>
          <h3 className="font-display text-base font-semibold text-foreground">
            Server configuration
          </h3>
          {data && (
            <p className="text-xs text-muted-foreground">
              Revision {data.revision}
            </p>
          )}
        </div>
        <div className="flex gap-2">
          <button
            type="button"
            disabled={!dirty}
            onClick={() => setEdits({})}
            className="rounded-md border border-border bg-secondary px-3 py-1.5 text-xs font-medium text-secondary-foreground disabled:opacity-40"
          >
            Reset changes
          </button>
          <button
            type="button"
            disabled={!available || !dirty || invalid || busy || save.isPending}
            onClick={() => setConfirming(true)}
            className="rounded-md bg-primary px-4 py-1.5 text-xs font-semibold text-primary-foreground disabled:opacity-40"
          >
            Save and apply…
          </button>
        </div>
      </div>

      {configuration.isPending ? (
        <div
          className="h-40 animate-pulse rounded bg-secondary"
          role="status"
          aria-label="Loading configuration"
        />
      ) : !data ? (
        <p className="text-sm text-status-error">
          The configuration could not be loaded.
        </p>
      ) : (
        <div className="space-y-4">
          <FeatureNotice feature={data.feature} />
          <div className="rounded-md border border-status-starting/30 bg-status-starting/5 p-3 text-xs text-secondary-foreground">
            <p className="font-medium text-foreground">
              Requires a restart: {data.applyBehavior}
            </p>
            <ul className="mt-1 list-disc space-y-0.5 pl-4">
              {data.limitations.map((limitation) => (
                <li key={limitation}>{limitation}</li>
              ))}
            </ul>
          </div>
          {data.warning && (
            <p className="text-sm text-status-starting">{data.warning}</p>
          )}
          {sections.map((section) => (
            <fieldset
              key={section}
              disabled={!available}
              className="disabled:opacity-60"
            >
              <legend className="mb-3 text-sm font-semibold text-foreground">
                {section}
              </legend>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                {fields
                  .filter((field) => field.section === section)
                  .map((field) => (
                    <div
                      key={field.id}
                      className={
                        field.type === 'textarea' ? 'sm:col-span-2' : ''
                      }
                    >
                      <ConfigurationField
                        field={field}
                        error={
                          Object.hasOwn(edits, field.id)
                            ? errors.get(field.id)
                            : undefined
                        }
                        onChange={(id, value) =>
                          setEdits((current) => ({ ...current, [id]: value }))
                        }
                      />
                    </div>
                  ))}
              </div>
            </fieldset>
          ))}
        </div>
      )}

      <BackupDecisionDialog
        open={confirming}
        title="Apply the configuration change?"
        consequences="The server is stopped if it is running, its container is recreated with the new values and it is started again. Your world and other files in its persistent storage are kept, but the image may rewrite configuration files from the new values."
        confirmLabel="Save and apply"
        busy={save.isPending}
        onConfirm={(backup) => {
          setConfirming(false)
          restart.request(
            details.server.runtimeState === 'running',
            'The server is running, so it is restarted with the new configuration. Choose how.',
            (restartOptions) => void submit(backup, restartOptions),
          )
        }}
        onClose={() => setConfirming(false)}
      />
      <ShutdownDialog
        kind={restart.pending ? 'restart' : null}
        serverName={details.server.name}
        actions={details.actions}
        purpose={restart.pending?.purpose}
        busy={save.isPending}
        onConfirm={restart.confirm}
        onClose={restart.close}
      />
    </div>
  )
}
