/** Corps d'erreur RFC 9457 (ProblemDetails) retourné par Creno.Api. */
export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  /** Présent pour les erreurs de validation (400) : champ -> messages. */
  errors?: Record<string, string[]>
}

export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? `Erreur HTTP ${status}`)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
  }

  /** Messages d'un champ (comparaison insensible à la casse : l'API nomme les champs en PascalCase). */
  fieldErrors(field: string): string[] {
    const entry = Object.entries(this.problem.errors ?? {}).find(([key]) => key.toLowerCase() === field.toLowerCase())
    return entry?.[1] ?? []
  }
}

export type HeadersProvider = () => Record<string, string> | Promise<Record<string, string>>

export interface HttpClientOptions {
  /** Préfixe de toutes les routes (ex. `/portal-bff/creno`). Vide par défaut. */
  baseUrl?: string
  /** En-têtes ajoutés à chaque requête (authentification du dashboard, par exemple). */
  getHeaders?: HeadersProvider
  fetchImpl?: typeof fetch
}

type Query = Record<string, string | number | boolean | null | undefined>

export interface HttpClient {
  get<T>(path: string, query?: Query, signal?: AbortSignal): Promise<T>
  post<T>(path: string, body?: unknown, signal?: AbortSignal): Promise<T>
  put<T>(path: string, body?: unknown, signal?: AbortSignal): Promise<T>
  delete(path: string, query?: Query, signal?: AbortSignal): Promise<void>
}

/** Client HTTP léger au-dessus de `fetch` : JSON, ProblemDetails -> `ApiError`, 204 -> `undefined`. */
export function createHttpClient(options: HttpClientOptions = {}): HttpClient {
  const baseUrl = (options.baseUrl ?? '').replace(/\/+$/, '')
  const fetchImpl = options.fetchImpl ?? ((...args: Parameters<typeof fetch>) => fetch(...args))

  function buildUrl(path: string, query?: Query): string {
    const search = new URLSearchParams()
    for (const [key, value] of Object.entries(query ?? {})) {
      if (value !== undefined && value !== null && value !== '') search.set(key, String(value))
    }
    const qs = search.toString()
    return `${baseUrl}${path}${qs ? `?${qs}` : ''}`
  }

  async function request<T>(method: string, path: string, query?: Query, body?: unknown, signal?: AbortSignal): Promise<T> {
    const headers: Record<string, string> = { Accept: 'application/json', ...(await options.getHeaders?.()) }
    if (body !== undefined) headers['Content-Type'] = 'application/json'

    const init: RequestInit = { method, headers, credentials: 'same-origin' }
    if (body !== undefined) init.body = JSON.stringify(body)
    if (signal) init.signal = signal
    const response = await fetchImpl(buildUrl(path, query), init)

    if (response.status === 204) return undefined as T
    const text = await response.text()
    const payload = text ? safeParse(text) : undefined

    if (!response.ok) {
      const problem = (payload && typeof payload === 'object' ? payload : {}) as ProblemDetails
      throw new ApiError(response.status, { ...problem, status: problem.status ?? response.status })
    }
    return payload as T
  }

  return {
    get: (path, query, signal) => request('GET', path, query, undefined, signal),
    post: (path, body, signal) => request('POST', path, undefined, body ?? {}, signal),
    put: (path, body, signal) => request('PUT', path, undefined, body ?? {}, signal),
    delete: async (path, query, signal) => {
      await request('DELETE', path, query, undefined, signal)
    },
  }
}

function safeParse(text: string): unknown {
  try {
    return JSON.parse(text)
  } catch {
    return { title: text.slice(0, 200) }
  }
}
