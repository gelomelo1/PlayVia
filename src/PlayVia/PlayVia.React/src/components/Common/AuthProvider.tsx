import { useEffect, type PropsWithChildren } from 'react'
import { useAuthStore } from '../../contexts/auth-store'

export function AuthProvider({ children }: PropsWithChildren) {
  const initialize = useAuthStore((state) => state.initialize)

  useEffect(() => {
    void initialize()
  }, [initialize])

  return children
}
