import { useMutation } from '@tanstack/react-query'
import { useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Field } from '@/components/ui/field'
import { Icon } from '@/components/ui/icons'
import { ErrorBox } from '@/components/ui/notice'
import { errorMessage } from '@/lib/errorMessage'
import { formatDate } from '@/lib/formatDate'
import type { AiJobProgress } from './aiJobs'
import { AiJobStatus } from './AiJobStatus'
import { copilotApi, type AnswerSource } from './copilotApi'

const maxQuestionLength = 500

export function AskCard({ patientId }: { patientId: string }) {
  const { t } = useTranslation()
  const [question, setQuestion] = useState('')
  const [progress, setProgress] = useState<AiJobProgress | null>(null)
  const asking = useRef(false)
  const ask = useMutation({
    mutationFn: (sent: string) => copilotApi.ask(patientId, sent, setProgress),
    onSettled: () => {
      asking.current = false
    },
  })
  const trimmed = question.trim()
  const tooLong = trimmed.length > maxQuestionLength

  function send(sent: string) {
    if (asking.current) return
    asking.current = true
    setProgress(null)
    ask.mutate(sent)
  }

  function submit(event: FormEvent) {
    event.preventDefault()
    if (trimmed !== '' && !tooLong) send(trimmed)
  }

  return (
    <Card asChild className="flex flex-col gap-2.5 md:px-6">
      <section>
        <div className="flex items-center gap-2.5">
          <Icon name="spark" size={24} className="text-main" />
          <h2 className="min-w-0 text-lg leading-snug font-bold">{t('copilot.ask.title')}</h2>
        </div>
        <form noValidate onSubmit={submit} className="flex flex-col gap-3">
          <Field
            label={t('copilot.ask.label')}
            hint={t('copilot.ask.hint')}
            error={tooLong ? t('copilot.ask.tooLong') : undefined}
          >
            {(control) => (
              <input
                {...control}
                autoComplete="off"
                dir={question ? 'auto' : undefined}
                value={question}
                onChange={(e) => setQuestion(e.target.value)}
              />
            )}
          </Field>
          <Button type="submit" className="self-end" disabled={ask.isPending || trimmed === '' || tooLong}>
            {t('copilot.ask.submit')}
          </Button>
        </form>
        {ask.isPending && <AiJobStatus progress={progress} runningText={t('copilot.ask.answering')} />}
        {ask.isError && (
          <ErrorBox
            action={
              <Button variant="second" onClick={() => send(ask.variables)}>
                <Icon name="again" size={18} />
                {t('copilot.retry')}
              </Button>
            }
          >
            {errorMessage(t, ask.error)}
          </ErrorBox>
        )}
        <div aria-live="polite" className="flex flex-col gap-2.5 empty:-mt-2.5">
          {ask.data?.answer && (
            <>
              <p
                dir="auto"
                className="max-w-[70ch] leading-[1.75] text-pretty whitespace-pre-wrap wrap-anywhere lang-ar:text-lg"
              >
                {ask.data.answer}
              </p>
              <p className="text-sm font-semibold wrap-anywhere">{t('copilot.ask.note', { model: ask.data.model })}</p>
            </>
          )}
          {ask.data?.answer === null && (
            <p>{t(ask.data.visitsSearched === 0 ? 'copilot.noVisits' : 'copilot.ask.notFound')}</p>
          )}
        </div>
        {ask.data && ask.data.sources.length > 0 && <Sources sources={ask.data.sources} />}
      </section>
    </Card>
  )
}

function Sources({ sources }: { sources: AnswerSource[] }) {
  const { t, i18n } = useTranslation()

  return (
    <div>
      <h3 className="font-bold">{t('copilot.ask.sources')}</h3>
      <ul>
        {sources.map((source) => (
          <li key={source.number} className="border-t border-line py-2 first:border-t-0">
            <Link
              to={`/visits/${source.visitId}`}
              className="flex min-h-11 items-center font-semibold text-deep underline wrap-anywhere"
            >
              [{source.number}] {formatDate(source.date, i18n.language)} ·{' '}
              {t(`visits.fields.${source.section.toLowerCase()}`)}
            </Link>
            <p dir="auto" className="max-w-[70ch] whitespace-pre-wrap text-muted wrap-anywhere">
              {source.text}
            </p>
          </li>
        ))}
      </ul>
    </div>
  )
}
