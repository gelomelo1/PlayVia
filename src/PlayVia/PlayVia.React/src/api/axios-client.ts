import axios, { type AxiosRequestConfig } from 'axios'

export const apiClient = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL ?? '/',
  withCredentials: true,
  headers: {
    Accept: 'application/json',
  },
})

let csrfToken: string | null = null
let csrfRequest: Promise<string> | null = null

export function invalidateCsrfToken() {
  csrfToken = null
  csrfRequest = null
}

async function getCsrfToken() {
  if (csrfToken) {
    return csrfToken
  }

  csrfRequest ??= apiClient
    .get<{ token: string }>('/api/auth/csrf')
    .then(({ data }) => {
      if (!data.token) {
        throw new Error('The API did not provide an antiforgery token.')
      }
      csrfToken = data.token
      return data.token
    })
    .finally(() => {
      csrfRequest = null
    })
  return csrfRequest
}

apiClient.interceptors.request.use(async (config) => {
  const method = config.method?.toLowerCase()
  if (!method || !['post', 'put', 'patch', 'delete'].includes(method)) {
    return config
  }

  config.headers.set('X-CSRF-TOKEN', await getCsrfToken())
  return config
})

apiClient.interceptors.response.use(
  (response) => response,
  (error: unknown) => Promise.reject(error),
)

export const customInstance = <T>(
  config: AxiosRequestConfig,
  options?: AxiosRequestConfig,
): Promise<T> => {
  return apiClient({ ...config, ...options }).then(({ data }) => data)
}
