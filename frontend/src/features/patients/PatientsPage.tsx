import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { controlClass } from '@/components/ui/controlClass'
import { Icon } from '@/components/ui/icons'
import { ErrorBox, Loading } from '@/components/ui/notice'
import { errorMessage } from '@/lib/errorMessage'
import { initials } from '@/lib/initials'
import { cn } from '@/lib/utils'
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
    <div className="flex max-w-3xl flex-col gap-4 md:gap-5.5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-bold">{t('pages.patients')}</h1>
        <Button asChild>
          <Link to="/patients/new">
            <Icon name="plus" size={18} />
            {t('patients.new')}
          </Link>
        </Button>
      </div>
      <form role="search" onSubmit={submit} className="flex flex-wrap gap-2.5">
        <input
          type="search"
          aria-label={t('patients.search')}
          placeholder={t('patients.search')}
          maxLength={100}
          value={text}
          onChange={(e) => setText(e.target.value)}
          className={cn(controlClass, 'w-auto flex-1 basis-60 placeholder:text-muted')}
        />
        <Button type="submit" variant="second" className="bg-white max-sm:grow">
          {t('patients.searchSubmit')}
        </Button>
      </form>
      {patients.isPending && (
        <Card>
          <Loading />
        </Card>
      )}
      {patients.isError && <ErrorBox>{errorMessage(t, patients.error)}</ErrorBox>}
      {data && data.items.length === 0 && (
        <Card>
          <p className="text-muted">{t('patients.empty')}</p>
        </Card>
      )}
      {data && data.items.length > 0 && (
        <Card asChild className="p-0">
          <ul className="divide-y divide-line [&>li:first-child>a]:rounded-t-2xl [&>li:last-child>a]:rounded-b-2xl">
            {data.items.map((patient) => (
              <li key={patient.id}>
                <Link
                  to={`/patients/${patient.id}`}
                  className="flex items-center gap-3.5 bg-white px-4.5 py-3 hover:brightness-95 md:px-6"
                >
                  <span
                    aria-hidden="true"
                    className="grid size-11 shrink-0 place-items-center rounded-[11px] bg-pale font-bold text-deep"
                  >
                    {initials(patient.firstName, patient.lastName)}
                  </span>
                  <span className="flex min-w-0 flex-1 flex-wrap items-center justify-between gap-x-4">
                    <bdi className="min-w-0 font-semibold wrap-anywhere">
                      {patient.firstName} {patient.lastName}
                    </bdi>
                    <bdi className="text-sm text-muted">{patient.mrn}</bdi>
                  </span>
                </Link>
              </li>
            ))}
          </ul>
        </Card>
      )}
      {data && pages > 1 && (
        <div className="flex flex-wrap items-center justify-center gap-3">
          <Button
            variant="second"
            className="bg-white"
            disabled={query.page <= 1}
            onClick={() => setQuery({ ...query, page: query.page - 1 })}
          >
            <Icon name="previous" size={18} />
            {t('patients.previous')}
          </Button>
          <span className="text-muted">{t('patients.pageOf', { page: query.page, pages })}</span>
          <Button
            variant="second"
            className="bg-white"
            disabled={query.page >= pages}
            onClick={() => setQuery({ ...query, page: query.page + 1 })}
          >
            {t('patients.next')}
            <Icon name="next" size={18} />
          </Button>
        </div>
      )}
    </div>
  )
}
