/**
 * Logique pure du constructeur d'appartement (docs/constructeur.md) : clés, libellés,
 * chevauchements, éléments déduits du plan. Aucune dépendance à Vue ni au navigateur.
 */
import type {
  CategorieElement,
  Element,
  ElementKey,
  Piece,
  PieceKey,
  Plan,
  PlanObjet,
  PlanPiece,
} from '@/types/edl'

/** Pas de la grille, en mètres. */
export const PAS = 0.5
/** Côté minimal d'une pièce, en mètres. */
export const COTE_MIN = 1.5
/** Clé réservée à la vue d'ensemble. */
const CLE_RESERVEE = 'overview'

/** Éléments générés pour chaque pièce, avec leurs clés exactes : les 4 murs n'en font qu'un. */
export const ELEMENTS_GENERES: readonly {
  suffixe: string
  label: string
  categorie: CategorieElement
}[] = [
  { suffixe: 'sol', label: 'Sol', categorie: 'sol' },
  { suffixe: 'murs', label: 'Murs', categorie: 'mur' },
]

/** Emprise rectangulaire au sol. */
export interface Emprise {
  x: number
  z: number
  largeur: number
  profondeur: number
}

/** Arrondit à la grille de 0,5 m. */
export function aligner(valeur: number): number {
  return Math.round(valeur / PAS) * PAS
}

/** Texte en kebab-case ASCII, ex. `Salle de bain 2` → `salle-de-bain-2`. */
export function slugifier(texte: string): string {
  return texte
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
}

/** `base`, sinon `base-2`, `base-3`… selon les clés déjà prises. */
export function cleUnique(base: string, prises: Iterable<string>): string {
  const ensemble = new Set(prises)
  if (!ensemble.has(base)) return base
  let n = 2
  while (ensemble.has(`${base}-${n}`)) n++
  return `${base}-${n}`
}

/** Clé d'une nouvelle pièce, tirée de son libellé ; jamais `overview`. */
export function clePiece(label: string, plan: Plan): PieceKey {
  const base = slugifier(label) || 'piece'
  return cleUnique(base, [CLE_RESERVEE, ...plan.pieces.map((p) => p.key)])
}

/** Libellé par défaut d'une nouvelle pièce : `Pièce 1`, `Pièce 2`… */
export function libellePieceParDefaut(plan: Plan): string {
  const pris = new Set(plan.pieces.map((p) => p.label))
  let n = plan.pieces.length + 1
  while (pris.has(`Pièce ${n}`)) n++
  return `Pièce ${n}`
}

/** Pièce d'un objet, d'après le préfixe de sa clé. */
export function pieceDeObjet(key: string): PieceKey {
  return key.split('.')[0] ?? ''
}

/** Suffixe d'une clé d'élément, ex. `lit-2` pour `chambre.lit-2`. */
function suffixeDe(key: string): string {
  return key.slice(key.indexOf('.') + 1)
}

/** Clé d'un nouvel objet : `<piece>.<type>`, puis `-2`, `-3`… si elle existe. */
export function cleObjet(
  pieceKey: PieceKey,
  suffixe: string,
  plan: Plan,
  sauf?: string,
): ElementKey {
  const prises = plan.objets.filter((o) => o.key !== sauf).map((o) => o.key)
  return cleUnique(`${pieceKey}.${suffixe}`, prises) as ElementKey
}

/** Libellé d'un nouvel objet : celui du catalogue, puis « 2 », « 3 »… s'il existe dans la pièce. */
export function libelleObjet(base: string, pieceKey: PieceKey, plan: Plan): string {
  const pris = new Set(
    plan.objets.filter((o) => pieceDeObjet(o.key) === pieceKey).map((o) => o.label),
  )
  if (!pris.has(base)) return base
  let n = 2
  while (pris.has(`${base} ${n}`)) n++
  return `${base} ${n}`
}

