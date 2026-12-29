import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { TFunction } from 'i18next'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Field } from '@/components/ui/field'
import { Icon } from '@/components/ui/icons'
import { ErrorBox, Loading } from '@/components/ui/notice'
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
    <div className="flex max-w-3xl flex-col gap-4 md:gap-5.5">
      <h1 className="text-[26px] leading-tight font-bold md:text-[34px]">{t('pages.aiSettings')}</h1>
      {settings.isPending && (
        <Card>
          <Loading />
        </Card>
      )}
      {settings.isError && !settings.data && <ErrorBox>{errorMessage(t, settings.error)}</ErrorBox>}
      {settings.data && (
        <>
          <ModelInUse
            settings={settings.data}
            unavailable={providers.data !== undefined && !isOffered(providers.data, settings.data)}
          />
          {providers.isError && !providers.data && (
            <ErrorBox
              action={
                <Button variant="second" className="bg-white" onClick={() => void providers.refetch()}>
                  <Icon name="again" size={18} />
                  {t('copilot.retry')}
                </Button>
              }
            >
              {failureMessage(t, providers.error)}
            </ErrorBox>
          )}
          {providers.isPending && (
            <Card>
              <Loading />
            </Card>
          )}
          {providers.data && <ChoiceForm settings={settings.data} providers={providers.data} />}
        </>
      )}
    </div>
  )
}

function ModelInUse({ settings, unavailable }: { settings: AiSettings; unavailable: boolean }) {
  const { t } = useTranslation()
  return (
    <Card asChild>
      <section aria-labelledby="ai-in-use">
        <h2 id="ai-in-use" className="mb-3 text-lg font-bold">
          {t('aiSettings.inUse')}
        </h2>
        <dl className="grid grid-cols-[auto_minmax(0,1fr)] gap-x-5 gap-y-1.5">
          <dt className="text-muted">{t('aiSettings.provider')}</dt>
          <dd className="font-semibold wrap-anywhere">
            <bdi>{settings.provider}</bdi>
          </dd>
          <dt className="text-muted">{t('aiSettings.model')}</dt>
          <dd className="font-semibold wrap-anywhere">
            <bdi>{settings.model}</bdi>
          </dd>
        </dl>
        {unavailable && (
          <div className="mt-4 flex items-start gap-2.5 rounded-xl bg-draft-pale px-4 py-3">
            <Icon name="alert" className="mt-0.5" />
            <p className="min-w-0 font-medium">{t('aiSettings.modelNotAvailable')}</p>
          </div>
        )}
      </section>
    </Card>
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
    <Card asChild>
      <form onSubmit={submit} className="flex flex-col gap-4">
        <fieldset disabled={save.isPending} className="flex min-w-0 flex-col gap-4">
          <Field label={t('aiSettings.provider')}>
            {(control) => (
              <select
                {...control}
                value={provider?.provider ?? ''}
                onChange={(e) => pick({ provider: e.target.value, model: '' })}
              >
                <option value="" disabled />
                {providers.map((p) => (
                  <option key={p.provider} value={p.provider} disabled={!p.available}>
                    {p.available ? p.provider : `${p.provider} (${t('aiSettings.unavailable')})`}
                  </option>
                ))}
              </select>
            )}
          </Field>
          <Field label={t('aiSettings.model')}>
            {(control) => (
              <select
                {...control}
                value={model}
                disabled={!provider}
                onChange={(e) => provider && pick({ provider: provider.provider, model: e.target.value })}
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
            )}
          </Field>
        </fieldset>
        {provider?.models.length === 0 && <p className="text-muted">{t('aiSettings.noModels')}</p>}
        {save.isError && <ErrorBox>{failureMessage(t, save.error)}</ErrorBox>}
        {save.isSuccess && (
          <p role="status" className="flex items-center gap-2.5 font-medium">
            <Icon name="check" />
            {t('aiSettings.saved')}
          </p>
        )}
        <div>
          <Button type="submit" disabled={!canSave} className="min-h-12 max-sm:w-full sm:min-w-32">
            {save.isPending ? t('common.saving') : t('common.save')}
          </Button>
        </div>
      </form>
    </Card>
  )
}
