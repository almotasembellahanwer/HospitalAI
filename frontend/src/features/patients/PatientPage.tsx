import { useMutation, useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { SummaryCard } from '@/features/copilot/SummaryCard'
import { patientVisitsKey, visitsApi } from '@/features/visits/visitsApi'
import { errorMessage } from '@/lib/errorMessage'
import { formatDate } from '@/lib/formatDate'
import { patientKey, patientsApi } from './patientsApi'

export function PatientPage() {
  const { t, i18n } = useTranslation()
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const patient = useQuery({ queryKey: patientKey(id), queryFn: () => patientsApi.get(id) })
  const visits = useQuery({ queryKey: patientVisitsKey(id), queryFn: () => visitsApi.list(id) })
  const startVisit = useMutation({
    mutationFn: () => visitsApi.create(id),
    onSuccess: (created) => navigate(`/visits/${created.id}`),
  })

  if (patient.isPending) return <p role="status">{t('errors.loading')}</p>
  if (patient.isError) return <p role="alert">{errorMessage(t, patient.error)}</p>

  const { firstName, lastName, mrn, dateOfBirth, sex, allergies, chronicConditions, version } = patient.data
  const list = (items: string[]) => (items.length > 0 ? items.join(i18n.language === 'ar' ? '، ' : ', ') : t('patients.none'))

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <header className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-xl font-semibold">
            <bdi>
              {firstName} {lastName}
            </bdi>
          </h1>
          <p className="text-neutral-600">
            <bdi>{mrn}</bdi> · {t(`patients.sex.${sex}`)} · {formatDate(dateOfBirth, i18n.language)}
          </p>
        </div>
        <div className="flex gap-2">
          <Button asChild variant="outline">
            <Link to={`/patients/${id}/edit`}>{t('patients.edit')}</Link>
          </Button>
          <Button onClick={() => startVisit.mutate()} disabled={startVisit.isPending}>
            {t('visits.start')}
          </Button>
        </div>
      </header>
      {startVisit.isError && <p role="alert">{errorMessage(t, startVisit.error)}</p>}

      <dl className="grid grid-cols-2 gap-4 rounded border p-4">
        <div>
          <dt className="text-sm text-neutral-600">{t('patients.allergies')}</dt>
          <dd>
            <bdi>{list(allergies)}</bdi>
          </dd>
        </div>
        <div>
          <dt className="text-sm text-neutral-600">{t('patients.conditions')}</dt>
          <dd>
            <bdi>{list(chronicConditions)}</bdi>
          </dd>
        </div>
      </dl>

      <SummaryCard patientId={id} patientVersion={version} />

      <section className="flex flex-col gap-2">
        <h2 className="font-semibold">{t('visits.history')}</h2>
        {visits.isPending && <p role="status">{t('errors.loading')}</p>}
        {visits.isError && <p role="alert">{errorMessage(t, visits.error)}</p>}
        {visits.data?.length === 0 && <p>{t('visits.none')}</p>}
        {visits.data && visits.data.length > 0 && (
          <ul className="divide-y rounded border">
            {visits.data.map((visit) => (
              <li key={visit.id}>
                <Link to={`/visits/${visit.id}`} className="flex gap-4 p-3 hover:bg-neutral-100">
                  <span className="shrink-0">{formatDate(visit.createdAt, i18n.language)}</span>
                  <span dir="auto" className="flex-1 truncate">
                    {visit.assessment}
                  </span>
                  <span className="shrink-0 text-neutral-600">{t(`visits.status.${visit.status}`)}</span>
                </Link>
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  )
}
