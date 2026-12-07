<script setup lang="ts">
/** Page d'état des lieux : la maquette 3D, les fiches et les listes d'éléments. */
import { computed, onMounted, ref } from 'vue'
import AglShell from '@/components/AglShell.vue'
import ComparisonCard from '@/components/ComparisonCard.vue'
import ComparisonList from '@/components/ComparisonList.vue'
import DefectList from '@/components/DefectList.vue'
import ElementCard, { type SaisieConstat } from '@/components/ElementCard.vue'
import ElementChecklist from '@/components/ElementChecklist.vue'
import LapinButton from '@/components/LapinButton.vue'
import MeterCard from '@/components/MeterCard.vue'
import IconeLucide from '@/components/IconeLucide.vue'
import ModeSwitch, { type ModeChoisi } from '@/components/ModeSwitch.vue'
import RoomButtons from '@/components/RoomButtons.vue'
import UnityViewer from '@/components/UnityViewer.vue'
import LogementSelector, { type ChoixLogement } from '@/components/LogementSelector.vue'
import PlanEditeur from '@/components/PlanEditeur.vue'
import CatalogueConstruction from '@/components/CatalogueConstruction.vue'
import FicheConstruction from '@/components/FicheConstruction.vue'
import { edlRepository, stockageActif } from '@/repositories'
import { useConstruction } from '@/composables/useConstruction'
import { useMessage } from '@/composables/useMessage'
import { usePilotageLapin } from '@/composables/usePilotageLapin'
import { usePleinEcran } from '@/composables/usePleinEcran'
import { clesDegradees } from '@/utils/comparaison'
import { portesInterieures } from '@/utils/plan'
import type { CibleCamera, ModeAffichage, PointPayload, UnityToVueMessage } from '@/types/bridge'
import type { Constat, Dossier, Edl, ElementKey, Etat, Logement, Plan, TypeEdl } from '@/types/edl'

/** Maquette de démo, servie en fichier statique. */
const DEMO_ID = 'appart-demo'
/** Dernier logement choisi, rouvert au prochain chargement. */
const CLE_LOGEMENT_COURANT = 'agl3d:logement-courant'

/** Logement affiché. */
const dossierId = ref(lirePreference() ?? DEMO_ID)

const viewer = ref<InstanceType<typeof UnityViewer> | null>(null)

const dossier = ref<Dossier | null>(null)
const erreurDossier = ref<string | null>(null)
const edls = ref<Edl[]>([])
const titre = computed(() => dossier.value?.logement.libelle ?? '')
const adresse = computed(() => dossier.value?.logement.adresse ?? '')
const mode = ref<ModeAffichage>('accueil')
const unityPret = ref(false)
const pieces = computed(() => dossier.value?.pieces ?? [])
/** Pièce visée par la caméra, d'après `roomChanged`. */
const pieceCourante = ref<CibleCamera | null>(null)

const entreeFaite = computed(() =>
  edls.value.some((edl) => edl.type === 'entree' && edl.constats.length > 0),
)

onMounted(async () => {
  await rafraichirLogements()
  await chargerLogement(dossierId.value)
})

/* ------------------------------- Logements ------------------------------- */

/** Logements construits dans ce navigateur. */
const logementsConstruits = ref<Logement[]>([])

const choixLogements = computed<ChoixLogement[]>(() => [
  {
    id: DEMO_ID,
    libelle: dossierId.value === DEMO_ID && titre.value ? titre.value : 'Appartement de démo',
    construit: false,
  },
  ...logementsConstruits.value.map((l) => ({ id: l.id, libelle: l.libelle, construit: true })),
])

/** Logement construit : il a un plan, des modes de construction et pas de lapin. */
const plan = computed<Plan | null>(() => dossier.value?.plan ?? null)
const estConstruit = computed(() => plan.value !== null)

const { message, afficherMessage } = useMessage()
const { lapinPilote, basculerLapin, arreterPilotage } = usePilotageLapin(viewer)

const sectionMaquette = ref<HTMLElement | null>(null)

function montrerMaquette() {
  sectionMaquette.value?.scrollIntoView({ block: 'nearest', behavior: 'smooth' })
}

const {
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
} = useConstruction({
  dossier,
  plan,
  edls,
  mode,
  viewer,
  afficherMessage,
  envoyerPlan,
  montrerMaquette,
})

