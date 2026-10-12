import axios from 'axios'
import { create } from 'zustand'
import { getCurrentUser } from '../api/auth-client'
import type { AuthenticatedUser } from '../types/auth'

type AuthStatus = 'idle' | 'loading' | 'ready' | 'error'

interface AuthState {
  user: AuthenticatedUser | null
  status: AuthStatus
  error: string | null
  initialize: () => Promise<void>
  setUser: (user: AuthenticatedUser | null) => void
}

export const useAuthStore = create<AuthState>((set, get) => ({
  user: null,
  status: 'idle',
  error: null,
  initialize: async () => {
    if (get().status === 'loading') {
      return
    }

    set({ status: 'loading', error: null })
    try {
      const user = await getCurrentUser()
      set({ user, status: 'ready', error: null })
    } catch (error) {
      if (axios.isAxiosError(error) && error.response?.status === 401) {
        set({ user: null, status: 'ready', error: null })
        return
      }

      set({
        status: 'error',
        error: 'We could not check your sign-in status. Please try again.',
      })
    }
  },
  setUser: (user) => set({ user, status: 'ready', error: null }),
}))
