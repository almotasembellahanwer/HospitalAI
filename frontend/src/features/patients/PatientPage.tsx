import { useMutation, useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Icon } from '@/components/ui/icons'
import { ErrorBox, Loading } from '@/components/ui/notice'
import { AskCard } from '@/features/copilot/AskCard'
import { SummaryCard } from '@/features/copilot/SummaryCard'
import { patientVisitsKey, visitsApi, type VisitListItem } from '@/features/visits/visitsApi'
import { formatAge } from '@/lib/age'
import { errorMessage } from '@/lib/errorMessage'
import { formatDate } from '@/lib/formatDate'
import { initials } from '@/lib/initials'
import { cn } from '@/lib/utils'
import { patientKey, patientsApi, type Patient } from './patientsApi'

export function PatientPage() {
  const { t } = useTranslation()
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const patient = useQuery({ queryKey: patientKey(id), queryFn: () => patientsApi.get(id) })
  const visits = useQuery({ queryKey: patientVisitsKey(id), queryFn: () => visitsApi.list(id) })
  const startVisit = useMutation({
    mutationFn: () => visitsApi.create(id),
    onSuccess: (created) => navigate(`/visits/${created.id}`),
  })

  if (patient.isPending) {
    return (
      <Card className="max-w-6xl">
        <Loading />
      </Card>
    )
  }
  if (patient.isError) return <ErrorBox className="max-w-6xl">{errorMessage(t, patient.error)}</ErrorBox>

  const { allergies, chronicConditions, version } = patient.data

  return (
    <div className="flex max-w-6xl flex-col gap-4 md:gap-5.5">
      <Banner patient={patient.data} starting={startVisit.isPending} onStartVisit={() => startVisit.mutate()} />
      <div className="flex flex-col gap-4 md:gap-5.5 lg:grid lg:grid-cols-[minmax(0,1fr)_16.25rem] lg:items-start">
        <div className="flex min-w-0 flex-col gap-4 md:gap-5.5 lg:col-start-2 lg:row-start-1">
          <Allergies allergies={allergies} />
          {startVisit.isError && <ErrorBox>{errorMessage(t, startVisit.error)}</ErrorBox>}
          <Conditions conditions={chronicConditions} />
        </div>
        <div className="flex min-w-0 flex-col gap-4 md:gap-5.5 lg:col-start-1 lg:row-start-1">
          <SummaryCard patientId={id} patientVersion={version} />
          <AskCard key={id} patientId={id} />
          <Card asChild className="px-0 pb-0">
            <section>
              <h2 className="px-4.5 pb-2.5 text-lg font-bold md:px-6">{t('visits.history')}</h2>
              {visits.isPending && <Loading className="px-4.5 pb-3 md:px-6" />}
              {visits.isError && <ErrorBox className="mx-4.5 mb-3 md:mx-6">{errorMessage(t, visits.error)}</ErrorBox>}
              {visits.data?.length === 0 && <p className="px-4.5 pb-3 text-muted md:px-6">{t('visits.none')}</p>}
              {visits.data && visits.data.length > 0 && (
                <ul className="[&>li:last-child>a]:rounded-b-2xl">
                  {visits.data.map((visit) => (
                    <li key={visit.id} className="@container border-t border-line">
                      <VisitRow visit={visit} />
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </Card>
        </div>
      </div>
    </div>
  )
}

type BannerProps = { patient: Patient; starting: boolean; onStartVisit: () => void }

function Banner({ patient, starting, onStartVisit }: BannerProps) {
  const { t, i18n } = useTranslation()
  const { id, firstName, lastName, mrn, dateOfBirth, sex } = patient
  const facts = [
    [t('patients.mrn'), mrn],
    [t('patients.form.dateOfBirth'), formatDate(dateOfBirth, i18n.language)],
    [t('patients.age'), formatAge(dateOfBirth, new Date(), i18n.language)],
    [t('patients.form.sex'), t(`patients.sex.${sex}`)],
  ]

  return (
    <header
      data-on-banner
      className="flex flex-wrap items-center gap-4.5 rounded-[20px] bg-main p-5 text-white md:gap-y-5.5 md:px-7.5 md:py-7"
    >
      <div className="flex min-w-0 flex-1 basis-60 items-center gap-3.5 md:gap-4.5">
        <span
          aria-hidden="true"
          className="grid size-13 shrink-0 place-items-center rounded-2xl bg-white text-xl font-bold text-main md:size-16 md:text-2xl"
        >
          {initials(firstName, lastName)}
        </span>
        <h1 className="min-w-0 text-[26px] leading-tight font-bold text-balance wrap-anywhere md:text-[34px]">
          <bdi>
            {firstName} {lastName}
          </bdi>
        </h1>
      </div>
      <dl className="grid basis-full grid-cols-[repeat(auto-fit,minmax(min(100%,7rem),1fr))] gap-x-4 gap-y-3 md:order-last md:flex md:flex-wrap md:gap-x-9 md:gap-y-2">
        {facts.map(([term, value]) => (
          <div key={term} className="min-w-0">
            <dt className="text-sm text-label">{term}</dt>
            <dd className="font-semibold wrap-anywhere">
              <bdi className="inline-block">{value}</bdi>
            </dd>
          </div>
        ))}
      </dl>
      <div className="flex basis-full flex-wrap gap-2.5 md:basis-auto">
        <Button asChild variant="onBanner" className="min-h-12 flex-1 md:flex-none">
          <Link to={`/patients/${id}/edit`}>
            <Icon name="edit" size={18} />
            {t('patients.edit')}
          </Link>
        </Button>
        <Button variant="white" className="min-h-12 flex-2 md:flex-none" onClick={onStartVisit} disabled={starting}>
          <Icon name="plus" size={18} />
          {t('visits.start')}
        </Button>
      </div>
    </header>
  )
}

function Allergies({ allergies }: { allergies: string[] }) {
  const { t, i18n } = useTranslation()

  if (allergies.length === 0) {
    return (
      <Card asChild>
        <section>
          <h2 className="mb-1 text-lg font-bold">{t('patients.allergies')}</h2>
          <p className="text-muted">{t('patients.none')}</p>
        </section>
      </Card>
    )
  }

  return (
    <Card asChild className="flex items-center gap-3.5 bg-danger py-4.5 text-white">
      <section>
        <span className="grid size-10 shrink-0 place-items-center rounded-[11px] bg-white text-danger">
          <Icon name="alert" size={21} />
        </span>
        <div className="min-w-0">
          <h2 className="text-[15px] font-medium">{t('patients.allergies')}</h2>
          <p className="text-[21px] leading-snug font-bold wrap-anywhere">
            <bdi>{allergies.join(i18n.language === 'ar' ? '، ' : ', ')}</bdi>
          </p>
        </div>
      </section>
    </Card>
  )
}

function Conditions({ conditions }: { conditions: string[] }) {
  const { t } = useTranslation()

  return (
    <Card asChild>
      <section>
        <h2 className="mb-3 text-lg font-bold">{t('patients.conditions')}</h2>
        {conditions.length === 0 ? (
          <p className="text-muted">{t('patients.none')}</p>
        ) : (
          <ul className="flex flex-wrap gap-2">
            {conditions.map((condition, index) => (
              <li
                key={index}
                className="max-w-full rounded-[10px] bg-pale px-3.5 py-1.5 font-medium text-deep wrap-anywhere"
              >
                <bdi>{condition}</bdi>
              </li>
            ))}
          </ul>
        )}
      </section>
    </Card>
  )
}

function VisitRow({ visit }: { visit: VisitListItem }) {
  const { t, i18n } = useTranslation()
  const draft = visit.status === 'Draft'
  const hasAssessment = visit.assessment.trim() !== ''

  return (
    <Link
      to={`/visits/${visit.id}`}
      className={cn(
        'grid grid-cols-[auto_minmax(0,1fr)_auto] items-center gap-x-3.5 gap-y-0.5 px-4.5 py-3.5 hover:brightness-95 md:px-6',
        draft ? 'bg-draft-pale' : 'bg-white',
      )}
    >
      <span
        className={cn(
          'grid size-[40px] place-items-center rounded-[11px]',
          hasAssessment && 'row-span-2',
          draft ? 'bg-draft text-ink' : 'bg-pale text-deep',
        )}
      >
        <Icon name={draft ? 'edit' : 'check'} size={21} />
      </span>
      <span className={cn('col-start-2 text-sm text-muted', hasAssessment && 'row-start-2')}>
        {formatDate(visit.createdAt, i18n.language)}
      </span>
      {hasAssessment && (
        <span
          dir="auto"
          className="col-span-2 col-start-2 row-start-1 line-clamp-2 font-semibold wrap-anywhere sm:col-span-1 sm:col-start-2"
        >
          {visit.assessment}
        </span>
      )}
      <span
        className={cn(
          'col-start-3 rounded-[9px] px-3 py-0.5 text-sm @max-[14rem]:col-start-2 @max-[14rem]:row-start-3 @max-[14rem]:justify-self-start',
          hasAssessment && 'row-start-2 sm:row-span-2 sm:row-start-1',
          draft ? 'bg-draft font-semibold text-ink' : 'bg-quiet font-medium text-muted',
        )}
      >
        {t(`visits.status.${visit.status}`)}
      </span>
    </Link>
  )
}
