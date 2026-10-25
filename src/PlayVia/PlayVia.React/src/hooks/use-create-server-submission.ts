import { useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router'
import {
  getGetApiMyServersQueryKey,
  usePostApiMyServers,
} from '../api/generated/my-servers/my-servers'
import {
  getGetApiMyServersDraftsQueryKey,
  usePostApiMyServersDrafts,
  usePutApiMyServersDraftsDraftId,
} from '../api/generated/server-drafts/server-drafts'
import type { ServerOperationAcceptedDto } from '../api/generated/models'
import { useCreateServerWizard } from '../contexts/create-server-wizard-context'
import {
  createIdempotencyKey,
  getApiProblem,
  type ApiProblem,
} from '../utils/api-problem'

export const REDIRECT_DELAY_SECONDS = 5

function useWizardPayload() {
  const { fields, hostingTarget, selectedVersion, serverName } =
    useCreateServerWizard()
  return () => ({
    serverDefinitionVersionId: selectedVersion?.id ?? '',
    name: serverName,
    configuration: Object.fromEntries(
      fields.map((field) => [field.id, field.value]),
    ),
    hostingMode: hostingTarget,
  })
}

/**
 * Submits the wizard's create request once. A retry after a lost response
 * reuses the idempotency key, so the backend returns the same operation instead
 * of starting a second server. After acceptance it navigates to My Servers.
 */
export function useCreateServerSubmission() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { draftId, setDraftId } = useCreateServerWizard()
  const buildPayload = useWizardPayload()
  const createServer = usePostApiMyServers()
  const idempotencyKey = useRef<string | null>(null)
  const [accepted, setAccepted] = useState<ServerOperationAcceptedDto | null>(
    null,
  )
  const [problem, setProblem] = useState<ApiProblem | null>(null)
  const [secondsUntilRedirect, setSecondsUntilRedirect] = useState(
    REDIRECT_DELAY_SECONDS,
  )

  useEffect(() => {
    if (!accepted) return
    const startedAt = Date.now()
    const timer = window.setInterval(() => {
      const remaining =
        REDIRECT_DELAY_SECONDS - Math.floor((Date.now() - startedAt) / 1000)
      if (remaining <= 0) {
        window.clearInterval(timer)
        navigate('/my-servers')
        return
      }
      setSecondsUntilRedirect(remaining)
    }, 250)
    return () => window.clearInterval(timer)
  }, [accepted, navigate])

  const submit = async () => {
    if (createServer.isPending || accepted) return
    idempotencyKey.current ??= createIdempotencyKey()
    setProblem(null)
    try {
      const result = await createServer.mutateAsync({
        data: {
          ...buildPayload(),
          draftId: draftId ?? null,
          idempotencyKey: idempotencyKey.current,
        },
      })
      setAccepted(result)
      setDraftId(undefined)
      void queryClient.invalidateQueries({
        queryKey: getGetApiMyServersQueryKey(),
      })
      void queryClient.invalidateQueries({
        queryKey: getGetApiMyServersDraftsQueryKey(),
      })
    } catch (error) {
      const failure = getApiProblem(error, 'The server could not be created.')
      // A definite rejection stored nothing; the next attempt is a new request.
      if (failure.hasResponse) idempotencyKey.current = null
      setProblem(failure)
    }
  }

  return {
    submit,
    isSubmitting: createServer.isPending,
    accepted,
    problem,
    secondsUntilRedirect,
  }
}

/** Saves the wizard state as a new draft, or updates the draft being edited. */
export function useSaveServerDraft() {
  const queryClient = useQueryClient()
  const { draftId, setDraftId } = useCreateServerWizard()
  const buildPayload = useWizardPayload()
  const createDraft = usePostApiMyServersDrafts()
  const updateDraft = usePutApiMyServersDraftsDraftId()
  const [savedAt, setSavedAt] = useState<Date | null>(null)
  const [problem, setProblem] = useState<ApiProblem | null>(null)
  const isSaving = createDraft.isPending || updateDraft.isPending

  const save = async () => {
    if (isSaving) return
    setProblem(null)
    try {
      const data = {
        ...buildPayload(),
        deploymentTargetId: null,
        hostingProviderId: null,
      }
      const draft = draftId
        ? await updateDraft.mutateAsync({ draftId, data })
        : await createDraft.mutateAsync({ data })
      setDraftId(draft.id)
      setSavedAt(new Date())
      void queryClient.invalidateQueries({
        queryKey: getGetApiMyServersDraftsQueryKey(),
      })
    } catch (error) {
      const failure = getApiProblem(error, 'The draft could not be saved.')
      // The draft was deleted elsewhere; saving again creates a new one.
      if (failure.status === 404) setDraftId(undefined)
      setProblem(failure)
    }
  }

  return { save, isSaving, savedAt, problem, draftId }
}
