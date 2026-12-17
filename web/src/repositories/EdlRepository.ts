import type { Constat, Dossier, Edl, Logement, TypeEdl } from '@/types/edl'

/**
 * Accès aux données d'état des lieux. Les composants passent toujours par cette interface,
 * jamais par un fichier ou le stockage du navigateur.
 */
export interface EdlRepository {
  /** Données de référence d'un logement : logement, pièces, éléments, jeu de démo. */
  getDossier(dossierId: string): Promise<Dossier>

  /** États des lieux enregistrés pour ce logement (0, 1 ou 2 : entrée et sortie). */
  listEdls(dossierId: string): Promise<Edl[]>

  /**
   * Enregistre un constat dans l'état des lieux `type`. Crée l'état des lieux à la date
   * du jour s'il n'existe pas. Remplace le constat existant pour le même élément.
   * Renvoie l'état des lieux à jour.
   */
  saveConstat(dossierId: string, type: TypeEdl, constat: Constat): Promise<Edl>

  /** Remplace les états des lieux enregistrés par ceux du jeu de démo. */
  loadDemo(dossierId: string): Promise<Edl[]>

  /** Supprime les états des lieux enregistrés pour ce logement. */
  reset(dossierId: string): Promise<void>

  /* ------------------------ Logements construits ------------------------ */

  /** Logements construits par l'utilisateur, dans l'ordre de création. */
  listLogements(): Promise<Logement[]>

  /** Crée un logement vide (plan sans pièce) et renvoie son dossier. */
  createLogement(libelle: string, adresse: string): Promise<Dossier>

  /**
   * Enregistre un logement construit. `pieces`, `elements` et la surface sont recalculés
   * depuis `plan`. Renvoie le dossier enregistré.
   */
  saveLogement(dossier: Dossier): Promise<Dossier>

  /** Supprime un logement construit et ses états des lieux. */
  deleteLogement(dossierId: string): Promise<void>

  /** Efface toutes les données : logements construits et constats de tous les logements. */
  resetAll(): Promise<void>
}
