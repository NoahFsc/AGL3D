import type { Constat, Dossier, Edl, Logement, TypeEdl } from '@/types/edl'
import { cleUnique, elementsDuPlan, slugifier, surfacePlan } from '@/utils/plan'
import type { EdlRepository } from './EdlRepository'
import { validerDossier, validerEdls } from './validation'

const STORAGE_PREFIX = 'agl3d:edls:'
/** Liste des ids des logements construits. */
const CLE_LOGEMENTS = 'agl3d:logements'
/** Dossier complet d'un logement construit. */
const PREFIXE_DOSSIER = 'agl3d:dossier:'
/** Ids pris par les dossiers statiques, à ne pas réutiliser. */
const IDS_STATIQUES = ['appart-demo']

/**
 * Implémentation sans serveur.
 * - Données de référence : fichier statique `<baseUrl>/<dossierId>/<dossierId>.json`, sauf
 *   pour les logements construits, gardés dans `localStorage` (`agl3d:logements` et
 *   `agl3d:dossier:<id>`).
 * - Constats saisis : `localStorage`, clé `agl3d:edls:<dossierId>`.
 * Tout est vérifié à la lecture (`validation.ts`).
 */
export class JsonRepository implements EdlRepository {
  private readonly cache = new Map<string, Promise<Dossier>>()
  /** Copie en mémoire, utilisée si le navigateur refuse le `localStorage`. */
  private readonly memory = new Map<string, string>()

  constructor(
    private readonly baseUrl = `${import.meta.env.BASE_URL}data`,
    private readonly storage: Storage | null = safeLocalStorage(),
  ) {}

  async getDossier(dossierId: string): Promise<Dossier> {
    if (this.idsLogements().includes(dossierId)) return this.lireLogement(dossierId)
    let pending = this.cache.get(dossierId)
    if (!pending) {
      pending = this.fetchDossier(dossierId)
      // On ne garde pas en cache un échec, pour permettre un nouvel essai.
      pending.catch(() => this.cache.delete(dossierId))
      this.cache.set(dossierId, pending)
    }
    return pending
  }

  async listEdls(dossierId: string): Promise<Edl[]> {
    return this.read(dossierId)
  }

  async saveConstat(dossierId: string, type: TypeEdl, constat: Constat): Promise<Edl> {
    const edls = this.read(dossierId)
    let edl = edls.find((e) => e.type === type)
    if (!edl) {
      edl = { type, date: new Date().toISOString().slice(0, 10), constats: [] }
      edls.push(edl)
    }
    edl.constats = [...edl.constats.filter((c) => c.elementKey !== constat.elementKey), constat]
    this.write(dossierId, edls)
    return edl
  }

  async loadDemo(dossierId: string): Promise<Edl[]> {
    const dossier = await this.getDossier(dossierId)
    const edls = structuredClone(dossier.demo.edls)
    this.write(dossierId, edls)
    return edls
  }

  async reset(dossierId: string): Promise<void> {
    this.supprimer(STORAGE_PREFIX + dossierId)
  }

  /* ------------------------ Logements construits ------------------------ */

  async listLogements(): Promise<Logement[]> {
    const logements: Logement[] = []
    for (const id of this.idsLogements()) {
      try {
        logements.push(this.lireLogement(id).logement)
      } catch (e) {
        console.warn(`[JsonRepository] Logement "${id}" illisible, ignoré`, e)
      }
    }
    return logements
  }

  async createLogement(libelle: string, adresse: string): Promise<Dossier> {
    const ids = this.idsLogements()
    const id = cleUnique(slugifier(libelle) || 'logement', [...IDS_STATIQUES, ...ids])
    const dossier: Dossier = {
      schemaVersion: 3,
      logement: { id, libelle, adresse, surfaceM2: 0, meuble: false },
      pieces: [],
      elements: [],
      demo: { edls: [] },
      plan: { pieces: [], objets: [] },
    }
    // Un ancien logement du même id a pu laisser des constats.
    this.supprimer(STORAGE_PREFIX + id)
    const enregistre = await this.saveLogement(dossier)
    this.ecrire(CLE_LOGEMENTS, JSON.stringify([...ids, id]))
    return enregistre
  }

