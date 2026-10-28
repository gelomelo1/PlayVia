import {
  createContext,
  createElement,
  useCallback,
  useContext,
  useMemo,
  useState,
  type PropsWithChildren,
} from 'react'
import { useLocation, useNavigate } from 'react-router'
import type {
  CreateServerConfigFieldDto,
  CreateServerGameDto,
  CreateServerDefinitionDto,
  GameSummaryDto,
  CreateServerVersionDto,
  HostingMode,
  ServerDraftDto,
} from '../api/generated/models'
import { getCreateServerPath } from '../hooks/use-create-server-navigation'
import type { ConfigField, ConfigFieldType } from '../types/config-field'
import { validateConfigField } from '../utils/config-field-validation'

export type CreateServerStep =
  'game' | 'definition' | 'version' | 'configure' | 'hosting' | 'review'

export type HostingTarget = HostingMode
export type CloudProvider = 'aws' | 'azure'
export type WizardDataScope = 'game' | 'definition' | 'version'

export interface CreateServerWizardData {
  scope: WizardDataScope
  game: CreateServerGameDto
  definitions: CreateServerDefinitionDto[]
  routeDefinitionId?: string
  routeVersionId?: string
}

interface CreateServerWizardContextValue {
  step: CreateServerStep
  entryStep: CreateServerStep
  setEntryStep: (step: CreateServerStep) => void
  goToStep: (step: CreateServerStep) => void
  games: GameSummaryDto[]
  setGames: (games: GameSummaryDto[]) => void
  data: CreateServerWizardData | null
  setData: (data: CreateServerWizardData) => void
  gameId: string | undefined
  definitionId: string | undefined
  versionId: string | undefined
  serverName: string
  setServerName: (name: string) => void
  fields: ConfigField[]
  configurationErrors: { id: string; message?: string }[]
  hasConfigurationErrors: boolean
  setFieldValue: (id: string, value: ConfigField['value']) => void
  hostingTarget: HostingTarget
  setHostingTarget: (target: HostingTarget) => void
  cloudProvider: CloudProvider
  setCloudProvider: (provider: CloudProvider) => void
  /** The saved draft the wizard is editing, if any. */
  draftId: string | undefined
  setDraftId: (draftId: string | undefined) => void
  /** Restores a saved draft's name, hosting and values over the defaults. */
  applyDraft: (draft: ServerDraftDto) => void
  initializeRouteSelection: (
    gameId?: string,
    definitionId?: string,
    versionId?: string,
    routeData?: CreateServerWizardData,
  ) => void
  selectGame: (gameId: string) => void
  selectDefinition: (definition: CreateServerDefinitionDto) => void
  selectVersion: (version: CreateServerVersionDto) => void
  selectedGame: CreateServerGameDto | undefined
  selectedDefinition: CreateServerDefinitionDto | undefined
  selectedVersion: CreateServerVersionDto | undefined
  selectedGameSummary: GameSummaryDto | undefined
}

const CreateServerWizardContext =
  createContext<CreateServerWizardContextValue | null>(null)

const STEPS = new Set<string>([
  'game',
  'definition',
  'version',
  'configure',
  'hosting',
  'review',
])
const STEP_ORDER: CreateServerStep[] = [
  'game',
  'definition',
  'version',
  'configure',
  'hosting',
  'review',
]
function isConfigFieldType(type: string): type is ConfigFieldType {
  switch (type) {
    case 'text':
    case 'number':
    case 'checkbox':
    case 'select':
    case 'radio':
    case 'slider':
    case 'textarea':
    case 'multi-select':
    case 'autocomplete':
    case 'multi-autocomplete':
      return true
    default:
      return false
  }
}

function asConfigValue(value: unknown): ConfigField['value'] | undefined {
  if (
    typeof value === 'string' ||
    typeof value === 'boolean' ||
    (typeof value === 'number' && Number.isFinite(value))
  ) {
    return value
  }
  if (
    Array.isArray(value) &&
    value.every(
      (item) =>
        typeof item === 'string' ||
        (typeof item === 'number' && Number.isFinite(item)),
    )
  ) {
    return value
  }
  return undefined
}

function asOptionalNumber(value: number | string | null): number | undefined {
  if (typeof value === 'number') {
    return Number.isFinite(value) ? value : undefined
  }
  if (typeof value !== 'string' || value.trim() === '') {
    return undefined
  }

  const parsed = Number(value)
  return Number.isFinite(parsed) ? parsed : undefined
}

function mapVersionFields(version: CreateServerVersionDto): ConfigField[] {
  return mapConfigurationFields(version.configurationFields)
}

