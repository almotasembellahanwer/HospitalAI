import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useParams } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Field } from '@/components/ui/field'
import { Icon } from '@/components/ui/icons'
import { ErrorBox, Loading } from '@/components/ui/notice'
import { useMe } from '@/features/auth/useAuth'
import type { AiJobProgress } from '@/features/copilot/aiJobs'
import { AiJobStatus } from '@/features/copilot/AiJobStatus'
import { copilotApi, patientSummaryKey } from '@/features/copilot/copilotApi'
import { ApiError } from '@/lib/api'
import { errorMessage } from '@/lib/errorMessage'
import { formatDate } from '@/lib/formatDate'
import { cn } from '@/lib/utils'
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

  if (visit.isPending) {
    return (
      <Card className="max-w-3xl">
        <Loading />
      </Card>
    )
  }
  if (visit.isError) return <ErrorBox className="max-w-3xl">{errorMessage(t, visit.error)}</ErrorBox>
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

  const signed = saved.status === 'Signed'
  const readOnly = !canEdit || signed
  const aiDraft = !signed && (draftModel !== null || saved.aiDrafted)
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

  const textarea = (field: (typeof textFields)[number]) => (
    <Field key={field} label={t(`visits.fields.${field}`)}>
      {(props) => (
        <textarea
          {...props}
          dir="auto"
          rows={field === 'rawNotes' ? 6 : 4}
          maxLength={maxLength}
          readOnly={readOnly}
          value={text[field]}
          onChange={(e) => setText({ ...text, [field]: e.target.value })}
        />
      )}
    </Field>
  )

  return (
    <div className="flex max-w-3xl flex-col gap-4 md:gap-5.5">
      <div className="flex flex-col items-start gap-1">
        <Link
          to={`/patients/${saved.patientId}`}
          className="inline-flex min-h-11 items-center gap-2 rounded-xl font-semibold text-deep hover:underline"
        >
          <Icon name="back" size={18} />
          {t('visits.backToPatient')}
        </Link>
        <header className="flex flex-wrap items-center gap-x-3 gap-y-2">
          <h1 className="text-2xl font-bold text-balance">
            {t('visits.title', { date: formatDate(saved.createdAt, i18n.language) })}
          </h1>
          <span
            className={cn(
              'inline-flex items-center gap-1.5 rounded-[9px] px-3 py-1 text-sm',
              signed ? 'bg-quiet font-medium text-muted ring-1 ring-field' : 'bg-draft font-semibold text-ink',
            )}
          >
            <Icon name={signed ? 'check' : 'edit'} size={16} />
            {t(`visits.status.${saved.status}`)}
          </span>
          {aiDraft && (
            <span className="inline-flex items-center gap-1.5 rounded-[9px] border border-draft bg-draft-pale px-3 py-1 text-sm font-semibold text-ink">
              <Icon name="spark" size={16} />
              {t('copilot.badge')}
            </span>
          )}
        </header>
      </div>

      <fieldset disabled={busy} className="flex min-w-0 flex-col gap-4 md:gap-5.5">
        <Card>{textarea('rawNotes')}</Card>
        <Card className={cn('flex flex-col gap-4', aiDraft && 'bg-draft-pale')}>{soapFields.map(textarea)}</Card>
      </fieldset>

      {draft.isPending && (
        <Card>
          <AiJobStatus progress={progress} runningText={t('copilot.drafting')} />
        </Card>
      )}
      {error && (
        <ErrorBox
          action={
            conflict && (
              <Button variant="second" onClick={onReload}>
                {t('visits.reload')}
              </Button>
            )
          }
        >
          {conflict ? t('visits.conflict') : errorMessage(t, error)}
        </ErrorBox>
      )}

      {!readOnly && (
        <div className="flex flex-wrap gap-2.5">
          <Button
            variant="second"
            className="bg-white max-sm:grow"
            disabled={busy || text.rawNotes.trim() === ''}
            onClick={draftWithAi}
          >
            <Icon name="spark" size={18} />
            {t('copilot.draft')}
          </Button>
          <Button variant="second" className="bg-white max-sm:grow" disabled={busy || !dirty} onClick={() => run(save)}>
            {t('visits.save')}
          </Button>
          <Button className="max-sm:grow" disabled={busy || !complete} onClick={signNote}>
            <Icon name="check" size={18} />
            {t('visits.sign')}
          </Button>
        </div>
      )}
    </div>
  )
}
