import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { errorMessage } from '@/lib/errorMessage'
import { patientListKey, patientsApi } from './patientsApi'

export function PatientsPage() {
  const { t } = useTranslation()
  const [text, setText] = useState('')
  const [query, setQuery] = useState({ search: '', page: 1 })
  const patients = useQuery({
    queryKey: [...patientListKey, query],
    queryFn: () => patientsApi.search(query.search, query.page),
    placeholderData: keepPreviousData,
  })

  function submit(event: FormEvent) {
    event.preventDefault()
    setQuery({ search: text.trim(), page: 1 })
  }

  const data = patients.data
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1

  return (
    <div className="flex max-w-3xl flex-col gap-4">
      <div className="flex items-center justify-between gap-4">
        <h1 className="text-xl font-semibold">{t('pages.patients')}</h1>
        <Button asChild>
          <Link to="/patients/new">{t('patients.new')}</Link>
        </Button>
      </div>
      <form role="search" onSubmit={submit} className="flex gap-2">
        <input
          type="search"
          aria-label={t('patients.search')}
          placeholder={t('patients.search')}
          maxLength={100}
          value={text}
          onChange={(e) => setText(e.target.value)}
          className="flex-1 rounded border p-2"
        />
        <Button type="submit">{t('patients.searchSubmit')}</Button>
      </form>
      {patients.isPending && <p role="status">{t('errors.loading')}</p>}
      {patients.isError && <p role="alert">{errorMessage(t, patients.error)}</p>}
      {data && data.items.length === 0 && <p>{t('patients.empty')}</p>}
      {data && data.items.length > 0 && (
        <ul className="divide-y rounded border">
          {data.items.map((patient) => (
            <li key={patient.id}>
              <Link to={`/patients/${patient.id}`} className="flex justify-between gap-4 p-3 hover:bg-neutral-100">
                <bdi className="font-medium">
                  {patient.firstName} {patient.lastName}
                </bdi>
                <bdi className="text-neutral-600">{patient.mrn}</bdi>
              </Link>
            </li>
          ))}
        </ul>
      )}
      {data && pages > 1 && (
        <div className="flex items-center gap-3">
          <Button
            variant="outline"
            size="sm"
            disabled={query.page <= 1}
            onClick={() => setQuery({ ...query, page: query.page - 1 })}
          >
            {t('patients.previous')}
          </Button>
          <span>{t('patients.pageOf', { page: query.page, pages })}</span>
          <Button
            variant="outline"
            size="sm"
            disabled={query.page >= pages}
            onClick={() => setQuery({ ...query, page: query.page + 1 })}
          >
            {t('patients.next')}
          </Button>
        </div>
      )}
    </div>
  )
}
