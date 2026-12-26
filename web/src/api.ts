import { useCallback, useEffect, useState } from 'react'

export class ApiError extends Error {
  constructor(message: string, readonly status: number) { super(message) }
}

// Every request goes through here, so every failure has a message a person can read.
export async function api<T = void>(path: string, method = 'GET', body?: unknown): Promise<T> {
  let response: Response
  try {
    response = await fetch('/api' + path, {
      method,
      headers: body === undefined ? {} : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    throw new ApiError('اینترنت قطع است؛ دوباره امتحان کن', 0)
  }
  const text = await response.text()
  if (response.ok) return (text ? JSON.parse(text) : undefined) as T
  let message = response.status === 429 ? 'خیلی سریع بود. کمی صبر کن' : 'مشکلی پیش آمد؛ دوباره امتحان کن'
  try {
    const problem = JSON.parse(text) as { title?: string; errors?: Record<string, string[]> }
    const first = problem.errors && Object.values(problem.errors)[0]?.[0]
    if (first && /[آ-ی]/.test(first)) message = first
    else if (problem.title && /[آ-ی]/.test(problem.title)) message = problem.title
  } catch { /* not JSON: keep the general message */ }
  throw new ApiError(message, response.status)
}

// Loads when the path changes. An answer for an old path is ignored, so fast clicking never shows the wrong day.
export function useApi<T>(path: string | null) {
  const [state, setState] = useState<{ path: string | null; data?: T; error?: ApiError }>({ path: null })
  const [round, setRound] = useState(0)
  useEffect(() => {
    if (!path) return
    let current = true
    api<T>(path).then(
      data => { if (current) setState({ path, data }) },
      error => { if (current) setState({ path, error }) })
    return () => { current = false }
  }, [path, round])
  const reload = useCallback(() => setRound(r => r + 1), [])
  const fresh = state.path === path
  return { data: fresh ? state.data : undefined, error: fresh ? state.error : undefined, reload }
}
