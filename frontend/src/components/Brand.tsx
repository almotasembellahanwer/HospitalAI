import { cn } from '@/lib/utils'

export function Brand({ className }: { className?: string }) {
  return (
    <bdi className={cn('text-xl font-bold md:text-[22px]', className)}>
      <span className="text-main">Hospital</span>AI
    </bdi>
  )
}
