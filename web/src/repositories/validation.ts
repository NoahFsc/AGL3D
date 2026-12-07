/** Vérifie la forme du fichier `<dossier>.json` et des constats lus dans le navigateur. */
import { CATEGORIES, ETATS, type Dossier, type Edl } from '@/types/edl'

const ROTATIONS = [0, 90, 180, 270]
const KEBAB = /^[a-z0-9]+(-[a-z0-9]+)*$/
const CLE_ELEMENT = /^([a-z0-9]+(?:-[a-z0-9]+)*)\.[a-z0-9]+(-[a-z0-9]+)*$/
const DATE_ISO = /^\d{4}-\d{2}-\d{2}$/

/** Données invalides : `problemes` liste chaque erreur avec son chemin dans le JSON. */
export class DonneesInvalides extends Error {
  constructor(
    source: string,
    readonly problemes: string[],
  ) {
    const apercu = problemes.slice(0, 5).join('\n- ')
    const reste = problemes.length > 5 ? `\n… et ${problemes.length - 5} autre(s)` : ''
    super(`${source} invalide :\n- ${apercu}${reste}`)
    this.name = 'DonneesInvalides'
  }
}

type Objet = Record<string, unknown>

function estObjet(v: unknown): v is Objet {
  return typeof v === 'object' && v !== null && !Array.isArray(v)
}

/** Accumule les erreurs au lieu de s'arrêter à la première. */
class Verif {
  readonly problemes: string[] = []

  ajouter(chemin: string, message: string): void {
    this.problemes.push(`${chemin} : ${message}`)
  }

  objet(v: unknown, chemin: string): v is Objet {
    if (estObjet(v)) return true
    this.ajouter(chemin, 'objet attendu')
    return false
  }

  tableau(v: unknown, chemin: string): v is unknown[] {
    if (Array.isArray(v)) return true
    this.ajouter(chemin, 'tableau attendu')
    return false
  }

  texte(v: unknown, chemin: string, nonVide = true): v is string {
    if (typeof v === 'string' && (!nonVide || v.trim() !== '')) return true
    this.ajouter(chemin, nonVide ? 'texte non vide attendu' : 'texte attendu')
    return false
  }

  nombre(v: unknown, chemin: string): v is number {
    if (typeof v === 'number' && Number.isFinite(v)) return true
    this.ajouter(chemin, 'nombre attendu')
    return false
  }

  parmi(v: unknown, valeurs: readonly string[], chemin: string): boolean {
    if (typeof v === 'string' && valeurs.includes(v)) return true
    this.ajouter(chemin, `${JSON.stringify(v)} au lieu de ${valeurs.join(', ')}`)
    return false
  }
}

/**
 * Vérifie le contenu de `<dossier>.json` et le renvoie typé.
 * Lève `DonneesInvalides` avec la liste des problèmes trouvés.
 */
