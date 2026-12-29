import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { DoctorDrawing } from '@/components/DoctorDrawing'
import { Card } from '@/components/ui/card'
import { Icon, type IconName } from '@/components/ui/icons'
import { useMe } from '@/features/auth/useAuth'
import { cn } from '@/lib/utils'

export function DoctorHome() {
  const { t } = useTranslation()
  const fullName = useMe().data?.fullName

  return (
    <div className="flex max-w-6xl flex-col gap-4 md:gap-5.5">
      <header
        data-on-banner
        className="flex items-center gap-4 overflow-hidden rounded-[20px] bg-main px-5 text-white md:px-7.5"
      >
        <div className="min-w-0 flex-1 py-6 md:py-8">
          <h1 className="text-[26px] leading-tight font-bold text-balance md:text-[34px]">{t('pages.doctorHome')}</h1>
          <p className="mt-4 text-label md:mt-6">{t('home.welcome')}</p>
          <p className="text-xl leading-snug font-semibold wrap-anywhere md:text-2xl">
            <bdi>{fullName}</bdi>
          </p>
        </div>
        <DoctorDrawing className="w-52 shrink-0 self-end max-md:hidden lg:w-72" />
      </header>
      <div className="grid gap-4 sm:grid-cols-2 md:gap-5.5">
        <HomeLink to="/patients" icon="people" tile="bg-main text-white">
          {t('home.allPatients')}
        </HomeLink>
        <HomeLink to="/patients/new" icon="plus" tile="bg-pale text-deep">
          {t('patients.new')}
        </HomeLink>
      </div>
    </div>
  )
}

type HomeLinkProps = { to: string; icon: IconName; tile: string; children: string }

function HomeLink({ to, icon, tile, children }: HomeLinkProps) {
  return (
    <Card asChild className="flex min-h-22 items-center gap-4 hover:brightness-95">
      <Link to={to}>
        <span className={cn('grid size-[48px] shrink-0 place-items-center rounded-[13px]', tile)}>
          <Icon name={icon} size={24} />
        </span>
        <span className="min-w-0 flex-1 text-lg leading-snug font-semibold wrap-break-word">{children}</span>
        <Icon name="next" className="text-deep" />
      </Link>
    </Card>
  )
}