/** Vrai si les deux emprises se recouvrent. Se toucher par un bord est permis. */
export function chevauche(a: Emprise, b: Emprise): boolean {
  const eps = 1e-6
  return (
    a.x < b.x + b.largeur - eps &&
    b.x < a.x + a.largeur - eps &&
    a.z < b.z + b.profondeur - eps &&
    b.z < a.z + a.profondeur - eps
  )
}

/** Pièce du plan que chevauche `emprise`, en ignorant la pièce `sauf`. */
export function pieceChevauchee(plan: Plan, emprise: Emprise, sauf?: PieceKey): PlanPiece | null {
  return plan.pieces.find((p) => p.key !== sauf && chevauche(p, emprise)) ?? null
}

/** Raison pour laquelle l'emprise est refusée, ou `null` si elle convient. */
export function erreurEmprise(plan: Plan, emprise: Emprise, sauf?: PieceKey): string | null {
  if (emprise.largeur < COTE_MIN - 1e-6 || emprise.profondeur < COTE_MIN - 1e-6) {
    return '1,5 m minimum de côté'
  }
  const autre = pieceChevauchee(plan, emprise, sauf)
  if (autre) return `Chevauche ${autre.label}`
  return null
}

/** Pièce dont l'emprise contient le point, bords compris. */
export function pieceContenant(plan: Plan, x: number, z: number): PlanPiece | null {
  return (
    plan.pieces.find(
      (p) => x >= p.x && x <= p.x + p.largeur && z >= p.z && z <= p.z + p.profondeur,
    ) ?? null
  )
}

/** Surface totale des pièces, en m². */
export function surfacePlan(plan: Plan): number {
  return plan.pieces.reduce((s, p) => s + p.largeur * p.profondeur, 0)
}

/**
 * Pièces et éléments d'état des lieux déduits du plan : les 2 éléments générés de chaque
 * pièce, puis ses objets. Un objet dont la pièce n'existe plus est ignoré.
 */
export function elementsDuPlan(plan: Plan): { pieces: Piece[]; elements: Element[] } {
  const pieces = plan.pieces.map((p) => ({ key: p.key, label: p.label }))
  const elements: Element[] = []
  for (const piece of plan.pieces) {
    for (const g of ELEMENTS_GENERES) {
      elements.push({
        key: `${piece.key}.${g.suffixe}`,
        pieceKey: piece.key,
        label: g.label,
        categorie: g.categorie,
      })
    }
    for (const objet of plan.objets.filter((o) => pieceDeObjet(o.key) === piece.key)) {
      const element: Element = {
        key: objet.key,
        pieceKey: piece.key,
        label: objet.label,
        categorie: objet.categorie,
      }
      if (objet.categorie === 'compteur') element.unite = objet.unite || '?'
      elements.push(element)
    }
  }
  return { pieces, elements }
}

/** Emprise d'une nouvelle pièce de 3 × 3 m, à l'est de toutes les autres. */
export function emplacementLibre(plan: Plan, cote = 3): Emprise {
  if (plan.pieces.length === 0) return { x: 0, z: 0, largeur: cote, profondeur: cote }
  const x = Math.max(...plan.pieces.map((p) => p.x + p.largeur))
  const z = Math.min(...plan.pieces.map((p) => p.z))
  return { x, z, largeur: cote, profondeur: cote }
}

/** Ajoute une pièce. Lève une erreur si l'emprise est refusée. */
export function ajouterPiece(plan: Plan, label: string, emprise: Emprise): Plan {
  const erreur = erreurEmprise(plan, emprise)
  if (erreur) throw new Error(erreur)
  const piece: PlanPiece = {
    key: clePiece(label, plan),
    label,
    ...emprise,
    revetementSol: '',
    revetementMurs: '',
  }
  return { ...plan, pieces: [...plan.pieces, piece] }
}

/**
 * Change l'emprise d'une pièce. Avec `emporterObjets` (déplacement), ses objets suivent ;
 * sinon (redimensionnement), ils restent en place. Lève une erreur si l'emprise est refusée.
 */
