import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { TFunction } from 'i18next'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@/components/ui/button'
import { ApiError } from '@/lib/api'
import { errorMessage } from '@/lib/errorMessage'
import { aiSettingsApi, type AiChoice, type AiProvider, type AiSettings } from './aiSettingsApi'

const settingsKey = ['ai-settings'] as const
const providersKey = ['ai-providers'] as const
const saveKey = ['ai-settings', 'save'] as const

function failureMessage(t: TFunction, error: unknown) {
  if (error instanceof ApiError && (error.status === 502 || error.status === 504)) return t('copilot.unavailable')
  if (error instanceof ApiError && error.code === 'ai_settings.unknown_model') return t('aiSettings.modelNotOffered')
  return errorMessage(t, error)
}

const listsAreOutOfDate = (error: unknown) =>
  error instanceof ApiError && (error.status === 503 || error.code === 'ai_settings.unknown_model')

const isOffered = (providers: AiProvider[], { provider, model }: AiChoice) =>
  providers.some((p) => p.provider === provider && p.available && p.models.includes(model))

export function AiSettingsPage() {
  const { t } = useTranslation()
  const settings = useQuery({ queryKey: settingsKey, queryFn: aiSettingsApi.settings, gcTime: 0 })
  const providers = useQuery({ queryKey: providersKey, queryFn: aiSettingsApi.providers, gcTime: 0 })

  return (
    <div className="flex max-w-3xl flex-col gap-4">
      <h1 className="text-xl font-semibold">{t('pages.aiSettings')}</h1>
      {settings.isPending && <p role="status">{t('errors.loading')}</p>}
      {settings.isError && !settings.data && <p role="alert">{errorMessage(t, settings.error)}</p>}
      {settings.data && (
        <>
          <ModelInUse
            settings={settings.data}
            unavailable={providers.data !== undefined && !isOffered(providers.data, settings.data)}
          />
          {providers.isError && !providers.data && (
            <div role="alert" className="flex items-center gap-3">
              <span>{failureMessage(t, providers.error)}</span>
              <Button variant="outline" size="sm" onClick={() => void providers.refetch()}>
                {t('copilot.retry')}
              </Button>
            </div>
          )}
          {providers.isPending && <p role="status">{t('errors.loading')}</p>}
          {providers.data && <ChoiceForm settings={settings.data} providers={providers.data} />}
        </>
      )}
    </div>
  )
}

function ModelInUse({ settings, unavailable }: { settings: AiSettings; unavailable: boolean }) {
  const { t } = useTranslation()
  return (
    <section aria-labelledby="ai-in-use" className="flex flex-col gap-2 rounded border p-4">
      <h2 id="ai-in-use" className="font-semibold">
        {t('aiSettings.inUse')}
      </h2>
      <dl className="grid grid-cols-[auto_1fr] gap-x-4">
        <dt>{t('aiSettings.provider')}</dt>
        <dd>
          <bdi>{settings.provider}</bdi>
        </dd>
        <dt>{t('aiSettings.model')}</dt>
        <dd>
          <bdi>{settings.model}</bdi>
        </dd>
      </dl>
      {unavailable && <p>{t('aiSettings.modelNotAvailable')}</p>}
    </section>
  )
}

function ChoiceForm({ settings, providers }: { settings: AiSettings; providers: AiProvider[] }) {
  const { t } = useTranslation()
  const queryClient = useQueryClient()
  const [picked, setPicked] = useState<AiChoice | null>(null)
  const save = useMutation({
    mutationKey: saveKey,
    mutationFn: aiSettingsApi.update,
    onSuccess: (_, choice) => {
      queryClient.setQueryData<AiSettings>(settingsKey, (current) => current && { ...current, ...choice })
      setPicked(null)
    },
    onError: (error) => {
      if (listsAreOutOfDate(error)) void queryClient.invalidateQueries({ queryKey: providersKey })
    },
  })

  const wanted = picked ?? settings
  const provider = providers.find((p) => p.provider === wanted.provider && p.available)
  const model = provider?.models.includes(wanted.model) ? wanted.model : ''
  const changed = provider?.provider !== settings.provider || model !== settings.model
  const canSave = model !== '' && changed && !save.isPending

  function pick(choice: AiChoice) {
    save.reset()
    setPicked(choice)
  }

  function submit(event: FormEvent) {
    event.preventDefault()
    if (queryClient.isMutating({ mutationKey: saveKey })) return
    if (provider && canSave) save.mutate({ provider: provider.provider, model })
  }

  return (
    <form onSubmit={submit} className="flex flex-col gap-3">
      <fieldset disabled={save.isPending} className="flex flex-col gap-3">
        <div className="flex flex-col gap-1">
          <label htmlFor="ai-provider" className="font-medium">
            {t('aiSettings.provider')}
          </label>
          <select
            id="ai-provider"
            value={provider?.provider ?? ''}
            onChange={(e) => pick({ provider: e.target.value, model: '' })}
            className="rounded border p-2"
          >
            <option value="" disabled />
            {providers.map((p) => (
              <option key={p.provider} value={p.provider} disabled={!p.available}>
                {p.available ? p.provider : `${p.provider} (${t('aiSettings.unavailable')})`}
              </option>
            ))}
          </select>
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="ai-model" className="font-medium">
            {t('aiSettings.model')}
          </label>
          <select
            id="ai-model"
            value={model}
            disabled={!provider}
            onChange={(e) => provider && pick({ provider: provider.provider, model: e.target.value })}
            className="rounded border p-2"
          >
            <option value="" disabled>
              {t('aiSettings.chooseModel')}
            </option>
            {provider?.models.map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
        </div>
      </fieldset>
      {provider?.models.length === 0 && <p>{t('aiSettings.noModels')}</p>}
      {save.isError && <p role="alert">{failureMessage(t, save.error)}</p>}
      {save.isSuccess && <p role="status">{t('aiSettings.saved')}</p>}
      <div>
        <Button type="submit" disabled={!canSave}>
          {save.isPending ? t('aiSettings.saving') : t('aiSettings.save')}
        </Button>
      </div>
    </form>
  )
}
