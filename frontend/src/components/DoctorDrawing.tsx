import { cn } from '@/lib/utils'

export function DoctorDrawing({ className }: { className?: string }) {
  return (
    <svg
      data-drawing
      aria-hidden="true"
      focusable="false"
      viewBox="0 0 300 220"
      className={cn('block h-auto max-w-full', className)}
    >
      <circle cx="150" cy="130" r="104" fill="#2f7be6" />
      <circle cx="150" cy="130" r="74" fill="#4b90ee" />
      <path d="M58 220c0-52 32-72 72-78h40c40 6 72 26 72 78z" fill="#ffffff" />
      <path d="M170 142c40 6 72 26 72 78h-52z" fill="#dce8fb" />
      <path d="M128 142l22 44 22-44z" fill="#8fbdf7" />
      <path d="M136 112h28v30c0 9-28 9-28 0z" fill="#dc9f77" />
      <ellipse cx="150" cy="84" rx="30" ry="35" fill="#f3c19b" />
      <circle cx="120" cy="88" r="6" fill="#f3c19b" />
      <circle cx="180" cy="88" r="6" fill="#e8b08a" />
      <path
        d="M119 84c-7-38 12-52 34-52 24 0 36 20 28 52-3-14-9-20-16-22-14 4-30 3-38-1-5 5-7 12-8 23z"
        fill="#22304f"
      />
      <circle cx="139" cy="87" r="2.6" fill="#22304f" />
      <circle cx="161" cy="87" r="2.6" fill="#22304f" />
      <path d="M140 101c6 6 14 6 20 0" fill="none" stroke="#a8573a" strokeWidth="2.5" strokeLinecap="round" />
      <path
        d="M128 142l-13 26 26 32 9-14zM172 142l13 26-26 32-9-14z"
        fill="#f2f7ff"
        stroke="#c4d7f5"
        strokeWidth="1.5"
        strokeLinejoin="round"
      />
      <path
        d="M124 146c-8 26 0 40 12 46M176 146c6 18 6 26 4 38"
        fill="none"
        stroke="#22304f"
        strokeWidth="4"
        strokeLinecap="round"
      />
      <circle cx="180" cy="192" r="8" fill="#22304f" />
      <circle cx="180" cy="192" r="4" fill="#c9d6ea" />
      <g transform="rotate(-8 92 186)">
        <rect x="66" y="152" width="50" height="66" rx="6" fill="#ffcf5c" />
        <rect x="72" y="160" width="38" height="58" rx="3" fill="#ffffff" />
        <rect x="82" y="147" width="18" height="10" rx="3" fill="#22304f" />
        <path d="M78 172h26M78 182h26M78 192h16" stroke="#9db7dd" strokeWidth="3" strokeLinecap="round" />
      </g>
      <path d="M104 204c10-8 20-6 22 2s-8 14-22 14z" fill="#f3c19b" />
      <rect x="228" y="44" width="44" height="44" rx="13" fill="#ffffff" />
      <path d="M250 55v22M239 66h22" stroke="#0b5cd5" strokeWidth="6" strokeLinecap="round" />
      <rect x="26" y="64" width="50" height="40" rx="12" fill="#ffffff" />
      <path
        d="M34 85h8l5-10 7 18 5-8h9"
        fill="none"
        stroke="#0b5cd5"
        strokeWidth="3.5"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  )
}
