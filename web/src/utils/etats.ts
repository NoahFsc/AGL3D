/** Libellés, couleurs et formats partagés par les fiches et les listes. */
import type { Etat, Releve } from '@/types/edl'

export const BADGES_ETAT: Record<Etat, { label: string; classes: string }> = {
  bon: { label: 'Bon', classes: 'bg-bon-100 text-bon-500' },
  usage: { label: 'Usage', classes: 'bg-usage-100 text-usage-500' },
  mauvais: { label: 'Mauvais', classes: 'bg-mauvais-100 text-mauvais-500' },
}

/** Nombre au format français, jusqu'à 3 décimales. */
export function formaterNombre(valeur: number): string {
  return valeur.toLocaleString('fr-FR', { maximumFractionDigits: 3 })
}

/** Index d'un compteur avec son unité, ex. `1 234,5 m³`. */
export function formaterReleve(releve: Releve): string {
  return `${formaterNombre(releve.valeur)} ${releve.unite}`
}

/** Date ISO `AAAA-MM-JJ` en toutes lettres, ex. `3 mars 2026`. */
export function formaterDate(iso: string): string {
  return new Date(`${iso}T00:00:00`).toLocaleDateString('fr-FR', { dateStyle: 'long' })
}
