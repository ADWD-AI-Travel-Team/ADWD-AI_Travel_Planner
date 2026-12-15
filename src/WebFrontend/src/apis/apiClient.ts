import axios from 'axios'

declare module 'axios' {
  interface AxiosRequestConfig {
    skipCsrf?: boolean
  }

  interface InternalAxiosRequestConfig {
    skipCsrf?: boolean
  }
}

type CsrfTokenResponse = {
  requestToken: string
}

function serializeParams(params: Record<string, unknown>) {
  const searchParams = new URLSearchParams()

  for (const [key, value] of Object.entries(params)) {
    if (value === null || value === undefined) continue

    const values = Array.isArray(value) ? value : [value]
    for (const item of values) {
      if (item !== null && item !== undefined) {
        searchParams.append(key, String(item))
      }
    }
  }

  return searchParams.toString()
}

const apiBaseUrl = (import.meta.env.VITE_API_BASE_URL ?? '/api').replace(/\/$/, '')

const apiClient = axios.create({
  baseURL: apiBaseUrl,
  withCredentials: true,
  paramsSerializer: {
    serialize: serializeParams,
  },
})

let csrfToken: string | undefined
let csrfTokenRequest: Promise<string> | undefined

function getCsrfToken() {
  if (!csrfTokenRequest) {
    csrfTokenRequest = apiClient
      .get<CsrfTokenResponse>('/auth/csrf')
      .then(({ data }) => {
        if (!data.requestToken) {
          throw new Error('The CSRF endpoint returned no request token.')
        }

        csrfToken = data.requestToken
        return data.requestToken
      })
      .finally(() => {
        csrfTokenRequest = undefined
      })
  }

  return csrfTokenRequest
}

apiClient.interceptors.request.use(async (config) => {
  if (config.skipCsrf) return config

  const method = config.method?.toLowerCase()
  if (method && ['get', 'head', 'options'].includes(method)) {
    return config
  }

  config.headers.set('X-CSRF-TOKEN', csrfToken ?? (await getCsrfToken()))
  return config
})

export default apiClient
