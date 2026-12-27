import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useParams } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { useMe } from '@/features/auth/useAuth'
import type { AiJobProgress } from '@/features/copilot/aiJobs'
import { AiJobStatus } from '@/features/copilot/AiJobStatus'
import { copilotApi, patientSummaryKey } from '@/features/copilot/copilotApi'
import { ApiError } from '@/lib/api'
import { errorMessage } from '@/lib/errorMessage'
import { formatDate } from '@/lib/formatDate'
import { patientVisitsKey, visitsApi, type Visit, type VisitText } from './visitsApi'

const soapFields = ['subjective', 'objective', 'assessment', 'plan'] as const
const textFields = ['rawNotes', ...soapFields] as const
const maxLength = 8000

const textOf = ({ rawNotes, subjective, objective, assessment, plan }: Visit): VisitText => ({
  rawNotes,
  subjective,
  objective,
  assessment,
  plan,
})

export function VisitPage() {
  const { t } = useTranslation()
  const { id = '' } = useParams()
  const me = useMe()
  const visit = useQuery({
    queryKey: ['visit', id],
    queryFn: () => visitsApi.get(id),
    // Always start from the server's copy, and never replace it under a doctor who is typing.
    gcTime: 0,
    staleTime: Infinity,
  })

  if (visit.isPending) return <p role="status">{t('errors.loading')}</p>
  if (visit.isError) return <p role="alert">{errorMessage(t, visit.error)}</p>
  return (
    <VisitEditor
      key={`${id}-${visit.dataUpdatedAt}`}
      visit={visit.data}
      canEdit={me.data?.id === visit.data.doctorId}
      onReload={() => void visit.refetch()}
    />
  )
}

type EditorProps = { visit: Visit; canEdit: boolean; onReload: () => void }

function VisitEditor({ visit, canEdit, onReload }: EditorProps) {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const [saved, setSaved] = useState(visit)
  const [text, setText] = useState<VisitText>(() => textOf(visit))
  const [draftModel, setDraftModel] = useState<string | null>(null)
  const [progress, setProgress] = useState<AiJobProgress | null>(null)

  const readOnly = !canEdit || saved.status === 'Signed'
  const dirty = draftModel !== null || textFields.some((field) => text[field] !== saved[field])
  const complete = soapFields.every((field) => text[field].trim() !== '')
  const hasSoapText = soapFields.some((field) => text[field].trim() !== '')

  async function saveIfDirty() {
    if (!dirty) return saved
    await visitsApi.update(saved.id, saved.version, text, draftModel)
    const fresh = await visitsApi.get(saved.id)
    setSaved(fresh)
    setDraftModel(null)
    return fresh
  }

  const refreshPatient = () => queryClient.invalidateQueries({ queryKey: patientVisitsKey(saved.patientId) })

  const save = useMutation({ mutationFn: saveIfDirty, onSuccess: refreshPatient })

  const draft = useMutation({
    mutationFn: async () => {
      setProgress(null)
      await saveIfDirty()
      return copilotApi.draftSoap(saved.id, setProgress)
    },
    onSuccess: ({ model, ...soap }) => {
      setText((current) => ({ ...current, ...soap }))
      setDraftModel(model)
    },
  })

  const sign = useMutation({
    mutationFn: async () => {
      const { version } = await saveIfDirty()
      await visitsApi.sign(saved.id, version)
      setSaved(await visitsApi.get(saved.id))
    },
    onSuccess: () => {
      queryClient.removeQueries({ queryKey: patientSummaryKey(saved.patientId) })
      return refreshPatient()
    },
  })

  const actions = [save, draft, sign]
  const busy = actions.some((action) => action.isPending)
  const error = actions.find((action) => action.isError)?.error
  const conflict = error instanceof ApiError && error.status === 409

  function run(action: { mutate: () => void }) {
    actions.forEach((other) => other.reset())
    action.mutate()
  }

  function draftWithAi() {
    if (hasSoapText && !window.confirm(t('copilot.confirmOverwrite'))) return
    run(draft)
  }

  function signNote() {
    if (window.confirm(t('visits.confirmSign'))) run(sign)
  }

  return (
    <div className="flex max-w-3xl flex-col gap-4">
      <Link to={`/patients/${saved.patientId}`} className="underline">
        {t('visits.backToPatient')}
      </Link>
      <header className="flex items-center gap-3">
        <h1 className="text-xl font-semibold">
          {t('visits.title', { date: formatDate(saved.createdAt, i18n.language) })}
        </h1>
        <span className="rounded border px-2 text-sm">{t(`visits.status.${saved.status}`)}</span>
        {saved.status === 'Draft' && (draftModel !== null || saved.aiDrafted) && (
          <span className="rounded bg-amber-100 px-2 text-sm text-amber-900">{t('copilot.badge')}</span>
        )}
      </header>

      <fieldset disabled={busy} className="flex flex-col gap-4">
        {textFields.map((field) => (
          <label key={field} className="flex flex-col gap-1">
            <span className="font-medium">{t(`visits.fields.${field}`)}</span>
            <textarea
              dir="auto"
              rows={field === 'rawNotes' ? 6 : 4}
              maxLength={maxLength}
              readOnly={readOnly}
              value={text[field]}
              onChange={(e) => setText({ ...text, [field]: e.target.value })}
              className="rounded border p-2 read-only:bg-neutral-100"
            />
          </label>
        ))}
      </fieldset>

      {draft.isPending && <AiJobStatus progress={progress} runningText={t('copilot.drafting')} />}
      {error && (
        <div role="alert" className="flex items-center gap-3">
          <span>{conflict ? t('visits.conflict') : errorMessage(t, error)}</span>
          {conflict && (
            <Button variant="outline" size="sm" onClick={onReload}>
              {t('visits.reload')}
            </Button>
          )}
        </div>
      )}

      {!readOnly && (
        <div className="flex gap-2">
          <Button variant="outline" disabled={busy || text.rawNotes.trim() === ''} onClick={draftWithAi}>
            {t('copilot.draft')}
          </Button>
          <Button variant="outline" disabled={busy || !dirty} onClick={() => run(save)}>
            {t('visits.save')}
          </Button>
          <Button disabled={busy || !complete} onClick={signNote}>
            {t('visits.sign')}
          </Button>
        </div>
      )}
    </div>
  )
}
