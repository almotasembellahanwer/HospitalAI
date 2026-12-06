import { useEffect, useRef } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { useLocation, useNavigate } from 'react-router-dom'
import { meKey } from '@/features/auth/authApi'
import { setUnauthenticatedHandler } from '@/lib/api'

export function SessionExpiry() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const location = useLocation()
  const current = useRef(location)

  useEffect(() => {
    current.current = location
  }, [location])

  useEffect(() => {
    setUnauthenticatedHandler(() => {
      const { pathname, search } = current.current
      if (pathname === '/login') return
      queryClient.removeQueries({ queryKey: meKey })
      navigate('/login', { replace: true, state: { from: pathname + search } })
    })
    return () => setUnauthenticatedHandler(() => {})
  }, [navigate, queryClient])

  return null
}
