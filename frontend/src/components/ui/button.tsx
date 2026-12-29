import * as React from 'react'
import { Slot } from '@radix-ui/react-slot'
import { cva, type VariantProps } from 'class-variance-authority'
import { cn } from '@/lib/utils'

const buttonVariants = cva(
  'inline-flex min-h-11 min-w-11 cursor-pointer items-center justify-center gap-2 rounded-xl px-4.5 py-2 text-center font-semibold transition-[background-color,filter] hover:brightness-95 disabled:pointer-events-none disabled:opacity-50',
  {
    variants: {
      variant: {
        main: 'bg-main text-white',
        second: 'bg-pale text-deep',
        plain: 'text-deep hover:bg-pale',
        onBanner: 'border-[1.5px] border-banner-line text-white hover:bg-deep',
        onBannerMain: 'bg-white text-deep',
      },
    },
    defaultVariants: { variant: 'main' },
  },
)

export interface ButtonProps
  extends React.ButtonHTMLAttributes<HTMLButtonElement>,
    VariantProps<typeof buttonVariants> {
  asChild?: boolean
}

export function Button({ className, variant, asChild = false, ...props }: ButtonProps) {
  const Comp = asChild ? Slot : 'button'
  return <Comp className={cn(buttonVariants({ variant }), className)} {...props} />
}