export function validerDossier(data: unknown, source: string): Dossier {
  const v = new Verif()
  if (!v.objet(data, 'racine')) throw new DonneesInvalides(source, v.problemes)

  if (data.schemaVersion !== 2 && data.schemaVersion !== 3) {
    v.ajouter('schemaVersion', `2 ou 3 attendu, ${JSON.stringify(data.schemaVersion)} trouvé`)
  }

  const logement = data.logement
  if (v.objet(logement, 'logement')) {
    v.texte(logement.id, 'logement.id')
    v.texte(logement.libelle, 'logement.libelle')
    v.texte(logement.adresse, 'logement.adresse')
    v.nombre(logement.surfaceM2, 'logement.surfaceM2')
    if (typeof logement.meuble !== 'boolean') v.ajouter('logement.meuble', 'booléen attendu')
  }

  const pieces = new Set<string>()
  if (v.tableau(data.pieces, 'pieces')) {
    data.pieces.forEach((p, i) => {
      const chemin = `pieces[${i}]`
      if (!v.objet(p, chemin)) return
      if (v.texte(p.key, `${chemin}.key`)) {
        if (!KEBAB.test(p.key)) v.ajouter(`${chemin}.key`, `"${p.key}" n'est pas en kebab-case`)
        if (pieces.has(p.key)) v.ajouter(`${chemin}.key`, `"${p.key}" en double`)
        pieces.add(p.key)
      }
      v.texte(p.label, `${chemin}.label`)
    })
  }

  const elements = new Set<string>()
  if (v.tableau(data.elements, 'elements')) {
    data.elements.forEach((e, i) => {
      const chemin = `elements[${i}]`
      if (!v.objet(e, chemin)) return
      if (v.texte(e.key, `${chemin}.key`)) {
        const format = CLE_ELEMENT.exec(e.key)
        if (!format) {
          v.ajouter(`${chemin}.key`, `"${e.key}" ne suit pas <piece>.<element> en kebab-case`)
        } else if (format[1] !== e.pieceKey) {
          v.ajouter(`${chemin}.key`, `"${e.key}" ne commence pas par sa pièce "${e.pieceKey}"`)
        }
        if (elements.has(e.key)) v.ajouter(`${chemin}.key`, `"${e.key}" en double`)
        elements.add(e.key)
      }
      if (v.texte(e.pieceKey, `${chemin}.pieceKey`) && !pieces.has(e.pieceKey)) {
        v.ajouter(`${chemin}.pieceKey`, `pièce "${e.pieceKey}" absente de pieces`)
      }
      v.texte(e.label, `${chemin}.label`)
      v.parmi(e.categorie, CATEGORIES, `${chemin}.categorie`)
      if (e.categorie === 'compteur') v.texte(e.unite, `${chemin}.unite`)
      else if (e.unite !== undefined) v.ajouter(`${chemin}.unite`, 'réservé aux compteurs')
    })
  }

  if (v.objet(data.demo, 'demo')) verifierEdls(v, data.demo.edls, 'demo.edls', elements)
  if (data.plan !== undefined) verifierPlan(v, data.plan)

  if (v.problemes.length > 0) throw new DonneesInvalides(source, v.problemes)
  return data as unknown as Dossier
}

/** Plan d'un logement construit : pièces sans chevauchement de clé, objets rattachés. */
function verifierPlan(v: Verif, plan: unknown): void {
  if (!v.objet(plan, 'plan')) return
  const pieces = new Set<string>()
  if (v.tableau(plan.pieces, 'plan.pieces')) {
    plan.pieces.forEach((p, i) => {
      const chemin = `plan.pieces[${i}]`
      if (!v.objet(p, chemin)) return
      if (v.texte(p.key, `${chemin}.key`)) {
        if (!KEBAB.test(p.key) || p.key === 'overview') {
          v.ajouter(`${chemin}.key`, `"${p.key}" n'est pas une clé de pièce valide`)
        }
        if (pieces.has(p.key)) v.ajouter(`${chemin}.key`, `"${p.key}" en double`)
        pieces.add(p.key)
      }
      v.texte(p.label, `${chemin}.label`)
      v.nombre(p.x, `${chemin}.x`)
      v.nombre(p.z, `${chemin}.z`)
      if (v.nombre(p.largeur, `${chemin}.largeur`) && p.largeur <= 0) {
        v.ajouter(`${chemin}.largeur`, 'nombre positif attendu')
      }
      if (v.nombre(p.profondeur, `${chemin}.profondeur`) && p.profondeur <= 0) {
        v.ajouter(`${chemin}.profondeur`, 'nombre positif attendu')
      }
      // Revêtements : absents des plans enregistrés avant leur ajout, ils valent le défaut.
      for (const champ of ['revetementSol', 'revetementMurs'] as const) {
        if (p[champ] === undefined) p[champ] = ''
        else v.texte(p[champ], `${chemin}.${champ}`, false)
      }
    })
  }
  if (!v.tableau(plan.objets, 'plan.objets')) return
  const objets = new Set<string>()
  plan.objets.forEach((o, i) => {
    const chemin = `plan.objets[${i}]`
    if (!v.objet(o, chemin)) return
    if (v.texte(o.key, `${chemin}.key`)) {
      const format = CLE_ELEMENT.exec(o.key)
      if (!format) {
        v.ajouter(`${chemin}.key`, `"${o.key}" ne suit pas <piece>.<objet> en kebab-case`)
      } else if (!pieces.has(format[1] ?? '')) {
        v.ajouter(`${chemin}.key`, `pièce "${format[1]}" absente de plan.pieces`)
      }
      if (objets.has(o.key)) v.ajouter(`${chemin}.key`, `"${o.key}" en double`)
      objets.add(o.key)
    }
    v.texte(o.type, `${chemin}.type`)
    v.texte(o.label, `${chemin}.label`)
    v.parmi(o.categorie, CATEGORIES, `${chemin}.categorie`)
    if (o.unite !== undefined) v.texte(o.unite, `${chemin}.unite`)
    v.nombre(o.x, `${chemin}.x`)
    v.nombre(o.z, `${chemin}.z`)
    if (v.nombre(o.rotation, `${chemin}.rotation`) && !ROTATIONS.includes(o.rotation)) {
      v.ajouter(`${chemin}.rotation`, `${o.rotation} au lieu de 0, 90, 180 ou 270`)
    }
  })
}

