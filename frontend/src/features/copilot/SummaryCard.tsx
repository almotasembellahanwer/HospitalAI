import { useQuery } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Icon } from '@/components/ui/icons'
import { ErrorBox } from '@/components/ui/notice'
import { useMe } from '@/features/auth/useAuth'
import { errorMessage } from '@/lib/errorMessage'
import type { AiJobProgress } from './aiJobs'
import { AiJobStatus } from './AiJobStatus'
import { copilotApi, patientSummaryKey } from './copilotApi'

export function SummaryCard({ patientId, patientVersion }: { patientId: string; patientVersion: number }) {
  const { t } = useTranslation()
  // The server writes the summary in the saved language, so the summary is cached per language.
  const language = useMe().data?.preferredLanguage
  const [progress, setProgress] = useState<AiJobProgress | null>(null)
  const refresh = useRef(false)
  const summary = useQuery({
    queryKey: [...patientSummaryKey(patientId), patientVersion, language],
    queryFn: () => {
      const fresh = refresh.current
      refresh.current = false
      setProgress(null)
      return copilotApi.summarize(patientId, fresh, setProgress)
    },
    enabled: language !== undefined,
    // A summary takes the model up to minutes, so it is only made again on request or after signing a visit.
    staleTime: Infinity,
    gcTime: 30 * 60 * 1000,
    retry: false,
  })

  function requestSummary() {
    refresh.current = !summary.isError
    void summary.refetch()
  }

  return (
    <Card asChild className="flex flex-col gap-2.5 md:px-6">
      <section aria-busy={summary.isFetching}>
        <div className="flex items-center gap-2.5">
          <Icon name="spark" size={24} className="text-main" />
          <h2 className="min-w-0 text-lg leading-snug font-bold">{t('copilot.summaryTitle')}</h2>
        </div>
        {summary.isFetching && <AiJobStatus progress={progress} runningText={t('copilot.summarizing')} />}
        {!summary.isFetching && summary.isError && <ErrorBox>{errorMessage(t, summary.error)}</ErrorBox>}
        {!summary.isFetching && summary.data?.summary === null && <p>{t('copilot.noVisits')}</p>}
        {!summary.isFetching && !summary.isError && summary.data?.summary && (
          <p dir="auto" className="max-w-[70ch] leading-[1.75] text-pretty whitespace-pre-wrap wrap-anywhere lang-ar:text-lg">
            {summary.data.summary}
          </p>
        )}
        <div className="mt-2 flex flex-wrap items-center justify-between gap-x-5 gap-y-3">
          {!summary.isFetching && !summary.isError && summary.data?.summary && (
            <p className="min-w-0 flex-1 basis-50 text-sm font-semibold">
              {t('copilot.summaryNote', { visits: summary.data.visitsUsed, model: summary.data.model })}
            </p>
          )}
          <Button variant="second" disabled={summary.isFetching} onClick={requestSummary}>
            <Icon name="again" size={18} />
            {summary.isError ? t('copilot.retry') : t('copilot.regenerate')}
          </Button>
        </div>
      </section>
    </Card>
  )
}
