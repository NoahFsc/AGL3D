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
  gabarits: ReadonlyMap<string, Gabarit> = new Map(),
): Plan {
  const piece = plan.pieces.find((p) => p.key === key)
  if (!piece) return plan
  const erreur =
    erreurEmprise(plan, emprise, key) ??
    (emporterObjets ? null : erreurRedimensionnement(plan, key, emprise, gabarits))
  if (erreur) throw new Error(erreur)
  const dx = emprise.x - piece.x
  const dz = emprise.z - piece.z
  return {
    pieces: plan.pieces.map((p) => (p.key === key ? { ...p, ...emprise } : p)),
    objets: plan.objets.map((o) => {
      if (pieceDeObjet(o.key) !== key) return o
      if (emporterObjets) return { ...o, x: o.x + dx, z: o.z + dz }
      const suivi = suivreSonMur(o, piece, emprise, gabarits.get(o.type))
      // Au millimètre, comme les positions envoyées par Unity.
      return {
        ...suivi,
        x: Math.round(suivi.x * 1000) / 1000,
        z: Math.round(suivi.z * 1000) / 1000,
      }
    }),
  }
}

/* ------------------------- Redimensionnement ------------------------- */

/** Épaisseur des murs générés par Unity, en mètres. */
export const EPAISSEUR_MUR = 0.08
/** Tolérance des contrôles d'emprise, en mètres (Unity arrondit au millimètre). */
const TOLERANCE = 0.02

/**
 * Gabarit d'un type d'objet, d'après le catalogue reçu de Unity : emprise au sol sans
 * rotation, relative au point d'ancrage (x le long du mur, z vers l'intérieur de la pièce).
 */
export interface Gabarit {
  mural: boolean
  xMin: number
  xMax: number
  zMin: number
  zMax: number
}

export type Mur = 'nord' | 'est' | 'sud' | 'ouest'

/** Mur contre lequel est adossé un objet mural, d'après sa rotation (nord 180°, est 270°…). */
export function murDeRotation(rotation: number): Mur {
  const r = normaliserRotation(rotation)
  return r === 180 ? 'nord' : r === 270 ? 'est' : r === 90 ? 'ouest' : 'sud'
}

/** Emprise au sol d'un objet posé, rotation comprise, dans le repère du logement. */
export function empriseObjet(
  objet: Pick<PlanObjet, 'x' | 'z' | 'rotation'>,
  g: Gabarit,
): { xMin: number; xMax: number; zMin: number; zMax: number } {
  // Rotation de Unity autour de y : x' = x cos + z sin, z' = -x sin + z cos.
  const a = (normaliserRotation(objet.rotation) * Math.PI) / 180
  const cos = Math.round(Math.cos(a))
  const sin = Math.round(Math.sin(a))
  const xs: number[] = []
  const zs: number[] = []
  for (const lx of [g.xMin, g.xMax])
    for (const lz of [g.zMin, g.zMax]) {
      xs.push(objet.x + lx * cos + lz * sin)
      zs.push(objet.z - lx * sin + lz * cos)
    }
  return {
    xMin: Math.min(...xs),
    xMax: Math.max(...xs),
    zMin: Math.min(...zs),
    zMax: Math.max(...zs),
  }
}

/** Objet mural déplacé avec son mur quand la pièce change de taille ; les autres restent. */
function suivreSonMur(
  objet: PlanObjet,
  avant: Emprise,
  apres: Emprise,
  g: Gabarit | undefined,
): PlanObjet {
  if (!g?.mural) return objet
  switch (murDeRotation(objet.rotation)) {
    case 'nord':
      return { ...objet, z: objet.z + apres.z + apres.profondeur - (avant.z + avant.profondeur) }
    case 'sud':
      return { ...objet, z: objet.z + apres.z - avant.z }
    case 'est':
      return { ...objet, x: objet.x + apres.x + apres.largeur - (avant.x + avant.largeur) }
    case 'ouest':
      return { ...objet, x: objet.x + apres.x - avant.x }
  }
}