/**
 * Vérifie des états des lieux, par exemple ceux gardés dans le navigateur.
 * `elements` : clés connues du dossier, pour refuser un constat sur un élément inconnu.
 */
export function validerEdls(data: unknown, source: string, elements?: Iterable<string>): Edl[] {
  const v = new Verif()
  verifierEdls(v, data, 'edls', elements ? new Set(elements) : undefined)
  if (v.problemes.length > 0) throw new DonneesInvalides(source, v.problemes)
  return data as Edl[]
}

function verifierEdls(v: Verif, data: unknown, chemin: string, elements?: Set<string>): void {
  if (!v.tableau(data, chemin)) return
  const types = new Set<string>()
  data.forEach((edl, i) => {
    const c = `${chemin}[${i}]`
    if (!v.objet(edl, c)) return
    if (v.parmi(edl.type, ['entree', 'sortie'], `${c}.type`)) {
      if (types.has(edl.type as string)) v.ajouter(`${c}.type`, `"${edl.type}" en double`)
      types.add(edl.type as string)
    }
    if (v.texte(edl.date, `${c}.date`) && !DATE_ISO.test(edl.date)) {
      v.ajouter(`${c}.date`, `"${edl.date}" n'est pas au format AAAA-MM-JJ`)
    }
    if (!v.tableau(edl.constats, `${c}.constats`)) return
    const vus = new Set<string>()
    edl.constats.forEach((constat, j) =>
      verifierConstat(v, constat, `${c}.constats[${j}]`, vus, elements),
    )
  })
}

function verifierConstat(
  v: Verif,
  constat: unknown,
  chemin: string,
  vus: Set<string>,
  elements?: Set<string>,
): void {
  if (!v.objet(constat, chemin)) return
  if (v.texte(constat.elementKey, `${chemin}.elementKey`)) {
    if (elements && !elements.has(constat.elementKey)) {
      v.ajouter(`${chemin}.elementKey`, `élément "${constat.elementKey}" absent de elements`)
    }
    if (vus.has(constat.elementKey))
      v.ajouter(`${chemin}.elementKey`, `"${constat.elementKey}" en double`)
    vus.add(constat.elementKey)
  }
  v.parmi(constat.etat, ETATS, `${chemin}.etat`)
  v.texte(constat.commentaire, `${chemin}.commentaire`, false)
  if (constat.photo !== null) v.texte(constat.photo, `${chemin}.photo`)
  if (constat.releve !== undefined && v.objet(constat.releve, `${chemin}.releve`)) {
    v.nombre(constat.releve.valeur, `${chemin}.releve.valeur`)
    v.texte(constat.releve.unite, `${chemin}.releve.unite`)
  }
}
