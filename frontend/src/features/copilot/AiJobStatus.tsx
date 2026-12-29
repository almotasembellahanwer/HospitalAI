import { useTranslation } from 'react-i18next'
import { Loading } from '@/components/ui/notice'
import type { AiJobProgress } from './aiJobs'

type Props = { progress: AiJobProgress | null; runningText: string }

export function AiJobStatus({ progress, runningText }: Props) {
  const { t } = useTranslation()
  const waiting = progress?.status === 'Queued' && progress.position !== null
  return <Loading>{waiting ? t('copilot.queued', { position: progress.position }) : runningText}</Loading>
}
