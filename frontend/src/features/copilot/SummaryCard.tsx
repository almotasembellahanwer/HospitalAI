import { useQuery } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@/components/ui/button'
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
    <section aria-busy={summary.isFetching} className="flex flex-col gap-2 rounded border p-4">
      <div className="flex items-center justify-between gap-4">
        <h2 className="font-semibold">{t('copilot.summaryTitle')}</h2>
        <Button variant="outline" size="sm" disabled={summary.isFetching} onClick={requestSummary}>
          {summary.isError ? t('copilot.retry') : t('copilot.regenerate')}
        </Button>
      </div>
      {summary.isFetching && <AiJobStatus progress={progress} runningText={t('copilot.summarizing')} />}
      {!summary.isFetching && summary.isError && <p role="alert">{errorMessage(t, summary.error)}</p>}
      {!summary.isFetching && summary.data?.summary === null && <p>{t('copilot.noVisits')}</p>}
      {!summary.isFetching && !summary.isError && summary.data?.summary && (
        <>
          <p dir="auto" className="whitespace-pre-wrap">
            {summary.data.summary}
          </p>
          <p className="text-sm text-neutral-600">
            {t('copilot.summaryNote', { visits: summary.data.visitsUsed, model: summary.data.model })}
          </p>
        </>
      )}
    </section>
  )
}
