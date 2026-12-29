import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { useNavigate } from 'react-router-dom'
import { ErrorBox } from '@/components/ui/notice'
import { PatientForm } from './PatientForm'
import { emptyValues } from './patientValues'
import { patientListKey, patientsApi } from './patientsApi'
import { saveErrorMessage } from './saveErrorMessage'

export function NewPatientPage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const create = useMutation({
    mutationFn: patientsApi.create,
    onSuccess: () => void queryClient.resetQueries({ queryKey: patientListKey }),
  })

  return (
    <div className="flex max-w-3xl flex-col gap-4 md:gap-5.5">
      <h1 className="text-2xl font-bold">{t('patients.new')}</h1>
      <PatientForm
        initial={emptyValues}
        cancelTo="/patients"
        saving={create.isPending}
        problem={create.isError && <ErrorBox>{saveErrorMessage(t, create.error)}</ErrorBox>}
        onSave={(fields, done) =>
          create.mutate(fields, {
            onSuccess: ({ id }) => navigate(`/patients/${id}`, { replace: true }),
            onSettled: done,
          })
        }
      />
    </div>
  )
}
