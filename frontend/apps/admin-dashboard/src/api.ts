import { createAdminApi, createHttpClient } from '@creno/shared'
import { getAuthHeaders } from './auth'

export const adminApi = createAdminApi(createHttpClient({ getHeaders: getAuthHeaders }))
