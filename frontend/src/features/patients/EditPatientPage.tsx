import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { useNavigate, useParams } from 'react-router-dom'
import { Button } from '@/components/ui/button'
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

  if (patient.isPending) return <p role="status">{t('errors.loading')}</p>
  if (!patient.data) return <p role="alert">{errorMessage(t, patient.error)}</p>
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
    <div className="flex max-w-3xl flex-col gap-4">
      <header>
        <h1 className="text-xl font-semibold">{t('patients.editTitle')}</h1>
        <p className="text-neutral-600">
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
            <div role="alert" className="flex items-center gap-3">
              <span>{conflict ? t('patients.form.conflict') : saveErrorMessage(t, update.error)}</span>
              {reloadError && <span>{errorMessage(t, reloadError)}</span>}
              {conflict && (
                <Button type="button" variant="outline" size="sm" onClick={onReload}>
                  {t('visits.reload')}
                </Button>
              )}
            </div>
          )
        }
        onSave={(fields, done) =>
          update.mutate(fields, { onSuccess: () => navigate(page, { replace: true }), onSettled: done })
        }
      />
    </div>
  )
}