  async saveLogement(dossier: Dossier): Promise<Dossier> {
    // Copie JSON : le dossier reçu peut être un proxy réactif, que structuredClone refuse.
    const copie = JSON.parse(JSON.stringify(dossier)) as Dossier
    const plan = copie.plan ?? { pieces: [], objets: [] }
    const { pieces, elements } = elementsDuPlan(plan)
    const surface = Math.round(surfacePlan(plan) * 100) / 100
    const complet: Dossier = {
      ...copie,
      schemaVersion: 3,
      logement: { ...copie.logement, surfaceM2: surface },
      pieces,
      elements,
      plan,
    }
    // Vérifie avant d'écrire, pour ne jamais enregistrer un dossier illisible.
    validerDossier(complet, `logement "${dossier.logement.id}"`)
    this.ecrire(PREFIXE_DOSSIER + dossier.logement.id, JSON.stringify(complet))
    return complet
  }

  async deleteLogement(dossierId: string): Promise<void> {
    const ids = this.idsLogements().filter((id) => id !== dossierId)
    this.ecrire(CLE_LOGEMENTS, JSON.stringify(ids))
    this.supprimer(PREFIXE_DOSSIER + dossierId)
    this.supprimer(STORAGE_PREFIX + dossierId)
  }

  private idsLogements(): string[] {
    const raw = this.lire(CLE_LOGEMENTS)
    if (!raw) return []
    try {
      const ids: unknown = JSON.parse(raw)
      if (Array.isArray(ids)) return ids.filter((id): id is string => typeof id === 'string')
    } catch {
      // Liste illisible : on repart d'une liste vide.
    }
    console.warn('[JsonRepository] Liste des logements illisible, ignorée')
    return []
  }

  private lireLogement(dossierId: string): Dossier {
    const cle = PREFIXE_DOSSIER + dossierId
    const raw = this.lire(cle)
    if (!raw) throw new Error(`Logement "${dossierId}" introuvable dans le navigateur`)
    return validerDossier(JSON.parse(raw), `localStorage "${cle}"`)
  }

  /* ------------------------------ Stockage ------------------------------ */

  private async fetchDossier(dossierId: string): Promise<Dossier> {
    const id = encodeURIComponent(dossierId)
    const url = `${this.baseUrl}/${id}/${id}.json`
    const response = await fetch(url)
    if (!response.ok) {
      throw new Error(`Dossier "${dossierId}" introuvable (${response.status} sur ${url})`)
    }
    let data: unknown
    try {
      data = await response.json()
    } catch (e) {
      throw new Error(`Dossier "${dossierId}" : ${url} n'est pas du JSON valide`, { cause: e })
    }
    return validerDossier(data, url)
  }

  private read(dossierId: string): Edl[] {
    const key = STORAGE_PREFIX + dossierId
    const raw = this.lire(key)
    if (raw) {
      try {
        return validerEdls(JSON.parse(raw), `localStorage "${key}"`)
      } catch (e) {
        // Contenu illisible : le prochain enregistrement le remplace.
        console.warn('[JsonRepository] Constats du navigateur ignorés', e)
      }
    }
    return []
  }

  private write(dossierId: string, edls: Edl[]): void {
    this.ecrire(STORAGE_PREFIX + dossierId, JSON.stringify(edls))
  }

  /** Lit une clé du navigateur, ou sa copie en mémoire si le stockage est indisponible. */
  private lire(cle: string): string | null {
    try {
      const raw = this.storage?.getItem(cle)
      if (raw !== null && raw !== undefined) return raw
    } catch {
      // Stockage indisponible : on se rabat sur la mémoire.
    }
    return this.memory.get(cle) ?? null
  }

  private ecrire(cle: string, valeur: string): void {
    this.memory.set(cle, valeur)
    try {
      this.storage?.setItem(cle, valeur)
    } catch (e) {
      // Navigation privée ou quota dépassé : les données restent en mémoire pour la session.
      console.warn(`[JsonRepository] "${cle}" non enregistré dans le navigateur`, e)
    }
  }

  private supprimer(cle: string): void {
    this.memory.delete(cle)
    try {
      this.storage?.removeItem(cle)
    } catch {
      // Stockage indisponible : la copie en mémoire suffit.
    }
  }
}

function safeLocalStorage(): Storage | null {
  try {
    return window.localStorage
  } catch {
    return null
  }
}
