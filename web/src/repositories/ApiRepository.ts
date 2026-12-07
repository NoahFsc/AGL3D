import type { Constat, Dossier, Edl, Logement, TypeEdl } from '@/types/edl'
import {
  ajouterConstat,
  completerDossier,
  DossiersStatiques,
  dossierVide,
  IDS_STATIQUES,
  idNouveauLogement,
} from './communs'
import type { EdlRepository } from './EdlRepository'
import { validerDossier, validerEdls } from './validation'

/**
 * Implémentation avec le serveur `web/server` (SQLite), sous `/api`.
 * - Logements construits et constats : base du serveur.
 * - Dossiers statiques (la démo) : fichier `<baseUrl>/<id>/<id>.json`, comme sans serveur.
 * Tout est vérifié à la lecture et avant l'envoi (`validation.ts`).
 */
export class ApiRepository implements EdlRepository {
  private readonly statiques: DossiersStatiques

  constructor(
    private readonly apiUrl = `${import.meta.env.BASE_URL}api`,
    baseUrl?: string,
  ) {
    this.statiques = new DossiersStatiques(baseUrl)
  }

  async getDossier(dossierId: string): Promise<Dossier> {
    // La démo est un fichier statique : inutile de la demander au serveur.
    if (IDS_STATIQUES.includes(dossierId)) return this.statiques.get(dossierId)
    const reponse = await this.requete(`/logements/${encodeURIComponent(dossierId)}`, {}, [404])
    if (reponse.status === 404) return this.statiques.get(dossierId)
    return validerDossier(await reponse.json(), `serveur, logement "${dossierId}"`)
  }

  async listEdls(dossierId: string): Promise<Edl[]> {
    const reponse = await this.requete(`/edls/${encodeURIComponent(dossierId)}`)
    return validerEdls(await reponse.json(), `serveur, constats de "${dossierId}"`)
  }

  async saveConstat(dossierId: string, type: TypeEdl, constat: Constat): Promise<Edl> {
    const edls = await this.listEdls(dossierId)
    const edl = ajouterConstat(edls, type, constat)
    await this.ecrireEdls(dossierId, edls)
    return edl
  }

  async loadDemo(dossierId: string): Promise<Edl[]> {
    const dossier = await this.getDossier(dossierId)
    const edls = structuredClone(dossier.demo.edls)
    await this.ecrireEdls(dossierId, edls)
    return edls
  }

  async reset(dossierId: string): Promise<void> {
    await this.requete(`/edls/${encodeURIComponent(dossierId)}`, { method: 'DELETE' })
  }

  async listLogements(): Promise<Logement[]> {
    const reponse = await this.requete('/logements')
    return (await reponse.json()) as Logement[]
  }

  async createLogement(libelle: string, adresse: string): Promise<Dossier> {
    const ids = (await this.listLogements()).map((l) => l.id)
    const dossier = completerDossier(dossierVide(idNouveauLogement(libelle, ids), libelle, adresse))
    await this.requete('/logements', { method: 'POST', body: JSON.stringify(dossier) })
    return dossier
  }

  async saveLogement(dossier: Dossier): Promise<Dossier> {
    const complet = completerDossier(dossier)
    const id = encodeURIComponent(complet.logement.id)
    await this.requete(`/logements/${id}`, { method: 'PUT', body: JSON.stringify(complet) })
    return complet
  }

  async deleteLogement(dossierId: string): Promise<void> {
    await this.requete(`/logements/${encodeURIComponent(dossierId)}`, { method: 'DELETE' })
  }

  async resetAll(): Promise<void> {
    await this.requete('/reset', { method: 'POST' })
  }

  private async ecrireEdls(dossierId: string, edls: Edl[]): Promise<void> {
    const id = encodeURIComponent(dossierId)
    await this.requete(`/edls/${id}`, { method: 'PUT', body: JSON.stringify(edls) })
  }

  /** Appelle l'API ; lève une erreur lisible sauf pour les statuts `acceptes`. */
  private async requete(chemin: string, init: RequestInit = {}, acceptes: number[] = []) {
    const reponse = await fetch(this.apiUrl + chemin, {
      ...init,
      headers: init.body ? { 'Content-Type': 'application/json' } : undefined,
    })
    if (!reponse.ok && !acceptes.includes(reponse.status)) {
      const detail = await reponse.json().then(
        (corps: { erreur?: string }) => corps.erreur ?? '',
        () => '',
      )
      const methode = init.method ?? 'GET'
      throw new Error(`Serveur : ${methode} ${chemin} a répondu ${reponse.status} ${detail}`.trim())
    }
    return reponse
  }
}

/** Vrai si le serveur de l'application répond, en `delai` ms au plus. */
export async function serveurDisponible(
  apiUrl = `${import.meta.env.BASE_URL}api`,
  delai = 1500,
): Promise<boolean> {
  try {
    const reponse = await fetch(`${apiUrl}/health`, { signal: AbortSignal.timeout(delai) })
    if (!reponse.ok) return false
    // Un hébergement statique peut renvoyer index.html avec 200 : on veut la réponse JSON.
    const corps = (await reponse.json()) as { ok?: unknown }
    return corps.ok === true
  } catch {
    return false
  }
}