/** Converts manifest field DTOs to UI fields; an unusable field yields no fields. */
export function mapConfigurationFields(
  dtos: CreateServerConfigFieldDto[],
): ConfigField[] {
  const fields: ConfigField[] = []
  for (const field of dtos) {
    const type = field.type
    const value = asConfigValue(field.value)
    const options = field.options?.map((option) => {
      const optionValue = asConfigValue(option.value)
      return optionValue === undefined ||
        Array.isArray(optionValue) ||
        typeof optionValue === 'boolean' ||
        typeof option.label !== 'string'
        ? null
        : { label: option.label, value: optionValue }
    })

    if (
      !isConfigFieldType(type) ||
      value === undefined ||
      field.id.trim() === '' ||
      field.label.trim() === '' ||
      field.section.trim() === '' ||
      options?.some((option) => option === null)
    ) {
      return []
    }

    fields.push({
      id: field.id,
      label: field.label,
      type,
      value,
      section: field.section,
      required: field.required,
      placeholder: field.placeholder ?? undefined,
      options: options?.filter(
        (option): option is NonNullable<typeof option> => option !== null,
      ),
      min: asOptionalNumber(field.min),
      max: asOptionalNumber(field.max),
      step: asOptionalNumber(field.step),
      hint: field.hint ?? undefined,
      regex: field.regex ?? undefined,
      regexErrorMessage: field.regexErrorMessage ?? undefined,
      minErrorMessage: field.minErrorMessage ?? undefined,
      maxErrorMessage: field.maxErrorMessage ?? undefined,
      requiredErrorMessage: field.requiredErrorMessage ?? undefined,
    })
  }
  return fields
}

// Saved values replace defaults for fields that still exist with a usable value.
function applyValues(
  fields: ConfigField[],
  values: Record<string, unknown> | undefined,
): ConfigField[] {
  if (!values) return fields
  return fields.map((field) => {
    if (!Object.hasOwn(values, field.id)) return field
    const value = asConfigValue(values[field.id])
    const multiple =
      field.type === 'multi-select' || field.type === 'multi-autocomplete'
    return value === undefined || Array.isArray(value) !== multiple
      ? field
      : { ...field, value }
  })
}

function defaultServerName(definition?: CreateServerDefinitionDto) {
  return definition
    ? `My ${definition.name.replace(/ Server$/, '')} Server`
    : ''
}

function stepFromSearch(search: string): CreateServerStep | undefined {
  const requestedStep = new URLSearchParams(search).get('step')
  if (requestedStep && STEPS.has(requestedStep)) {
    switch (requestedStep) {
      case 'game':
      case 'definition':
      case 'version':
      case 'configure':
      case 'hosting':
      case 'review':
        return requestedStep
    }
  }
  return undefined
}