/** Cadre de la 3D et de ses boutons, mis en plein écran avec eux. */
const cadre3d = ref<HTMLElement | null>(null)
const { pleinEcran, basculerPleinEcran } = usePleinEcran(cadre3d)

function lirePreference(): string | null {
  try {
    return localStorage.getItem(CLE_LOGEMENT_COURANT)
  } catch {
    return null
  }
}

function retenirLogement(id: string) {
  try {
    localStorage.setItem(CLE_LOGEMENT_COURANT, id)
  } catch (e) {
    console.warn('[AGL3D] Logement courant non retenu', e)
  }
}

async function rafraichirLogements() {
  logementsConstruits.value = await edlRepository.listLogements()
}

/** Numéro du dernier chargement, pour ignorer un chargement plus ancien qui finit après. */
let chargement = 0

/**
 * Charge un logement : dossier, constats, plan dans la 3D. Un logement neuf, ou sans pièce,
 * s'ouvre en construction. Si le logement est introuvable, on revient à la démo.
 */
async function chargerLogement(id: string) {
  const numero = ++chargement
  arreterPilotage()
  annulerPose()
  selection.value = null
  selectionConstruction.value = null
  pieceDuPlan.value = null
  pieceCourante.value = null
  try {
    const [d, e] = await Promise.all([edlRepository.getDossier(id), edlRepository.listEdls(id)])
    if (numero !== chargement) return
    erreurDossier.value = null
    dossier.value = d
    edls.value = e
    dossierId.value = id
    retenirLogement(id)
    mode.value = d.plan && d.plan.pieces.length === 0 ? 'construction' : 'accueil'
    // Si la 3D est déjà prête, elle attend le plan et ses repères.
    if (unityPret.value) {
      envoyerPlan()
      envoyerMode()
      envoyerPoints()
    }
  } catch (e) {
    if (numero !== chargement) return
    console.error('[AGL3D] Dossier illisible', e)
    if (id !== DEMO_ID) {
      afficherMessage("Ce logement n'a pas pu être ouvert.", true)
      await chargerLogement(DEMO_ID)
      return
    }
    erreurDossier.value = e instanceof Error ? e.message : String(e)
  }
}

async function creerLogement(saisie: { libelle: string; adresse: string }) {
  try {
    const d = await edlRepository.createLogement(saisie.libelle, saisie.adresse)
    await rafraichirLogements()
    await chargerLogement(d.logement.id)
    afficherMessage(`${d.logement.libelle}\u00a0: logement créé.`)
  } catch (e) {
    console.error('[AGL3D] Logement non créé', e)
    afficherMessage("Le logement n'a pas pu être créé.", true)
  }
}

async function supprimerLogement(id: string) {
  const libelle = logementsConstruits.value.find((l) => l.id === id)?.libelle ?? ''
  await edlRepository.deleteLogement(id)
  await rafraichirLogements()
  await chargerLogement(DEMO_ID)
  afficherMessage(`${libelle}\u00a0: logement supprimé.`)
}

const LIBELLES_MODE: Record<ModeAffichage, string> = {
  accueil: 'Maquette 3D',
  entree: 'Entrée',
  sortie: 'Sortie',
  comparer: 'Comparer',
  construction: 'Construire',
}

const filAriane = computed(() => ['États des lieux', titre.value, LIBELLES_MODE[mode.value]])

function envoyerMode() {
  viewer.value?.send('init', { dossierId: dossierId.value, mode: mode.value })
}

/** Envoie le plan du logement à Unity, ou demande l'appartement de démo. */
function envoyerPlan() {
  const p = plan.value
  viewer.value?.send('loadPlan', {
    demo: p === null,
    pieces: p?.pieces ?? [],
    objets: p?.objets ?? [],
  })
}

/** Passe dans le mode choisi. La caméra ne bouge pas : seuls les boutons de pièce la déplacent. */
function choisir(nouveauMode: ModeChoisi) {
  arreterPilotage()
  annulerPose()
  selection.value = null
  selectionConstruction.value = null
  mode.value = nouveauMode
  if (!unityPret.value) return
  envoyerMode()
  envoyerPoints()
}

/* --------------------------------- Fiche --------------------------------- */

/** Élément dont la fiche est ouverte, et abscisse du clic pour placer la fiche. */
const selection = ref<{ key: ElementKey; x: number } | null>(null)

const typeEdl = computed<TypeEdl | null>(() =>
  mode.value === 'entree' || mode.value === 'sortie' ? mode.value : null,
)

const edlCourant = computed(() => edls.value.find((edl) => edl.type === typeEdl.value) ?? null)

