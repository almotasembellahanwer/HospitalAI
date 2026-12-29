import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { useNavigate, useParams } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { ErrorBox, Loading } from '@/components/ui/notice'
import { ApiError } from '@/lib/api'
import { errorMessage } from '@/lib/errorMessage'
import { PatientForm } from './PatientForm'
import { valuesOf } from './patientValues'
import { patientEditKey, patientKey, patientListKey, patientsApi, type Patient, type PatientFields } from './patientsApi'
import { saveErrorMessage } from './saveErrorMessage'

export function EditPatientPage() {
  const { t } = useTranslation()
  const { id = '' } = useParams()
  const patient = useQuery({
    queryKey: patientEditKey(id),
    queryFn: () => patientsApi.get(id),
    gcTime: 0,
    staleTime: Infinity,
  })

  if (patient.isPending) {
    return (
      <Card className="max-w-3xl">
        <Loading />
      </Card>
    )
  }
  if (!patient.data) return <ErrorBox className="max-w-3xl">{errorMessage(t, patient.error)}</ErrorBox>
  return (
    <PatientEditor
      key={`${id}-${patient.dataUpdatedAt}`}
      patient={patient.data}
      reloadError={patient.error}
      onReload={() => void patient.refetch()}
    />
  )
}

type EditorProps = { patient: Patient; reloadError: Error | null; onReload: () => void }

function PatientEditor({ patient, reloadError, onReload }: EditorProps) {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const page = `/patients/${patient.id}`
  const update = useMutation({
    mutationFn: (fields: PatientFields) => patientsApi.update(patient.id, patient.version, fields),
    onSuccess: () => {
      void queryClient.resetQueries({ queryKey: patientKey(patient.id) })
      void queryClient.resetQueries({ queryKey: patientListKey })
    },
  })
  const conflict = update.error instanceof ApiError && update.error.status === 409

  return (
    <div className="flex max-w-3xl flex-col gap-4 md:gap-5.5">
      <header>
        <h1 className="text-2xl font-bold">{t('patients.editTitle')}</h1>
        <p className="text-muted">
          <bdi>{patient.mrn}</bdi>
        </p>
      </header>
      <PatientForm
        initial={valuesOf(patient)}
        unchangedIsSaved
        cancelTo={page}
        saving={update.isPending}
        problem={
          update.isError && (
            <ErrorBox
              action={
                conflict && (
                  <Button type="button" variant="second" onClick={onReload}>
                    {t('visits.reload')}
                  </Button>
                )
              }
            >
              <span className="block">{conflict ? t('patients.form.conflict') : saveErrorMessage(t, update.error)}</span>
              {reloadError && <span className="block">{errorMessage(t, reloadError)}</span>}
            </ErrorBox>
          )
        }
        onSave={(fields, done) =>
          update.mutate(fields, { onSuccess: () => navigate(page, { replace: true }), onSettled: done })
        }
      />
    </div>
  )
}
