/** Modèle de données d'un état des lieux (EDL), miroir de `public/data/<dossier>/<dossier>.json`. */

/** Clé de pièce, ex. `salon`. */
export type PieceKey = string

/**
 * Clé stable d'élément, partagée avec Unity (`InspectableElement.key`).
 * Format : `<piece>.<element>` en kebab-case, ex. `salon.mur-ouest`.
 */
export type ElementKey = `${PieceKey}.${string}`

export type CategorieElement =
  'mur' | 'sol' | 'ouvrant' | 'equipement' | 'compteur' | 'rangement' | 'mobilier'

/** Toutes les catégories, dans l'ordre d'affichage. */
export const CATEGORIES: readonly CategorieElement[] = [
  'mur',
  'sol',
  'ouvrant',
  'equipement',
  'compteur',
  'rangement',
  'mobilier',
]

/** État constaté d'un élément. Couleurs du repère : vert, orange, rouge. */
export type Etat = 'bon' | 'usage' | 'mauvais'

/** États du meilleur au pire, pour comparer l'entrée et la sortie. */
export const ETATS: readonly Etat[] = ['bon', 'usage', 'mauvais']

export type TypeEdl = 'entree' | 'sortie'

export interface Logement {
  id: string
  libelle: string
  adresse: string
  surfaceM2: number
  meuble: boolean
}

export interface Piece {
  key: PieceKey
  label: string
}

export interface Element {
  key: ElementKey
  pieceKey: PieceKey
  label: string
  categorie: CategorieElement
  /** Unité de l'index, uniquement pour les compteurs, ex. `m³`, `kWh`. */
  unite?: string
}

/** Index d'un compteur. */
export interface Releve {
  valeur: number
  unite: string
}

export interface Constat {
  elementKey: ElementKey
  etat: Etat
  commentaire: string
  /** Chemin relatif au dossier du logement, ex. `photos/entree-salon-mur-ouest.webp`. */
  photo: string | null
  /** Uniquement pour les compteurs. */
  releve?: Releve
}

export interface Edl {
  type: TypeEdl
  /** Date ISO `YYYY-MM-DD`. */
  date: string
  constats: Constat[]
}

/**
 * Pièce tracée sur le plan d'un logement construit (docs/constructeur.md). Mètres, repère de
 * la 3D : `x` vers l'est, `z` vers le nord. `x`, `z` : coin sud-ouest de l'emprise.
 */
export interface PlanPiece {
  /** Kebab-case, unique, jamais `overview`, figée à la création. */
  key: PieceKey
  label: string
  x: number
  z: number
  /** Le long de `x`, multiple de 0,5, minimum 1,5. */
  largeur: number
  /** Le long de `z`, multiple de 0,5, minimum 1,5. */
  profondeur: number
  /** Id d'un revêtement de sol reçu dans `ready` ; vide = défaut. */
  revetementSol: string
  /** Id d'un revêtement de murs reçu dans `ready` ; vide = défaut. */
  revetementMurs: string
}

/** Objet du catalogue posé dans une pièce. */
export interface PlanObjet {
  /** `<pieceKey>.<suffixe>`, unique. */
  key: ElementKey
  /** Id du catalogue, ex. `lit`. */
  type: string
  label: string
  categorie: CategorieElement
  /** Compteurs seulement. */
  unite?: string
  /** Point d'ancrage : centre au sol, ou point du mur pour un objet mural. */
  x: number
  z: number
  /** Degrés autour de y : 0, 90, 180 ou 270. */
  rotation: number
}

export interface Plan {
  pieces: PlanPiece[]
  objets: PlanObjet[]
}

/** Données de référence d'un logement : contenu de `<dossier>.json`. */
export interface Dossier {
  schemaVersion: 2 | 3
  logement: Logement
  /** Pour un logement construit, recalculées depuis `plan` à chaque enregistrement. */
  pieces: Piece[]
  elements: Element[]
  /** Jeu de démo chargé à la demande, par exemple pour la soutenance. */
  demo: { edls: Edl[] }
  /** Plan d'un logement construit. Absent : maquette de démo. */
  plan?: Plan
}
