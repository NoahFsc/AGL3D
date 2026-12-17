/** Libellés et icônes du catalogue du constructeur. */
import type { NomIcone } from '@/components/IconeLucide.vue'
import type { CategorieElement } from '@/types/edl'

/** Libellé d'une catégorie, au singulier pour une fiche. */
export const LIBELLES_CATEGORIE: Record<CategorieElement, string> = {
  mur: 'Mur',
  sol: 'Sol',
  ouvrant: 'Ouvrant',
  equipement: 'Équipement',
  compteur: 'Compteur',
  rangement: 'Rangement',
  mobilier: 'Mobilier',
}

/** Titre d'un groupe du catalogue, dans l'ordre d'affichage. */
export const GROUPES_CATALOGUE: { categorie: CategorieElement; titre: string }[] = [
  { categorie: 'ouvrant', titre: 'Ouvrants' },
  { categorie: 'compteur', titre: 'Compteurs' },
  { categorie: 'rangement', titre: 'Rangements' },
  { categorie: 'equipement', titre: 'Équipements' },
  { categorie: 'mobilier', titre: 'Mobilier' },
  { categorie: 'mur', titre: 'Murs' },
  { categorie: 'sol', titre: 'Sols' },
]

const ICONES: Record<string, NomIcone> = {
  porte: 'door-open',
  fenetre: 'app-window',
  'compteur-eau': 'droplet',
  'compteur-electricite': 'zap',
  placard: 'archive',
  evier: 'droplets',
  'plan-de-travail': 'cooking-pot',
  refrigerateur: 'refrigerator',
  lit: 'bed-double',
  chevet: 'lamp',
  bureau: 'lamp-desk',
  canape: 'sofa',
  fauteuil: 'armchair',
  'table-basse': 'coffee',
  television: 'tv',
  table: 'utensils-crossed',
  lampadaire: 'lamp-floor',
  plante: 'sprout',
}

/** Icône d'un type d'objet du catalogue ; une boîte pour un type inconnu. */
export function iconeObjet(type: string): NomIcone {
  return ICONES[type] ?? 'box'
}
