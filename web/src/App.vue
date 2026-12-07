<script setup lang="ts">
/** Page d'état des lieux : la maquette 3D, les fiches et les listes d'éléments. */
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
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
import { edlRepository } from '@/repositories'
import { clesDegradees } from '@/utils/comparaison'
import type { CibleCamera, ModeAffichage, PointPayload, UnityToVueMessage } from '@/types/bridge'
import type { Constat, Dossier, Edl, ElementKey, Etat, TypeEdl } from '@/types/edl'

const DOSSIER_ID = 'appart-demo'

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
  try {
    const [d, e] = await Promise.all([
      edlRepository.getDossier(DOSSIER_ID),
      edlRepository.listEdls(DOSSIER_ID),
    ])
    dossier.value = d
    edls.value = e
    // Si la 3D est déjà prête, elle attend ses repères.
    if (unityPret.value) envoyerPoints()
  } catch (e) {
    console.error('[AGL3D] Dossier illisible', e)
    erreurDossier.value = e instanceof Error ? e.message : String(e)
  }
})

const LIBELLES_MODE: Record<ModeAffichage, string> = {
  accueil: 'Maquette 3D',
  entree: 'Entrée',
  sortie: 'Sortie',
  comparer: 'Comparer',
}

const filAriane = computed(() => ['États des lieux', titre.value, LIBELLES_MODE[mode.value]])

function envoyerMode() {
  viewer.value?.send('init', { dossierId: DOSSIER_ID, mode: mode.value })
}

/** Passe dans le mode choisi. La caméra ne bouge pas : seuls les boutons de pièce la déplacent. */
function choisir(nouveauMode: ModeChoisi) {
  arreterPilotage()
  selection.value = null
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

const sectionMaquette = ref<HTMLElement | null>(null)

/** Ouvre la fiche d'un élément de la liste : la 3D le sélectionne et la caméra s'en approche. */
function ouvrirDepuisListe(key: ElementKey) {
  if (!ficheAutorisee.value) return
  arreterPilotage()
  selection.value = { key, x: 0 }
  viewer.value?.send('select', { key })
  viewer.value?.send('focusElement', { key })
  sectionMaquette.value?.scrollIntoView({ block: 'nearest', behavior: 'smooth' })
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
    const edl = await edlRepository.saveConstat(DOSSIER_ID, type, constat)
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
    edls.value = await edlRepository.loadDemo(DOSSIER_ID)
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
  if (!window.confirm('Effacer tous les constats enregistrés sur cet appareil ?')) return
  await edlRepository.reset(DOSSIER_ID)
  edls.value = []
  arreterPilotage()
  mode.value = 'accueil'
  apresChangementEdls()
  afficherMessage('Constats effacés.')
}

/** Ferme la fiche et renvoie le mode et les repères à Unity. */
function apresChangementEdls() {
  if (selection.value) fermerFiche()
  if (!unityPret.value) return
  envoyerMode()
  envoyerPoints()
}

/* ------------------------------ Message ------------------------------- */

/** Message de confirmation en bas de l'écran. */
const message = ref<{ texte: string; erreur: boolean } | null>(null)
let minuterieMessage: ReturnType<typeof setTimeout> | undefined

function afficherMessage(texte: string, erreur = false) {
  message.value = { texte, erreur }
  clearTimeout(minuterieMessage)
  minuterieMessage = setTimeout(() => (message.value = null), 4000)
}

onBeforeUnmount(() => clearTimeout(minuterieMessage))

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

/** Envoie un repère par élément : coloré s'il est noté, gris sinon, marqué `degrade` en mode Comparer. */
function envoyerPoints() {
  const constats = edlDesReperes.value?.constats ?? []
  const points: PointPayload[] = (dossier.value?.elements ?? []).map((e) => ({
    key: e.key,
    label: e.label,
    etat: constats.find((c) => c.elementKey === e.key)?.etat ?? '',
    degrade: mode.value === 'comparer' && degradees.value.has(e.key),
  }))
  viewer.value?.send('setPoints', { points })
}

/** Déplace la caméra vers une pièce ; Unity répond par `roomChanged` à l'arrivée. */
function allerDans(room: CibleCamera) {
  arreterPilotage()
  viewer.value?.send('focusRoom', { room })
}

/* --------------------------- Pilotage du lapin --------------------------- */

/** Vrai quand le lapin se pilote au clavier, caméra derrière lui. */
const lapinPilote = ref(false)

/** Prend le contrôle du lapin, ou le rend en revenant à la vue d'ensemble. */
function basculerLapin() {
  if (lapinPilote.value) {
    arreterPilotage()
    viewer.value?.send('focusRoom', { room: 'overview' })
    return
  }
  lapinPilote.value = true
  viewer.value?.send('controleLapin', { actif: true })
  // Le clavier va à Unity tant que le canvas a le focus.
  viewer.value?.focus()
}

/** Touches du pilotage qui feraient aussi défiler la page. */
const TOUCHES_DEFILEMENT = new Set(['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', ' '])

/** Pendant le pilotage, les flèches et Espace pilotent le lapin sans faire défiler la page. */
function bloquerDefilement(event: KeyboardEvent) {
  if (!lapinPilote.value || !TOUCHES_DEFILEMENT.has(event.key)) return
  const cible = event.target as HTMLElement | null
  if (cible?.closest('input, textarea, select, [contenteditable="true"]')) return
  event.preventDefault()
}

onMounted(() => window.addEventListener('keydown', bloquerDefilement))
onBeforeUnmount(() => window.removeEventListener('keydown', bloquerDefilement))

/** Rend la main sur le lapin sans bouger la caméra. */
function arreterPilotage() {
  if (!lapinPilote.value) return
  lapinPilote.value = false
  viewer.value?.send('controleLapin', { actif: false })
}

function onMessage(message: UnityToVueMessage) {
  console.debug('[AGL3D] Unity -> Vue', message)

  switch (message.type) {
    case 'ready':
      unityPret.value = true
      envoyerMode()
      envoyerPoints()
      break
    case 'pointSelected':
      ouvrirFiche(message.payload.key, message.payload.x)
      break
    case 'deselected':
      selection.value = null
      break
    case 'roomChanged':
      pieceCourante.value = message.payload.room
      break
  }
}
</script>

<template>
  <AglShell :fil-ariane="filAriane" :titre="titre" :sous-titre="adresse">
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
        <div class="relative md:[&_.viewer]:min-h-[660px] max-md:[&_.viewer]:aspect-[4/5]!">
          <UnityViewer ref="viewer" @message="onMessage" />
          <ModeSwitch
            v-if="unityPret"
            :mode="mode"
            :entree-faite="entreeFaite"
            :fiche-ouverte="selection !== null"
            @choisir="choisir"
          />
          <RoomButtons
            v-if="unityPret && mode !== 'accueil'"
            :pieces="pieces"
            :courante="pieceCourante"
            :aucune="lapinPilote"
            @focus="allerDans"
          >
            <LapinButton :actif="lapinPilote" @basculer="basculerLapin" />
          </RoomButtons>
          <ComparisonCard
            v-if="elementSelectionne && mode === 'comparer'"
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

      <ElementChecklist
        v-if="unityPret && dossier && typeEdl"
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
      <p class="text-neutrals-200">
        {{
          nombreConstats === 0
            ? 'Aucun constat'
            : `${nombreConstats} constat${nombreConstats > 1 ? 's' : ''}`
        }}
        enregistré{{ nombreConstats > 1 ? 's' : '' }} sur cet appareil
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