const elementSelectionne = computed(() => {
  const key = selection.value?.key
  return key ? (dossier.value?.elements.find((e) => e.key === key) ?? null) : null
})

const pieceSelectionnee = computed(() => {
  const pieceKey = elementSelectionne.value?.pieceKey
  return dossier.value?.pieces.find((p) => p.key === pieceKey)?.label ?? ''
})

const constatSelectionne = computed(
  () => edlCourant.value?.constats.find((c) => c.elementKey === selection.value?.key) ?? null,
)

const edlEntree = computed(() => edls.value.find((edl) => edl.type === 'entree') ?? null)

const releveEntree = computed(
  () =>
    edlEntree.value?.constats.find((c) => c.elementKey === selection.value?.key)?.releve ?? null,
)

const ficheAutorisee = computed(() => typeEdl.value !== null || mode.value === 'comparer')

/** Ouvre la fiche de l'élément cliqué. Sur l'accueil, le clic lance l'entrée. */
function ouvrirFiche(key: ElementKey, x: number) {
  const element = dossier.value?.elements.find((e) => e.key === key)
  const connu = element !== undefined
  if (element && mode.value === 'accueil') {
    // `init` retire la sélection : on la redonne.
    choisir('entree')
    viewer.value?.send('select', { key })
  }
  if (!ficheAutorisee.value || !connu) {
    if (!connu) console.warn(`[AGL3D] Élément inconnu du dossier : ${key}`)
    selection.value = null
    viewer.value?.send('select', { key: null })
    return
  }
  selection.value = { key, x }
}

/** Ouvre la fiche d'un élément de la liste : la 3D le sélectionne et la caméra s'en approche. */
function ouvrirDepuisListe(key: ElementKey) {
  if (!ficheAutorisee.value) return
  arreterPilotage()
  selection.value = { key, x: 0 }
  viewer.value?.send('select', { key })
  viewer.value?.send('focusElement', { key })
  montrerMaquette()
}

/** Ferme la fiche (croix, Échap) et retire la surbrillance dans la 3D. */
function fermerFiche() {
  selection.value = null
  viewer.value?.send('select', { key: null })
}

const LIBELLES_ETAT: Record<Etat, string> = { bon: 'Bon', usage: 'Usage', mauvais: 'Mauvais' }

/** Enregistre le constat, met à jour les repères et confirme. En cas d'échec, la fiche reste ouverte. */
async function validerFiche(saisie: SaisieConstat) {
  const key = selection.value?.key
  const type = typeEdl.value
  const element = elementSelectionne.value
  if (!key || !type || !element) return

  const ancien = constatSelectionne.value
  const constat: Constat = { ...ancien, elementKey: key, ...saisie, photo: ancien?.photo ?? null }
  try {
    const edl = await edlRepository.saveConstat(dossierId.value, type, constat)
    edls.value = [...edls.value.filter((e) => e.type !== type), edl]
  } catch (e) {
    console.error('[AGL3D] Constat non enregistré', e)
    afficherMessage("Le constat n'a pas pu être enregistré. Réessayez.", true)
    return
  }

  envoyerPoints()
  fermerFiche()
  const detail = saisie.releve
    ? `index ${saisie.releve.valeur.toLocaleString('fr-FR')}\u00a0${saisie.releve.unite}`
    : LIBELLES_ETAT[saisie.etat]
  afficherMessage(`${element.label}\u00a0: ${detail}, enregistré.`)
}

/* ------------------------------ Jeu de démo ------------------------------ */

const nombreConstats = computed(() => edls.value.reduce((n, edl) => n + edl.constats.length, 0))

/** Remplace les constats enregistrés par ceux du jeu de démo, après confirmation. */
async function chargerDemo() {
  if (
    nombreConstats.value > 0 &&
    !window.confirm('Remplacer les constats enregistrés sur cet appareil par le jeu de démo ?')
  ) {
    return
  }
  try {
    edls.value = await edlRepository.loadDemo(dossierId.value)
  } catch (e) {
    console.error('[AGL3D] Jeu de démo illisible', e)
    afficherMessage("Le jeu de démo n'a pas pu être chargé.", true)
    return
  }
  apresChangementEdls()
  afficherMessage('Jeu de démo chargé : entrée et sortie.')
}

