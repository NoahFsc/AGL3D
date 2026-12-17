/**
 * Règles communes aux implémentations de `EdlRepository` (navigateur ou serveur) : dossiers
 * statiques, nouveaux logements, dossier recalculé depuis le plan, ajout d'un constat.
 */
import type { Constat, Dossier, Edl, TypeEdl } from '@/types/edl'
import { cleUnique, elementsDuPlan, slugifier, surfacePlan } from '@/utils/plan'
import { validerDossier } from './validation'

/** Ids pris par les dossiers statiques, à ne pas réutiliser. */
export const IDS_STATIQUES = ['appart-demo']

/** Dossiers statiques `<baseUrl>/<id>/<id>.json`, lus une fois puis gardés en cache. */
export class DossiersStatiques {
  private readonly cache = new Map<string, Promise<Dossier>>()

  constructor(private readonly baseUrl = `${import.meta.env.BASE_URL}data`) {}

  get(dossierId: string): Promise<Dossier> {
    let pending = this.cache.get(dossierId)
    if (!pending) {
      pending = this.fetch(dossierId)
      // On ne garde pas en cache un échec, pour permettre un nouvel essai.
      pending.catch(() => this.cache.delete(dossierId))
      this.cache.set(dossierId, pending)
    }
    return pending
  }

  private async fetch(dossierId: string): Promise<Dossier> {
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
}

/** Id d'un nouveau logement : son libellé en kebab-case, rendu unique. */
export function idNouveauLogement(libelle: string, pris: string[]): string {
  return cleUnique(slugifier(libelle) || 'logement', [...IDS_STATIQUES, ...pris])
}

/** Dossier d'un logement neuf : plan sans pièce. */
export function dossierVide(id: string, libelle: string, adresse: string): Dossier {
  return {
    schemaVersion: 3,
    logement: { id, libelle, adresse, surfaceM2: 0, meuble: false },
    pieces: [],
    elements: [],
    demo: { edls: [] },
    plan: { pieces: [], objets: [] },
  }
}

/**
 * Dossier prêt à enregistrer : `pieces`, `elements` et surface recalculés depuis le plan,
 * puis vérifiés. Lève `DonneesInvalides` plutôt que d'enregistrer un dossier illisible.
 */
export function completerDossier(dossier: Dossier): Dossier {
  // Copie JSON : le dossier reçu peut être un proxy réactif, que structuredClone refuse.
  const copie = JSON.parse(JSON.stringify(dossier)) as Dossier
  const plan = copie.plan ?? { pieces: [], objets: [] }
  const { pieces, elements } = elementsDuPlan(plan)
  const complet: Dossier = {
    ...copie,
    schemaVersion: 3,
    logement: { ...copie.logement, surfaceM2: Math.round(surfacePlan(plan) * 100) / 100 },
    pieces,
    elements,
    plan,
  }
  return validerDossier(complet, `logement "${dossier.logement.id}"`)
}

/**
 * Enregistre `constat` dans l'état des lieux `type`, créé à la date du jour s'il n'existe pas.
 * Remplace le constat existant pour le même élément. Modifie `edls` et renvoie l'état des lieux.
 */
export function ajouterConstat(edls: Edl[], type: TypeEdl, constat: Constat): Edl {
  let edl = edls.find((e) => e.type === type)
  if (!edl) {
    edl = { type, date: new Date().toISOString().slice(0, 10), constats: [] }
    edls.push(edl)
  }
  edl.constats = [...edl.constats.filter((c) => c.elementKey !== constat.elementKey), constat]
  return edl
}
