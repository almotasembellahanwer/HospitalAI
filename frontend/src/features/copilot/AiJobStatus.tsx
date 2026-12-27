import { useTranslation } from 'react-i18next'
import type { AiJobProgress } from './aiJobs'

type Props = { progress: AiJobProgress | null; runningText: string }

export function AiJobStatus({ progress, runningText }: Props) {
  const { t } = useTranslation()
  const waiting = progress?.status === 'Queued' && progress.position !== null
  return <p role="status">{waiting ? t('copilot.queued', { position: progress.position }) : runningText}</p>
}
