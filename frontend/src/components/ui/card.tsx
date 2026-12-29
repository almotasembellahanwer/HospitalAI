import type { HTMLAttributes } from 'react'
import { Slot } from '@radix-ui/react-slot'
import { cn } from '@/lib/utils'

type Props = HTMLAttributes<HTMLDivElement> & { asChild?: boolean }

export function Card({ className, asChild = false, ...props }: Props) {
  const Comp = asChild ? Slot : 'div'
  return <Comp className={cn('min-w-0 rounded-2xl bg-white p-5 shadow-card', className)} {...props} />
}