export function CreateServerWizardProvider({ children }: PropsWithChildren) {
  const location = useLocation()
  const navigate = useNavigate()
  const [entryStep, setEntryStep] = useState<CreateServerStep>('game')
  const [games, setGames] = useState<GameSummaryDto[]>([])
  const [data, setDataState] = useState<CreateServerWizardData | null>(null)
  const [gameId, setGameId] = useState<string>()
  const [definitionId, setDefinitionId] = useState<string>()
  const [versionId, setVersionId] = useState<string>()
  const [serverName, setServerName] = useState('')
  const [fields, setFields] = useState<ConfigField[]>([])
  const [hostingTarget, setHostingTarget] = useState<HostingTarget>('test')
  const [cloudProvider, setCloudProvider] = useState<CloudProvider>('aws')
  const [draftId, setDraftId] = useState<string>()
  const [draftValues, setDraftValues] = useState<Record<string, unknown>>()

  const requestedStep = stepFromSearch(location.search)
  const configurationErrors = useMemo(
    () =>
      fields.flatMap((field) => {
        const result = validateConfigField(field)
        return result.invalid ? [{ id: field.id, message: result.message }] : []
      }),
    [fields],
  )
  const hasConfigurationErrors = configurationErrors.length > 0
  const requiresGame = requestedStep !== undefined && requestedStep !== 'game'
  const requiresDefinition =
    requestedStep !== undefined &&
    ['version', 'configure', 'hosting', 'review'].includes(requestedStep)
  const requiresVersion =
    requestedStep !== undefined &&
    ['configure', 'hosting', 'review'].includes(requestedStep)
  const selectionIsAvailable =
    requestedStep !== undefined &&
    STEP_ORDER.indexOf(requestedStep) >= STEP_ORDER.indexOf(entryStep) &&
    (!requiresGame || gameId !== undefined) &&
    (!requiresDefinition || definitionId !== undefined) &&
    (!requiresVersion || versionId !== undefined) &&
    (!(requestedStep === 'hosting' || requestedStep === 'review') ||
      !hasConfigurationErrors)
  const step = selectionIsAvailable && requestedStep ? requestedStep : entryStep

  const goToStep = useCallback(
    (nextStep: CreateServerStep) => {
      if (
        (nextStep === 'hosting' || nextStep === 'review') &&
        fields.some((field) => validateConfigField(field).invalid)
      )
        return
      const nextRouteStep =
        nextStep === 'hosting' || nextStep === 'review' ? 'configure' : nextStep
      if (nextRouteStep === entryStep) {
        navigate({
          pathname: location.pathname,
          search: nextStep === entryStep ? '' : `?step=${nextStep}`,
        })
        return
      }

      const path = getCreateServerPath({
        gameId: nextStep === 'game' ? undefined : gameId,
        serverDefinitionId:
          nextStep === 'game' || nextStep === 'definition'
            ? undefined
            : definitionId,
        versionId: nextRouteStep === 'configure' ? versionId : undefined,
      })
      navigate({
        pathname: path,
        search: nextStep === nextRouteStep ? '' : `?step=${nextStep}`,
      })
    },
    [
      definitionId,
      entryStep,
      gameId,
      fields,
      location.pathname,
      navigate,
      versionId,
    ],
  )

  const setData = useCallback((nextData: CreateServerWizardData) => {
    setDataState(nextData)
  }, [])

  const initializeRouteSelection = useCallback(
    (
      routeGameId?: string,
      routeDefinitionId?: string,
      routeVersionId?: string,
      routeData?: CreateServerWizardData,
    ) => {
      const sourceData = routeData ?? data
      if (routeGameId && routeGameId !== gameId) {
        setGameId(routeGameId)
        setDefinitionId(undefined)
        setVersionId(undefined)
        setFields([])
        setServerName('')
        setDraftId(undefined)
        setDraftValues(undefined)
      }

      if (routeDefinitionId && routeDefinitionId !== definitionId) {
        const definition = sourceData?.definitions.find(
          (item) => item.id === routeDefinitionId,
        )
        setDefinitionId(routeDefinitionId)
        setVersionId(undefined)
        setFields([])
        setServerName(defaultServerName(definition))
        setDraftId(undefined)
        setDraftValues(undefined)
      }

      if (routeVersionId && routeVersionId !== versionId) {
        const version = sourceData?.definitions
          .find((item) => item.id === (routeDefinitionId ?? definitionId))
          ?.versions.find((item) => item.id === routeVersionId)
        setVersionId(routeVersionId)
        setFields(
          version ? applyValues(mapVersionFields(version), draftValues) : [],
        )
      }
    },
    [data, definitionId, draftValues, gameId, versionId],
  )

  const selectGame = useCallback((nextGameId: string) => {
    setGameId(nextGameId)
    setDefinitionId(undefined)
    setVersionId(undefined)
    setFields([])
    setServerName('')
    setHostingTarget('test')
    setCloudProvider('aws')
    setDraftId(undefined)
    setDraftValues(undefined)
  }, [])

  const selectDefinition = useCallback(
    (definition: CreateServerDefinitionDto) => {
      setDefinitionId(definition.id)
      setVersionId(undefined)
      setFields([])
      setServerName(defaultServerName(definition))
    },
    [],
  )

  const selectVersion = useCallback(
    (version: CreateServerVersionDto) => {
      setVersionId(version.id)
      setFields(applyValues(mapVersionFields(version), draftValues))
    },
    [draftValues],
  )

  const applyDraft = useCallback((draft: ServerDraftDto) => {
    setDraftValues(draft.configuration)
    setDraftId(draft.id)
    setServerName(draft.name)
    setHostingTarget(draft.hostingMode)
    setFields((current) => applyValues(current, draft.configuration))
  }, [])

  const selectedGame = useMemo(
    () => (data && data.game.id === gameId ? data.game : undefined),
    [data, gameId],
  )
  const selectedDefinition = useMemo(
    () =>
      data?.definitions.find(
        (definition) =>
          definition.id === definitionId && definition.gameId === gameId,
      ),
    [data, definitionId, gameId],
  )
  const selectedVersion = useMemo(
    () =>
      selectedDefinition?.versions.find((version) => version.id === versionId),
    [selectedDefinition, versionId],
  )
  const selectedGameSummary = useMemo(
    () => games.find((game) => game.id === gameId),
    [gameId, games],
  )

  const contextValue = useMemo(
    () => ({
      step,
      entryStep,
      setEntryStep,
      goToStep,
      games,
      setGames,
      data,
      setData,
      gameId,
      definitionId,
      versionId,
      serverName,
      setServerName,
      fields,
      configurationErrors,
      hasConfigurationErrors,
      setFieldValue: (id: string, value: ConfigField['value']) =>
        setFields((current) =>
          current.map((field) =>
            field.id === id ? { ...field, value } : field,
          ),
        ),
      hostingTarget,
      setHostingTarget,
      cloudProvider,
      setCloudProvider,
      draftId,
      setDraftId,
      applyDraft,
      initializeRouteSelection,
      selectGame,
      selectDefinition,
      selectVersion,
      selectedGame,
      selectedDefinition,
      selectedVersion,
      selectedGameSummary,
    }),
    [
      applyDraft,
      cloudProvider,
      data,
      definitionId,
      draftId,
      entryStep,
      configurationErrors,
      fields,
      gameId,
      goToStep,
      hasConfigurationErrors,
      games,
      hostingTarget,
      initializeRouteSelection,
      selectDefinition,
      selectGame,
      selectVersion,
      selectedDefinition,
      selectedGame,
      selectedGameSummary,
      selectedVersion,
      serverName,
      setData,
      step,
      versionId,
    ],
  )

  return createElement(
    CreateServerWizardContext.Provider,
    { value: contextValue },
    children,
  )
}

export function useCreateServerWizard() {
  const context = useContext(CreateServerWizardContext)
  if (!context) {
    throw new Error(
      'useCreateServerWizard must be used inside CreateServerWizardProvider.',
    )
  }
  return context
}
