import { computed, onBeforeUnmount, onMounted, ref, toRaw, type Ref } from 'vue'
import { edlRepository } from '@/repositories'
import {
  ajouterObjet,
  deplacerObjet,
  elementsDuPlan,
  gabaritsDuCatalogue,
  memesEmprises,
  modifierObjet,
  normaliserRotation,
  pieceContenant,
  pieceDeObjet,
  supprimerObjet,
} from '@/utils/plan'
import type { CatalogueItem, ModeAffichage, Revetement, UnityToVuePayloads } from '@/types/bridge'
import type { CategorieElement, Dossier, Edl, ElementKey, PieceKey, Plan } from '@/types/edl'
import type { Vue3d } from './usePilotageLapin'

export interface OptionsConstruction {
  dossier: Ref<Dossier | null>
  plan: Ref<Plan | null>
  edls: Ref<Edl[]>
  mode: Ref<ModeAffichage>
  viewer: Ref<Vue3d | null>
  afficherMessage: (texte: string, erreur?: boolean) => void
  /** Envoie le plan du logement à Unity. */
  envoyerPlan: () => void
  /** Ramène la 3D à l'écran. */
  montrerMaquette: () => void
}

/**
 * Construction d'un logement : catalogue, pose des objets dans la 3D, fiche de l'objet
 * sélectionné et enregistrement du plan.
 */
