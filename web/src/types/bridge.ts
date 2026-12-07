/** Contrat de messages Vue <-> Unity (docs/contrat-messages.md, miroir de BridgeMessages.cs). */
import type { CategorieElement, ElementKey, Etat, PieceKey, PlanObjet, PlanPiece } from './edl'

/**
 * Mode d'affichage. `accueil` : la maquette tourne lentement, vue d'ensemble.
 * `construction` : pose d'objets sur un logement construit, caméra libre.
 */
export type ModeAffichage = 'accueil' | 'entree' | 'sortie' | 'comparer' | 'construction'

/** Pièce ciblée par la caméra ; `overview` = vue d'ensemble de l'appartement. */
export type CibleCamera = PieceKey | 'overview'

/** Repère affiché sur un élément noté. */
export interface PointPayload {
  key: ElementKey
  label: string
  /**
   * Couleur du repère : bon = vert, usage = orange, mauvais = rouge, chaîne vide = gris
   * (élément pas encore noté). Les compteurs restent bleus quel que soit leur état.
   */
  etat: Etat | ''
  /** En mode Comparer, l'élément passe progressivement au rouge. */
  degrade: boolean
  /** Vrai : pas d'étiquette dans la 3D (porte intérieure), le passage au rouge reste. */
  sansEtiquette: boolean
}

/** Objet du catalogue du constructeur, défini côté Unity et envoyé dans `ready`. */
export interface CatalogueItem {
  /** Kebab-case, ex. `lit`. */
  id: string
  label: string
  categorie: CategorieElement
  /** Vide sauf pour les compteurs. */
  unite: string
  /** Adossé à un mur : Unity choisit sa rotation. */
  mural: boolean
  /**
   * Emprise au sol sans rotation, relative au point d'ancrage, en mètres : x le long du mur,
   * z vers l'intérieur. Absente avec un build Unity antérieur.
   */
  xMin?: number
  xMax?: number
  zMin?: number
  zMax?: number
}

/** Revêtement de sol ou de murs, défini côté Unity et envoyé dans `ready`. */
export interface Revetement {
  id: string
  label: string
  cible: 'sol' | 'murs'
}

/* ----------------------------- Vue → Unity ----------------------------- */

export interface VueToUnityPayloads {
  init: { dossierId: string; mode: ModeAffichage }
  setPoints: { points: PointPayload[] }
  focusRoom: { room: CibleCamera }
  focusElement: { key: ElementKey }
  select: { key: ElementKey | null }
  /** Pilotage du lapin au clavier, caméra derrière lui. */
  controleLapin: { actif: boolean }
  /** `demo: true` : appartement de démo, le reste est ignoré. Unity répond `planLoaded`. */
  loadPlan: { demo: boolean; pieces: PlanPiece[]; objets: PlanObjet[] }
  /** Aperçu de l'objet `type` sous la souris. `key` vide : nouvel objet, sinon déplacement. */
  startPlacing: { type: string; key: string }
  /** Annule la pose en cours, sans réponse. */
  stopPlacing: Record<string, never>
}

export type VueToUnityType = keyof VueToUnityPayloads

/* ----------------------------- Unity → Vue ----------------------------- */

export interface UnityToVuePayloads {
  /** `catalogue` absent avec un build Unity antérieur au constructeur. */
  ready: { keys: ElementKey[]; catalogue?: CatalogueItem[]; revetements?: Revetement[] }
  /** Réponse à `loadPlan` : clés des éléments présents. */
  planLoaded: { keys: ElementKey[] }
  /** Objet posé : `key` vide pour un nouvel objet, `room` = pièce qui contient l'ancrage. */
  placed: { key: string; type: string; room: PieceKey; x: number; z: number; rotation: number }
  /** Échap pendant la pose. */
  placingCancelled: Record<string, never>
  /** `x`, `y` normalisés [0..1] dans le canvas, origine en haut à gauche. */
  pointSelected: { key: ElementKey; x: number; y: number }
  /** Clic dans le vide : Vue ferme la fiche. */
  deselected: Record<string, never>
  roomChanged: { room: CibleCamera }
}

export type UnityToVueType = keyof UnityToVuePayloads

export type UnityToVueMessage = {
  [T in UnityToVueType]: { type: T; payload: UnityToVuePayloads[T] }
}[UnityToVueType]

/** Nom de l'événement DOM émis par `AGL3DBridge.jslib` sur le canvas. */
export const UNITY_EVENT = 'agl3d'
