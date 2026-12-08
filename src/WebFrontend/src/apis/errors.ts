import axios from 'axios'

type ApiProblem = {
  title?: string
  detail?: string
}

export function getApiErrorMessage(error: unknown, fallback: string): string {
  if (axios.isAxiosError<ApiProblem>(error)) {
    return error.response?.data?.detail
      ?? error.response?.data?.title
      ?? fallback
  }

  return error instanceof Error ? error.message : fallback
}
