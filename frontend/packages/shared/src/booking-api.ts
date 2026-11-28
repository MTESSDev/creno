import type { HttpClient } from './http'
import type { DisponibilitesResponse, ModeRencontre, ReservationResponse } from './types'

export interface DisponibilitesQuery {
  equipeCode: string
  profilCode: string
  bureauCode: string
  /** Instant ISO 8601 (UTC). */
  debut: string
  fin: string
  /** Absent : le mode par défaut du profil. */
  mode?: ModeRencontre
}

export interface ReservationRequest {
  equipeCode: string
  profilCode: string
  bureauCode: string
  debutUtc: string
  mode?: ModeRencontre
}

/**
 * Appels de réservation tels qu'exposés par le BFF du portail (`/portal-bff/creno/*`).
 * Le navigateur ne connaît ni Creno.Api ni ses secrets ; l'identité du client est ajoutée côté serveur par le BFF.
 */
export interface BookingApi {
  disponibilites(query: DisponibilitesQuery, signal?: AbortSignal): Promise<DisponibilitesResponse>
  reserver(request: ReservationRequest, signal?: AbortSignal): Promise<ReservationResponse>
  annuler(bookingId: string): Promise<void>
}

export function createBookingApi(http: HttpClient): BookingApi {
  return {
    disponibilites: (query, signal) =>
      http.get<DisponibilitesResponse>('/disponibilites', { ...query }, signal),
    reserver: (request, signal) => http.post<ReservationResponse>('/reservations', request, signal),
    annuler: (bookingId) => http.delete(`/reservations/${encodeURIComponent(bookingId)}`),
  }
}
