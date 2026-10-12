import { useNavigate } from 'react-router'
import { useAuthStore } from '../contexts/auth-store'

export function useRequireLogin() {
  const user = useAuthStore((state) => state.user)
  const navigate = useNavigate()

  return (returnTo: string) => {
    if (user) {
      return true
    }

    navigate('/login', { state: { returnTo } })
    return false
  }
}