/** Efface tous les constats enregistrés, après confirmation, et revient à l'accueil. */
async function toutEffacer() {
  if (!window.confirm(`Effacer tous les constats enregistrés ${lieuStockage.value} ?`)) return
  await edlRepository.reset(dossierId.value)
  edls.value = []
  arreterPilotage()
  annulerPose()
  selectionConstruction.value = null
  mode.value = estConstruit.value && pieces.value.length === 0 ? 'construction' : 'accueil'
  apresChangementEdls()
  afficherMessage('Constats effacés.')
}

/** Où sont enregistrées les données, pour les libellés. */
const lieuStockage = computed(() =>
  stockageActif.value === 'serveur' ? 'sur le serveur' : 'sur cet appareil',
)

/**
 * Efface toutes les données (logements construits et constats de tous les logements), après
 * confirmation, puis rouvre la démo sur l'accueil.
 */
async function reinitialiser() {
  const question =
    `Supprimer toutes les données enregistrées ${lieuStockage.value}\u00a0: ` +
    'logements construits et constats de tous les logements, démo comprise ?'
  if (!window.confirm(question)) return
  try {
    await edlRepository.resetAll()
  } catch (e) {
    console.error('[AGL3D] Réinitialisation impossible', e)
    afficherMessage("Les données n'ont pas pu être réinitialisées.", true)
    return
  }
  await rafraichirLogements()
  await chargerLogement(DEMO_ID)
  afficherMessage('Données réinitialisées.')
}

/** Ferme la fiche et renvoie le mode et les repères à Unity. */
function apresChangementEdls() {
  if (selection.value) fermerFiche()
  if (!unityPret.value) return
  envoyerMode()
  envoyerPoints()
}

const edlSortie = computed(() => edls.value.find((edl) => edl.type === 'sortie') ?? null)

const degradees = computed(() => clesDegradees(edlEntree.value, edlSortie.value))

/**
 * État des lieux affiché par les repères : celui en cours, la sortie en mode Comparer, sinon
 * le plus récent qui a des constats.
 */
const edlDesReperes = computed(() => {
  if (typeEdl.value) return edlCourant.value
  if (mode.value === 'comparer') return edlSortie.value
  const avecConstats = (type: TypeEdl) =>
    edls.value.find((edl) => edl.type === type && edl.constats.length > 0)
  return avecConstats('sortie') ?? avecConstats('entree') ?? null
})

/** Portes entre deux pièces : seule la porte d'entrée garde son étiquette dans la 3D. */
const sansEtiquette = computed(() =>
  plan.value ? portesInterieures(plan.value) : new Set<string>(),
)

/**
 * Envoie un repère par élément : coloré s'il est noté, gris sinon, marqué `degrade` en mode
 * Comparer. Aucun repère en construction.
 */
function envoyerPoints() {
  if (mode.value === 'construction') {
    viewer.value?.send('setPoints', { points: [] })
    return
  }
  const constats = edlDesReperes.value?.constats ?? []
  const points: PointPayload[] = (dossier.value?.elements ?? []).map((e) => ({
    key: e.key,
    label: e.label,
    etat: constats.find((c) => c.elementKey === e.key)?.etat ?? '',
    degrade: mode.value === 'comparer' && degradees.value.has(e.key),
    sansEtiquette: sansEtiquette.value.has(e.key),
  }))
  viewer.value?.send('setPoints', { points })
}

/** Déplace la caméra vers une pièce ; Unity répond par `roomChanged` à l'arrivée. */
function allerDans(room: CibleCamera) {
  arreterPilotage()
  viewer.value?.send('focusRoom', { room })
}

function onMessage(message: UnityToVueMessage) {
  console.debug('[AGL3D] Unity -> Vue', message)

  switch (message.type) {
    case 'ready':
      unityPret.value = true
      recevoirCatalogue(message.payload)
      if (dossier.value) envoyerPlan()
      envoyerMode()
      envoyerPoints()
      break
    case 'planLoaded':
      envoyerPoints()
      if (doitRecadrer()) allerDans('overview')
      break
    case 'pointSelected':
      if (mode.value === 'construction') {
        ouvrirFicheConstruction(message.payload.key, message.payload.x)
      } else {
        ouvrirFiche(message.payload.key, message.payload.x)
      }
      break
    case 'deselected':
      selection.value = null
      selectionConstruction.value = null
      break
    case 'roomChanged':
      pieceCourante.value = message.payload.room
      break
    case 'placed':
      surPose(message.payload)
      break
    case 'placingCancelled':
      pose.value = null
      break
  }
}
</script>

