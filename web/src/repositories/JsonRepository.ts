import type { Constat, Dossier, Edl, Logement, TypeEdl } from '@/types/edl'
import {
  ajouterConstat,
  completerDossier,
  DossiersStatiques,
  dossierVide,
  idNouveauLogement,
} from './communs'
import type { EdlRepository } from './EdlRepository'
import { validerDossier, validerEdls } from './validation'

const STORAGE_PREFIX = 'agl3d:edls:'
/** Liste des ids des logements construits. */
const CLE_LOGEMENTS = 'agl3d:logements'
/** Dossier complet d'un logement construit. */
const PREFIXE_DOSSIER = 'agl3d:dossier:'

/**
 * Implémentation sans serveur.
 * - Données de référence : fichier statique `<baseUrl>/<dossierId>/<dossierId>.json`, sauf
 *   pour les logements construits, gardés dans `localStorage` (`agl3d:logements` et
 *   `agl3d:dossier:<id>`).
 * - Constats saisis : `localStorage`, clé `agl3d:edls:<dossierId>`.
 * Tout est vérifié à la lecture (`validation.ts`).
 */
export class JsonRepository implements EdlRepository {
  private readonly statiques: DossiersStatiques
  /** Copie en mémoire, utilisée si le navigateur refuse le `localStorage`. */
  private readonly memory = new Map<string, string>()

  constructor(
    baseUrl?: string,
    private readonly storage: Storage | null = safeLocalStorage(),
  ) {
    this.statiques = new DossiersStatiques(baseUrl)
  }

  async getDossier(dossierId: string): Promise<Dossier> {
    if (this.idsLogements().includes(dossierId)) return this.lireLogement(dossierId)
    return this.statiques.get(dossierId)
  }

  async listEdls(dossierId: string): Promise<Edl[]> {
    return this.read(dossierId)
  }

  async saveConstat(dossierId: string, type: TypeEdl, constat: Constat): Promise<Edl> {
    const edls = this.read(dossierId)
    const edl = ajouterConstat(edls, type, constat)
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
    const id = idNouveauLogement(libelle, ids)
    const dossier = dossierVide(id, libelle, adresse)
    // Un ancien logement du même id a pu laisser des constats.
    this.supprimer(STORAGE_PREFIX + id)
    const enregistre = await this.saveLogement(dossier)
    this.ecrire(CLE_LOGEMENTS, JSON.stringify([...ids, id]))
    return enregistre
  }

  async saveLogement(dossier: Dossier): Promise<Dossier> {
    const complet = completerDossier(dossier)
    this.ecrire(PREFIXE_DOSSIER + complet.logement.id, JSON.stringify(complet))
    return complet
  }

  async deleteLogement(dossierId: string): Promise<void> {
    const ids = this.idsLogements().filter((id) => id !== dossierId)
    this.ecrire(CLE_LOGEMENTS, JSON.stringify(ids))
    this.supprimer(PREFIXE_DOSSIER + dossierId)
    this.supprimer(STORAGE_PREFIX + dossierId)
  }

  /** Efface les logements construits et tous les constats gardés dans le navigateur. */
  async resetAll(): Promise<void> {
    const cles = new Set<string>(this.memory.keys())
    try {
      for (let i = 0; i < (this.storage?.length ?? 0); i++) {
        const cle = this.storage?.key(i)
        if (cle) cles.add(cle)
      }
    } catch {
      // Stockage indisponible : la mémoire suffit.
    }
    for (const cle of cles) {
      if (
        cle === CLE_LOGEMENTS ||
        cle.startsWith(PREFIXE_DOSSIER) ||
        cle.startsWith(STORAGE_PREFIX)
      ) {
        this.supprimer(cle)
      }
    }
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