export function modifierPiece(
  plan: Plan,
  key: PieceKey,
  emprise: Emprise,
  emporterObjets = true,
): Plan {
  const piece = plan.pieces.find((p) => p.key === key)
  if (!piece) return plan
  const erreur = erreurEmprise(plan, emprise, key)
  if (erreur) throw new Error(erreur)
  const dx = emporterObjets ? emprise.x - piece.x : 0
  const dz = emporterObjets ? emprise.z - piece.z : 0
  return {
    pieces: plan.pieces.map((p) => (p.key === key ? { ...p, ...emprise } : p)),
    objets: plan.objets.map((o) =>
      pieceDeObjet(o.key) === key ? { ...o, x: o.x + dx, z: o.z + dz } : o,
    ),
  }
}

/** Même emprise au sol (clé, position, taille), sans tenir compte du nom ni des revêtements. */
export function memesEmprises(a: PlanPiece[], b: PlanPiece[]): boolean {
  return (
    a.length === b.length &&
    a.every((p, i) => {
      const q = b[i]
      return (
        q !== undefined &&
        p.key === q.key &&
        p.x === q.x &&
        p.z === q.z &&
        p.largeur === q.largeur &&
        p.profondeur === q.profondeur
      )
    })
  )
}

/** Supprime une pièce et ses objets. */
export function supprimerPiece(plan: Plan, key: PieceKey): Plan {
  return {
    pieces: plan.pieces.filter((p) => p.key !== key),
    objets: plan.objets.filter((o) => pieceDeObjet(o.key) !== key),
  }
}

/** Ce que décrit le catalogue pour un nouvel objet. */
export interface ModeleObjet {
  id: string
  label: string
  categorie: CategorieElement
  unite: string
}

/** Pose un nouvel objet dans `pieceKey` : clé et libellé selon la règle du constructeur. */
export function ajouterObjet(
  plan: Plan,
  modele: ModeleObjet,
  pieceKey: PieceKey,
  position: { x: number; z: number; rotation: number },
): { plan: Plan; objet: PlanObjet } {
  const objet: PlanObjet = {
    key: cleObjet(pieceKey, modele.id, plan),
    type: modele.id,
    label: libelleObjet(modele.label, pieceKey, plan),
    categorie: modele.categorie,
    x: position.x,
    z: position.z,
    rotation: normaliserRotation(position.rotation),
  }
  if (modele.unite) objet.unite = modele.unite
  return { plan: { ...plan, objets: [...plan.objets, objet] }, objet }
}

/**
 * Déplace un objet existant. S'il change de pièce, le préfixe de sa clé change (suffixe
 * conservé, rendu unique au besoin). Renvoie aussi l'ancienne et la nouvelle clé.
 */
export function deplacerObjet(
  plan: Plan,
  key: string,
  pieceKey: PieceKey,
  position: { x: number; z: number; rotation: number },
): { plan: Plan; objet: PlanObjet | null } {
  const ancien = plan.objets.find((o) => o.key === key)
  if (!ancien) return { plan, objet: null }
  const nouvelleCle =
    pieceDeObjet(key) === pieceKey ? ancien.key : cleObjet(pieceKey, suffixeDe(key), plan, key)
  const objet: PlanObjet = {
    ...ancien,
    key: nouvelleCle,
    x: position.x,
    z: position.z,
    rotation: normaliserRotation(position.rotation),
  }
  return { plan: { ...plan, objets: plan.objets.map((o) => (o.key === key ? objet : o)) }, objet }
}

/** Modifie les champs libres d'un objet (libellé, catégorie, rotation). */
export function modifierObjet(
  plan: Plan,
  key: string,
  champs: Partial<Pick<PlanObjet, 'label' | 'categorie' | 'rotation'>>,
): Plan {
  return {
    ...plan,
    objets: plan.objets.map((o) => (o.key === key ? { ...o, ...champs } : o)),
  }
}

export function supprimerObjet(plan: Plan, key: string): Plan {
  return { ...plan, objets: plan.objets.filter((o) => o.key !== key) }
}

/** Rotation ramenée à 0, 90, 180 ou 270. */
export function normaliserRotation(degres: number): number {
  return (((Math.round(degres / 90) * 90) % 360) + 360) % 360
}