/**
 * Raison de refuser le redimensionnement de la pièce `key` à `emprise` : un de ses objets
 * (les muraux ayant suivi leur mur) dépasserait de l'intérieur de la pièce. `null` si
 * tout tient. Les objets dont on ne connaît pas le gabarit ne sont pas contrôlés.
 */
export function erreurRedimensionnement(
  plan: Plan,
  key: PieceKey,
  emprise: Emprise,
  gabarits: ReadonlyMap<string, Gabarit>,
): string | null {
  const piece = plan.pieces.find((p) => p.key === key)
  if (!piece) return null
  const interieur = {
    xMin: emprise.x + EPAISSEUR_MUR,
    xMax: emprise.x + emprise.largeur - EPAISSEUR_MUR,
    zMin: emprise.z + EPAISSEUR_MUR,
    zMax: emprise.z + emprise.profondeur - EPAISSEUR_MUR,
  }
  for (const avant of plan.objets) {
    if (pieceDeObjet(avant.key) !== key) continue
    const g = gabarits.get(avant.type)
    if (!g) continue
    const objet = suivreSonMur(avant, piece, emprise, g)
    const e = empriseObjet(objet, g)
    // Côté du mur d'un objet mural : il est dans l'épaisseur du mur, on ne le contrôle pas.
    const mur = g.mural ? murDeRotation(objet.rotation) : null
    const deborde =
      (mur !== 'ouest' && e.xMin < interieur.xMin - TOLERANCE) ||
      (mur !== 'est' && e.xMax > interieur.xMax + TOLERANCE) ||
      (mur !== 'sud' && e.zMin < interieur.zMin - TOLERANCE) ||
      (mur !== 'nord' && e.zMax > interieur.zMax + TOLERANCE)
    if (deborde) return `${objet.label} ne tiendrait plus dans la pièce`
  }
  return null
}

/** Gabarits par type d'objet, d'après le catalogue (vide avec un build sans les tailles). */
export function gabaritsDuCatalogue(
  catalogue: readonly (Partial<Gabarit> & { id: string; mural: boolean })[],
): Map<string, Gabarit> {
  const gabarits = new Map<string, Gabarit>()
  for (const item of catalogue) {
    const { xMin, xMax, zMin, zMax } = item
    if ([xMin, xMax, zMin, zMax].every((v) => typeof v === 'number'))
      gabarits.set(item.id, {
        mural: item.mural,
        xMin: xMin!,
        xMax: xMax!,
        zMin: zMin!,
        zMax: zMax!,
      })
  }
  return gabarits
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

/**
 * Clés des portes intérieures : posées sur un mur qu'une autre pièce touche, à l'endroit de
 * la porte. Les autres portes donnent sur l'extérieur (porte d'entrée).
 */
export function portesInterieures(plan: Plan): Set<string> {
  const interieures = new Set<string>()
  const pres = (a: number, b: number) => Math.abs(a - b) < 0.01
  const dans = (v: number, min: number, max: number) => v > min + 0.01 && v < max - 0.01
  for (const porte of plan.objets) {
    if (porte.type !== 'porte') continue
    const piece = plan.pieces.find((p) => p.key === pieceDeObjet(porte.key))
    if (!piece) continue
    const voisine = plan.pieces.some((v) => {
      if (v.key === piece.key) return false
      switch (murDeRotation(porte.rotation)) {
        case 'nord':
          return pres(v.z, piece.z + piece.profondeur) && dans(porte.x, v.x, v.x + v.largeur)
        case 'sud':
          return pres(v.z + v.profondeur, piece.z) && dans(porte.x, v.x, v.x + v.largeur)
        case 'est':
          return pres(v.x, piece.x + piece.largeur) && dans(porte.z, v.z, v.z + v.profondeur)
        case 'ouest':
          return pres(v.x + v.largeur, piece.x) && dans(porte.z, v.z, v.z + v.profondeur)
      }
    })
    if (voisine) interieures.add(porte.key)
  }
  return interieures
}
