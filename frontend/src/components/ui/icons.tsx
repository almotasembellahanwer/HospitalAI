import { cn } from '@/lib/utils'

const paths = {
  home: <path d="M4 11l8-7 8 7v9h-5v-6H9v6H4z" />,
  people: (
    <>
      <circle cx="9" cy="8" r="3.5" />
      <path d="M3 20c0-3.5 2.5-6 6-6s6 2.5 6 6" />
      <path d="M16 5a3.5 3.5 0 0 1 0 6.5M18 14.5c2 .8 3 2.8 3 5.5" />
    </>
  ),
  alert: (
    <>
      <path d="M12 4l9 16H3z" />
      <path d="M12 10v4M12 17v.01" />
    </>
  ),
  spark: (
    <>
      <path d="M11 4l1.8 5.2L18 11l-5.2 1.8L11 18l-1.8-5.2L4 11l5.2-1.8z" />
      <path d="M18.5 16v4M16.5 18h4" />
    </>
  ),
  edit: <path d="M4 20l1-4L16 5l3 3L8 19z" />,
  plus: <path d="M12 5v14M5 12h14" />,
  again: <path d="M19 12a7 7 0 1 1-2-5l2 2M19 4v5h-5" />,
  out: <path d="M10 4H5v16h5M14 8l4 4-4 4M18 12H9" />,
  check: <path d="M5 12.5l4.5 4.5L19 7.5" />,
  back: <path d="M19 12H5M11 6l-6 6 6 6" />,
  previous: <path d="M15 6l-6 6 6 6" />,
  next: <path d="M9 6l6 6-6 6" />,
  spinner: <path d="M12 4a8 8 0 1 1-8 8" />,
}

export type IconName = keyof typeof paths

const directional: IconName[] = ['out', 'back', 'previous', 'next']

type Props = { name: IconName; size?: number; className?: string }

export function Icon({ name, size = 20, className }: Props) {
  return (
    <svg
      aria-hidden="true"
      focusable="false"
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.8"
      strokeLinecap="round"
      strokeLinejoin="round"
      className={cn('shrink-0', directional.includes(name) && 'rtl:-scale-x-100', className)}
    >
      {paths[name]}
    </svg>
  )
}