<template>
  <AglShell :fil-ariane="filAriane" :titre="titre" :sous-titre="adresse">
    <LogementSelector
      :logements="choixLogements"
      :courant="dossierId"
      @choisir="chargerLogement"
      @creer="creerLogement"
      @supprimer="supprimerLogement"
    />

    <div
      v-if="erreurDossier"
      class="flex items-start gap-3 rounded-md bg-mauvais-100 px-4 py-3 text-mauvais-500"
      role="alert"
    >
      <IconeLucide nom="triangle-alert" class="mt-0.5 shrink-0" />
      <div class="min-w-0">
        <p class="font-semibold">Les données du logement sont illisibles.</p>
        <p class="text-caption whitespace-pre-line">{{ erreurDossier }}</p>
      </div>
    </div>

    <div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_320px] xl:items-start">
      <section ref="sectionMaquette" class="overflow-hidden rounded-lg border border-neutrals-50">
        <div
          ref="cadre3d"
          :class="
            pleinEcran
              ? 'fixed inset-0 z-50 bg-white [&_.viewer]:h-full [&_.viewer]:aspect-auto!'
              : 'relative md:[&_.viewer]:min-h-[660px] max-md:[&_.viewer]:aspect-[4/5]!'
          "
        >
          <UnityViewer ref="viewer" @message="onMessage" />
          <button
            v-if="unityPret"
            type="button"
            class="absolute top-4 right-4 z-10 inline-flex size-9 cursor-pointer items-center justify-center rounded-sm border-2 border-primary-300 bg-white text-primary-300 shadow-raised focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300 max-md:top-3 max-md:right-3 max-md:size-12"
            :aria-label="pleinEcran ? 'Quitter le plein écran' : 'Plein écran'"
            :title="pleinEcran ? 'Quitter le plein écran' : 'Plein écran'"
            :aria-pressed="pleinEcran"
            @click="basculerPleinEcran"
          >
            <IconeLucide :nom="pleinEcran ? 'minimize' : 'maximize'" />
          </button>
          <ModeSwitch
            v-if="unityPret"
            :mode="mode"
            :entree-faite="entreeFaite"
            :fiche-ouverte="selection !== null"
            :construction="estConstruit"
            :vide="estConstruit && pieces.length === 0"
            @choisir="choisir"
          />
          <RoomButtons
            v-if="unityPret && mode !== 'accueil'"
            :pieces="pieces"
            :courante="pieceCourante"
            :aucune="lapinPilote"
            @focus="allerDans"
          >
            <LapinButton v-if="!estConstruit" :actif="lapinPilote" @basculer="basculerLapin" />
          </RoomButtons>
          <div
            class="pointer-events-none absolute inset-x-0 top-16 flex justify-center px-4 max-md:top-20"
            aria-live="polite"
          >
            <div
              v-if="pose"
              class="pointer-events-auto flex items-center gap-3 rounded-md bg-neutrals-400 py-1 pr-1 pl-4 text-white shadow-raised"
            >
              <IconeLucide nom="move" class="shrink-0" />
              <span>Pose en cours&nbsp;: {{ pose.label }}</span>
              <button
                type="button"
                class="inline-flex h-11 cursor-pointer items-center justify-center rounded-sm px-3 font-semibold text-white hover:bg-white/10 focus-visible:outline-2 focus-visible:outline-accent-300"
                @click="annulerPose"
              >
                Annuler
              </button>
            </div>
          </div>
          <FicheConstruction
            v-if="mode === 'construction' && objetSelectionne"
            :objet="objetSelectionne"
            :piece="pieceObjetSelectionne"
            :x="selectionConstruction?.x ?? 0"
            :mural="objetMural"
            @renommer="renommerObjet"
            @categorie="changerCategorie"
            @pivoter="pivoterObjet"
            @deplacer="deplacerObjetSelectionne"
            @supprimer="supprimerObjetSelectionne"
            @fermer="fermerFicheConstruction"
          />
          <ComparisonCard
            v-else-if="elementSelectionne && mode === 'comparer'"
            :element="elementSelectionne"
            :piece="pieceSelectionnee"
            :entree="edlEntree"
            :sortie="edlSortie"
            :x="selection?.x ?? 0"
            @fermer="fermerFiche"
          />
          <MeterCard
            v-else-if="elementSelectionne?.categorie === 'compteur' && typeEdl"
            :element="elementSelectionne"
            :piece="pieceSelectionnee"
            :constat="constatSelectionne"
            :x="selection?.x ?? 0"
            :type="typeEdl"
            :releve-entree="releveEntree"
            :date-entree="edlEntree?.date"
            @valider="validerFiche"
            @fermer="fermerFiche"
          />
          <ElementCard
            v-else-if="elementSelectionne"
            :element="elementSelectionne"
            :piece="pieceSelectionnee"
            :constat="constatSelectionne"
            :x="selection?.x ?? 0"
            @valider="validerFiche"
            @fermer="fermerFiche"
          />
        </div>
      </section>

      <!-- Construction : le catalogue à droite de la 3D, le plan en dessous. -->
      <template v-if="mode === 'construction' && plan">
        <CatalogueConstruction
          class="xl:sticky xl:top-4 xl:row-span-2"
          :catalogue="catalogue"
          :type-en-pose="pose?.type ?? null"
          :actif="unityPret && plan.pieces.length > 0"
          @choisir="choisirDansCatalogue"
        />
        <PlanEditeur
          class="xl:col-start-1"
          :plan="plan"
          :revetements="revetements"
          :gabarits="gabarits"
          :selection="pieceDuPlan"
          :objet-selectionne="objetSelectionne?.key ?? null"
          @modifier="modifierPlan"
          @selectionner="pieceDuPlan = $event"
          @ouvrir-objet="ouvrirObjetDuPlan"
          @signaler="afficherMessage($event, true)"
        />
      </template>
      <ElementChecklist
        v-else-if="unityPret && dossier && typeEdl"
        class="xl:sticky xl:top-4"
        :type="typeEdl"
        :pieces="dossier.pieces"
        :elements="dossier.elements"
        :constats="edlCourant?.constats ?? []"
        :selection="selection?.key ?? null"
        @ouvrir="ouvrirDepuisListe"
      />
      <!-- Mode Comparer : les défauts à droite de la 3D, tous les éléments en dessous. -->
      <template v-else-if="unityPret && dossier && mode === 'comparer'">
        <DefectList
          class="xl:sticky xl:top-4 xl:row-span-2"
          :pieces="dossier.pieces"
          :elements="dossier.elements"
          :entree="edlEntree"
          :sortie="edlSortie"
          :selection="selection?.key ?? null"
          @ouvrir="ouvrirDepuisListe"
        />
        <ComparisonList
          class="xl:col-start-1"
          :pieces="dossier.pieces"
          :elements="dossier.elements"
          :entree="edlEntree"
          :sortie="edlSortie"
          :selection="selection?.key ?? null"
          @ouvrir="ouvrirDepuisListe"
        />
      </template>
    </div>

    <div class="flex flex-wrap items-center gap-x-6 gap-y-2">
      <button
        v-if="!estConstruit"
        type="button"
        class="inline-flex h-9 cursor-pointer items-center justify-center rounded-sm border-2 border-primary-300 bg-white px-4 font-semibold text-primary-300 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300 disabled:cursor-not-allowed disabled:border-neutrals-50 disabled:text-neutrals-100"
        :disabled="!dossier"
        @click="chargerDemo"
      >
        Charger le jeu de démo
      </button>
      <button
        type="button"
        class="cursor-pointer font-semibold text-primary-300 underline-offset-4 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300 disabled:cursor-not-allowed disabled:text-neutrals-100 disabled:no-underline"
        :disabled="nombreConstats === 0"
        @click="toutEffacer"
      >
        Tout effacer
      </button>
      <button
        type="button"
        class="cursor-pointer font-semibold text-primary-300 underline-offset-4 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300"
        @click="reinitialiser"
      >
        Réinitialiser les données
      </button>
      <p class="text-neutrals-200">
        {{
          nombreConstats === 0
            ? 'Aucun constat'
            : `${nombreConstats} constat${nombreConstats > 1 ? 's' : ''}`
        }}
        enregistré{{ nombreConstats > 1 ? 's' : '' }} {{ lieuStockage }}
      </p>
    </div>

    <div
      class="pointer-events-none fixed inset-x-0 bottom-6 z-50 flex justify-center px-4"
      aria-live="polite"
    >
      <p
        v-if="message"
        class="flex items-center gap-2 rounded-md bg-neutrals-400 px-4 py-3 text-white shadow-raised"
      >
        <IconeLucide :nom="message.erreur ? 'circle-alert' : 'check'" />
        {{ message.texte }}
      </p>
    </div>
  </AglShell>
</template>
