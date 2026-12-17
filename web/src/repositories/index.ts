import { shallowRef } from 'vue'
import { ApiRepository, serveurDisponible } from './ApiRepository'
import type { EdlRepository } from './EdlRepository'
import { JsonRepository } from './JsonRepository'

export type { EdlRepository } from './EdlRepository'

/** Où sont enregistrées les données : `null` tant que le serveur n'a pas été interrogé. */
export type Stockage = 'serveur' | 'appareil'

/** Stockage actif, pour l'afficher dans l'en-tête. */
export const stockageActif = shallowRef<Stockage | null>(null)

/** Le serveur s'il répond au démarrage, sinon le navigateur (`localStorage`). */
const choix: Promise<EdlRepository> = serveurDisponible().then((ok) => {
  stockageActif.value = ok ? 'serveur' : 'appareil'
  if (!ok) console.info('[AGL3D] Serveur absent : données enregistrées dans le navigateur')
  return ok ? new ApiRepository() : new JsonRepository()
})

/** Chaque appel attend le choix du stockage, puis passe à l'implémentation retenue. */
function differer<K extends keyof EdlRepository>(methode: K): EdlRepository[K] {
  return (async (...args: unknown[]) => {
    const repo = await choix
    return (repo[methode] as (...a: unknown[]) => unknown).apply(repo, args)
  }) as EdlRepository[K]
}

/** Implémentation utilisée par l'application. */
export const edlRepository: EdlRepository = {
  getDossier: differer('getDossier'),
  listEdls: differer('listEdls'),
  saveConstat: differer('saveConstat'),
  loadDemo: differer('loadDemo'),
  reset: differer('reset'),
  listLogements: differer('listLogements'),
  createLogement: differer('createLogement'),
  saveLogement: differer('saveLogement'),
  deleteLogement: differer('deleteLogement'),
  resetAll: differer('resetAll'),
}