export function useConstruction(options: OptionsConstruction) {
  const { dossier, plan, edls, mode, viewer, afficherMessage, envoyerPlan, montrerMaquette } =
    options

  /** Catalogue reçu dans `ready` ; vide avec un build Unity antérieur au constructeur. */
  const catalogue = ref<CatalogueItem[]>([])
  /** Taille des objets par type, pour contrôler le redimensionnement des pièces. */
  const gabarits = computed(() => gabaritsDuCatalogue(catalogue.value))
  /** Revêtements reçus dans `ready` ; vide avec un build Unity qui n'en envoie pas. */
  const revetements = ref<Revetement[]>([])
  /** Pièce sélectionnée sur le plan 2D. */
  const pieceDuPlan = ref<PieceKey | null>(null)
  /** Objet en cours de pose : `key` vide pour un nouvel objet. */
  const pose = ref<{ type: string; key: string; label: string } | null>(null)
  /** Objet posé dont la fiche de construction est ouverte. */
  const selectionConstruction = ref<{ key: string; x: number } | null>(null)

  const objetSelectionne = computed(() => {
    const key = selectionConstruction.value?.key
    return key ? (plan.value?.objets.find((o) => o.key === key) ?? null) : null
  })

  const pieceObjetSelectionne = computed(() => {
    const key = objetSelectionne.value ? pieceDeObjet(objetSelectionne.value.key) : null
    return plan.value?.pieces.find((p) => p.key === key)?.label ?? ''
  })

  const objetMural = computed(
    () => catalogue.value.find((item) => item.id === objetSelectionne.value?.type)?.mural ?? false,
  )

  function recevoirCatalogue(payload: UnityToVuePayloads['ready']) {
    catalogue.value = Array.isArray(payload.catalogue) ? payload.catalogue : []
    revetements.value = Array.isArray(payload.revetements) ? payload.revetements : []
  }

  /** Numéro du dernier enregistrement du plan, pour ne garder que la réponse la plus récente. */
  let enregistrement = 0

  /** Vrai quand les pièces ont changé : à `planLoaded`, la caméra recadre la vue d'ensemble. */
  let recadrer = false

  /** Vrai une seule fois après un changement d'emprise des pièces. */
  function doitRecadrer() {
    const oui = recadrer
    recadrer = false
    return oui
  }

  /**
   * Applique le plan modifié tout de suite (les modifications rapides s'enchaînent sans se
   * perdre), l'envoie à Unity, puis l'enregistre. En cas d'échec, on revient au plan enregistré.
   */
  async function enregistrerPlan(nouveau: Plan, annonce?: string) {
    const d = dossier.value
    if (!d?.plan) return
    const numero = ++enregistrement
    // Seule l'emprise des pièces recadre la caméra : ni un nom ni un revêtement.
    if (!memesEmprises(d.plan.pieces, nouveau.pieces)) recadrer = true
    // Pièces et éléments recalculés tout de suite : les modes et les listes suivent le plan.
    const optimiste: Dossier = { ...d, plan: nouveau, ...elementsDuPlan(nouveau) }
    dossier.value = optimiste
    envoyerPlan()
    try {
      const enregistre = await edlRepository.saveLogement(optimiste)
      if (numero === enregistrement && toRaw(dossier.value) === optimiste)
        dossier.value = enregistre
    } catch (e) {
      console.error('[AGL3D] Plan non enregistré', e)
      afficherMessage("Le plan n'a pas pu être enregistré.", true)
      if (dossier.value?.logement.id !== d.logement.id) return
      dossier.value = await edlRepository.getDossier(d.logement.id).catch(() => d)
      envoyerPlan()
      return
    }
    if (annonce) afficherMessage(annonce)
  }

  /** Lance la pose d'un objet dans la 3D ; le clavier (R, Échap) va alors à Unity. */
  function lancerPose(type: string, key: string, label: string) {
    fermerFicheConstruction()
    pose.value = { type, key, label }
    viewer.value?.send('startPlacing', { type, key })
    viewer.value?.focus()
  }

  function choisirDansCatalogue(item: CatalogueItem) {
    lancerPose(item.id, '', item.label)
  }

  /** Annule la pose en cours, s'il y en a une. */
  function annulerPose() {
    if (!pose.value) return
    pose.value = null
    viewer.value?.send('stopPlacing', {})
  }

  /** Unity annonce un objet posé : nouvel objet ou déplacement, puis enregistrement. */
  async function surPose(payload: UnityToVuePayloads['placed']) {
    pose.value = null
    const p = plan.value
    if (!p) return
    const piece =
      p.pieces.find((pc) => pc.key === payload.room) ?? pieceContenant(p, payload.x, payload.z)
    if (!piece) {
      afficherMessage("Posez l'objet dans une pièce.", true)
      envoyerPlan()
      return
    }
    const position = { x: payload.x, z: payload.z, rotation: payload.rotation }

    if (!payload.key) {
      const item = catalogue.value.find((i) => i.id === payload.type)
      const modele = item ?? {
        id: payload.type,
        label: payload.type,
        categorie: 'mobilier' as const,
        unite: '',
      }
      const { plan: nouveau, objet } = ajouterObjet(p, modele, piece.key, position)
      await enregistrerPlan(nouveau, `${objet.label} : posé dans ${piece.label}.`)
      return
    }

    const { plan: nouveau, objet } = deplacerObjet(p, payload.key, piece.key, position)
    if (!objet) {
      console.warn(`[AGL3D] Objet déplacé inconnu du plan : ${payload.key}`)
      envoyerPlan()
      return
    }
    await enregistrerPlan(nouveau, `${objet.label} : déplacé dans ${piece.label}.`)
  }

  /** Clic sur un objet en construction : ouvre sa fiche. Murs et sols retirent la sélection. */
  function ouvrirFicheConstruction(key: string, x: number) {
    if (pose.value) return
    if (!plan.value?.objets.some((o) => o.key === key)) {
      selectionConstruction.value = null
      viewer.value?.send('select', { key: null })
      return
    }
    selectionConstruction.value = { key, x }
  }

  /** Ouvre la fiche d'un objet depuis le plan 2D : la caméra s'en approche. */
  function ouvrirObjetDuPlan(key: string) {
    if (pose.value) return
    selectionConstruction.value = { key, x: 0 }
    viewer.value?.send('select', { key: key as ElementKey })
    viewer.value?.send('focusElement', { key: key as ElementKey })
    montrerMaquette()
  }

  function fermerFicheConstruction() {
    if (!selectionConstruction.value) return
    selectionConstruction.value = null
    viewer.value?.send('select', { key: null })
  }

  function renommerObjet(label: string) {
    const objet = objetSelectionne.value
    if (!objet || !plan.value) return
    enregistrerPlan(modifierObjet(plan.value, objet.key, { label }), `Objet renommé en ${label}.`)
  }

  function changerCategorie(categorie: CategorieElement) {
    const objet = objetSelectionne.value
    if (!objet || !plan.value) return
    enregistrerPlan(modifierObjet(plan.value, objet.key, { categorie }))
  }

  function pivoterObjet() {
    const objet = objetSelectionne.value
    if (!objet || !plan.value) return
    const rotation = normaliserRotation(objet.rotation + 90)
    enregistrerPlan(modifierObjet(plan.value, objet.key, { rotation }))
  }

  /**
   * Touche R en construction : pivote l'objet sélectionné comme le bouton Pivoter. Pendant une
   * pose, Unity gère déjà R ; dans un champ, R reste une lettre.
   */
  function pivoterAuClavier(event: KeyboardEvent) {
    if (event.key !== 'r' && event.key !== 'R') return
    if (event.ctrlKey || event.metaKey || event.altKey || event.repeat) return
    if (
      mode.value !== 'construction' ||
      pose.value ||
      !objetSelectionne.value ||
      objetMural.value
    ) {
      return
    }
    const cible = event.target
    const champ = 'input, textarea, select, [contenteditable="true"]'
    if (cible instanceof Element && cible.closest(champ)) return
    event.preventDefault()
    pivoterObjet()
  }

  onMounted(() => window.addEventListener('keydown', pivoterAuClavier))
  onBeforeUnmount(() => window.removeEventListener('keydown', pivoterAuClavier))

  function deplacerObjetSelectionne() {
    const objet = objetSelectionne.value
    if (objet) lancerPose(objet.type, objet.key, objet.label)
  }

  /** Supprime l'objet ; ses constats restent enregistrés mais sont ignorés. */
  function supprimerObjetSelectionne() {
    const objet = objetSelectionne.value
    if (!objet || !plan.value) return
    const note = edls.value.some((edl) => edl.constats.some((c) => c.elementKey === objet.key))
    if (note && !window.confirm(`${objet.label} a déjà été noté. Le supprimer quand même ?`)) return
    const nouveau = supprimerObjet(plan.value, objet.key)
    fermerFicheConstruction()
    enregistrerPlan(nouveau, `${objet.label} : supprimé.`)
  }

  /** Modification du plan 2D : la fiche d'un objet disparu se ferme. */
  function modifierPlan(nouveau: Plan, annonce: string) {
    const key = selectionConstruction.value?.key
    if (key && !nouveau.objets.some((o) => o.key === key)) fermerFicheConstruction()
    enregistrerPlan(nouveau, annonce)
  }

  return {
    catalogue,
    gabarits,
    revetements,
    pieceDuPlan,
    pose,
    selectionConstruction,
    objetSelectionne,
    pieceObjetSelectionne,
    objetMural,
    recevoirCatalogue,
    doitRecadrer,
    choisirDansCatalogue,
    annulerPose,
    surPose,
    ouvrirFicheConstruction,
    ouvrirObjetDuPlan,
    fermerFicheConstruction,
    renommerObjet,
    changerCategorie,
    pivoterObjet,
    deplacerObjetSelectionne,
    supprimerObjetSelectionne,
    modifierPlan,
  }
}
