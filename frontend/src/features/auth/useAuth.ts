import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { setLanguage } from '@/lib/i18n'
import { authApi, meKey, type Me } from './authApi'

let lastUserId: string | null = null

export function resetLastUser() {
  lastUserId = null
}

export function useMe() {
  return useQuery({
    queryKey: meKey,
    queryFn: async () => {
      const me = await authApi.me()
      lastUserId = me.id
      return me
    },
    staleTime: Infinity,
  })
}

export function useLogin() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async ({ email, password }: { email: string; password: string }) => {
      await authApi.login(email, password)
      return authApi.me()
    },
    onSuccess: async (me: Me) => {
      if (lastUserId !== null && lastUserId !== me.id) queryClient.clear()
      lastUserId = me.id
      queryClient.setQueryData(meKey, me)
      await setLanguage(me.preferredLanguage)
    },
  })
}

export function useLogout() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async () => {
      try {
        await authApi.logout()
      } catch {
        return
      }
    },
    onSettled: () => {
      resetLastUser()
      queryClient.clear()
    },
  })
}
