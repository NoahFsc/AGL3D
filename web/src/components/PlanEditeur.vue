<script setup lang="ts">
/**
 * Plan 2D d'un logement construit : grille de 0,5 m, nord en haut (y SVG = -z). On trace une
 * pièce en glissant sur la grille vide, on la sélectionne pour la renommer, la déplacer, la
 * redimensionner ou la supprimer. Les objets posés y sont des pastilles.
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, useId, watch } from 'vue'
import IconeLucide from '@/components/IconeLucide.vue'
import type { Revetement } from '@/types/bridge'
import type { PieceKey, Plan, PlanPiece } from '@/types/edl'
import { formaterNombre } from '@/utils/etats'
import {
  ajouterPiece,
  aligner,
  clePiece,
  emplacementLibre,
  erreurEmprise,
  erreurRedimensionnement,
  libellePieceParDefaut,
  modifierPiece,
  pieceDeObjet,
  supprimerPiece,
  type Emprise,
  type Gabarit,
} from '@/utils/plan'

const props = defineProps<{
  plan: Plan
  /** Pièce sélectionnée sur le plan. */
  selection: PieceKey | null
  /** Objet dont la fiche est ouverte. */
  objetSelectionne: string | null
  /** Revêtements reçus dans `ready` ; vide avec un build Unity qui n'en envoie pas. */
  revetements: Revetement[]
  /** Taille des objets par type, d'après le catalogue : vide avec un build qui ne l'envoie pas. */
  gabarits: ReadonlyMap<string, Gabarit>
}>()

const emit = defineEmits<{
  /** Nouveau plan, à enregistrer et envoyer à Unity, avec un message de confirmation. */
  modifier: [plan: Plan, annonce: string]
  selectionner: [key: PieceKey | null]
  ouvrirObjet: [key: string]
  signaler: [texte: string]
}>()

const idGrille = useId()
const idGrilleMetre = useId()
const svg = ref<SVGSVGElement | null>(null)

/* --------------------------------- Vue --------------------------------- */

/** Cadre visible : au moins 8 × 6 m, et toutes les pièces avec 1 m de marge. */
const cadre = computed(() => {
  const pieces = props.plan.pieces
  const minX = Math.floor(Math.min(0, ...pieces.map((p) => p.x))) - 1
  const maxX = Math.ceil(Math.max(8, ...pieces.map((p) => p.x + p.largeur))) + 1
  const minZ = Math.floor(Math.min(0, ...pieces.map((p) => p.z))) - 1
  const maxZ = Math.ceil(Math.max(6, ...pieces.map((p) => p.z + p.profondeur))) + 1
  return { minX, maxX, minZ, maxZ }
})

const viewBox = computed(() => {
  const c = cadre.value
  return `${c.minX} ${-c.maxZ} ${c.maxX - c.minX} ${c.maxZ - c.minZ}`
})

function aire(p: Emprise): string {
  return `${formaterNombre(p.largeur * p.profondeur)} m²`
}

function dimensions(p: Emprise): string {
  return `${formaterNombre(p.largeur)} × ${formaterNombre(p.profondeur)} m`
}

/* ------------------------------- Gestes ------------------------------- */

/** Bords tirés pendant un redimensionnement. */
interface Bords {
  nord: boolean
  sud: boolean
  est: boolean
  ouest: boolean
}

/**
 * Geste en cours sur le plan : tracer une pièce sur la grille vide, déplacer la pièce
 * sélectionnée en la glissant, ou la redimensionner avec une poignée.
 */
type Geste =
  | { type: 'tracer'; debut: Point; courant: Point }
  | { type: 'deplacer'; piece: PlanPiece; debut: Point; courant: Point }
  | { type: 'redimensionner'; piece: PlanPiece; bords: Bords; debut: Point; courant: Point }

interface Point {
  x: number
  z: number
}

const geste = ref<Geste | null>(null)

/** Point de la grille sous le pointeur, en mètres. */
function pointGrille(event: PointerEvent): Point | null {
  const matrice = svg.value?.getScreenCTM()
  if (!matrice) return null
  const p = new DOMPoint(event.clientX, event.clientY).matrixTransform(matrice.inverse())
  return { x: aligner(p.x), z: aligner(-p.y) }
}

/** Emprise visée par le geste en cours. */
const brouillon = computed<Emprise | null>(() => {
  const g = geste.value
  if (!g) return null
  const dx = g.courant.x - g.debut.x
  const dz = g.courant.z - g.debut.z
  if (g.type === 'tracer') {
    return {
      x: Math.min(g.debut.x, g.courant.x),
      z: Math.min(g.debut.z, g.courant.z),
      largeur: Math.abs(dx),
      profondeur: Math.abs(dz),
    }
  }
  const p = g.piece
  if (g.type === 'deplacer') return { ...p, x: p.x + dx, z: p.z + dz }
  const ouest = p.x + (g.bords.ouest ? dx : 0)
  const est = p.x + p.largeur + (g.bords.est ? dx : 0)
  const sud = p.z + (g.bords.sud ? dz : 0)
  const nord = p.z + p.profondeur + (g.bords.nord ? dz : 0)
  return {
    x: Math.min(ouest, est),
    z: Math.min(sud, nord),
    largeur: Math.max(0, est - ouest),
    profondeur: Math.max(0, nord - sud),
  }
})

const erreurBrouillon = computed(() => {
  const g = geste.value
  if (!g || !brouillon.value) return null
  if (g.type === 'tracer') return erreurEmprise(props.plan, brouillon.value)
  return (
    erreurEmprise(props.plan, brouillon.value, g.piece.key) ??
    (g.type === 'deplacer'
      ? null
      : erreurRedimensionnement(props.plan, g.piece.key, brouillon.value, props.gabarits))
  )
})

/** Vrai si le geste n'a rien changé à la pièce : on ne montre pas d'aperçu. */
const brouillonInchange = computed(() => {
  const g = geste.value
  const e = brouillon.value
  if (!g || !e || g.type === 'tracer') return false
  const p = g.piece
  return e.x === p.x && e.z === p.z && e.largeur === p.largeur && e.profondeur === p.profondeur
})

/** Démarre un geste et capture le pointeur, pour suivre la souris même hors du plan. */
function demarrer(event: PointerEvent, creerGeste: (p: Point) => Geste) {
  if (event.button !== 0) return
  const p = pointGrille(event)
  if (!p) return
  geste.value = creerGeste(p)
  try {
    svg.value?.setPointerCapture(event.pointerId)
  } catch {
    // Pointeur synthétique sans capture possible : les événements suivants suffisent.
  }
}

/** Appui sur la grille vide : tracé d'une nouvelle pièce. */
function commencer(event: PointerEvent) {
  demarrer(event, (p) => ({ type: 'tracer', debut: p, courant: p }))
}

/** Appui sur une pièce : elle est sélectionnée et peut se déplacer tout de suite. */
function saisirPiece(piece: PlanPiece, event: PointerEvent) {
  event.stopPropagation()
  if (props.selection !== piece.key) emit('selectionner', piece.key)
  demarrer(event, (p) => ({ type: 'deplacer', piece, debut: p, courant: p }))
}

/** Appui sur une poignée de la pièce sélectionnée : redimensionnement. */
function saisirPoignee(piece: PlanPiece, bords: Bords, event: PointerEvent) {
  event.stopPropagation()
  demarrer(event, (p) => ({ type: 'redimensionner', piece, bords, debut: p, courant: p }))
}

function suivre(event: PointerEvent) {
  if (!geste.value) return
  geste.value.courant = pointGrille(event) ?? geste.value.courant
}

/** Fin du geste : la position du relâché compte, même sans mouvement intermédiaire. */
function terminer(event: PointerEvent) {
  const g = geste.value
  if (!g) return
  g.courant = pointGrille(event) ?? g.courant
  const emprise = brouillon.value
  const erreur = erreurBrouillon.value
  const inchange = brouillonInchange.value
  geste.value = null
  if (!emprise) return

  if (g.type === 'tracer') {
    // Un simple clic sur la grille vide retire la sélection.
    if (emprise.largeur === 0 && emprise.profondeur === 0) {
      emit('selectionner', null)
      return
    }
    if (erreur) {
      emit('signaler', `Pièce refusée\u00a0: ${erreur.toLowerCase()}.`)
      return
    }
    creer(emprise)
    return
  }

  if (inchange) return
  if (erreur) {
    emit('signaler', `Modification refusée\u00a0: ${erreur.toLowerCase()}.`)
    return
  }
  const deplacement = g.type === 'deplacer'
  emit(
    'modifier',
    modifierPiece(props.plan, g.piece.key, emprise, deplacement, props.gabarits),
    `${g.piece.label}\u00a0: ${deplacement ? 'déplacée' : 'redimensionnée'}.`,
  )
}

function annulerTrace() {
  geste.value = null
}

/* ------------------------------ Poignées ------------------------------ */

const largeurSvg = ref(0)
const pointeurGrossier = window.matchMedia?.('(pointer: coarse)').matches ?? false
let observateur: ResizeObserver | undefined

onMounted(() => {
  if (!svg.value) return
  observateur = new ResizeObserver(([entree]) => {
    largeurSvg.value = entree?.contentRect.width ?? 0
  })
  observateur.observe(svg.value)
})
onBeforeUnmount(() => observateur?.disconnect())

/** Pixels par mètre à l'écran. */
const echelle = computed(() => {
  const metres = cadre.value.maxX - cadre.value.minX
  return largeurSvg.value > 0 ? largeurSvg.value / metres : 40
})

/** Poignées de la pièce sélectionnée : zones de prise invisibles et carrés visibles. */
const poignees = computed(() => {
  const piece = pieceChoisie.value
  if (!piece || geste.value) return []
  // Zone de prise : 44 px au doigt, 16 px à la souris, sans manger toute la pièce.
  const cible = (pointeurGrossier ? 44 : 16) / echelle.value
  const e = Math.min(Math.max(cible, 0.3), Math.min(piece.largeur, piece.profondeur) / 3)
  const v = 9 / echelle.value
  const { x, z, largeur: l, profondeur: p } = piece
  const haut = -(z + p)
  const bas = -z
  const sans: Bords = { nord: false, sud: false, est: false, ouest: false }
  const zones = [
    // Bords d'abord, coins ensuite : les coins passent au-dessus.
    {
      id: 'n',
      bords: { ...sans, nord: true },
      curseur: 'ns-resize',
      cx: x + l / 2,
      cy: haut,
      w: l,
      h: e,
    },
    {
      id: 's',
      bords: { ...sans, sud: true },
      curseur: 'ns-resize',
      cx: x + l / 2,
      cy: bas,
      w: l,
      h: e,
    },
    {
      id: 'e',
      bords: { ...sans, est: true },
      curseur: 'ew-resize',
      cx: x + l,
      cy: haut + p / 2,
      w: e,
      h: p,
    },
    {
      id: 'o',
      bords: { ...sans, ouest: true },
      curseur: 'ew-resize',
      cx: x,
      cy: haut + p / 2,
      w: e,
      h: p,
    },
    {
      id: 'ne',
      bords: { ...sans, nord: true, est: true },
      curseur: 'nesw-resize',
      cx: x + l,
      cy: haut,
      w: e,
      h: e,
    },
    {
      id: 'no',
      bords: { ...sans, nord: true, ouest: true },
      curseur: 'nwse-resize',
      cx: x,
      cy: haut,
      w: e,
      h: e,
    },
    {
      id: 'se',
      bords: { ...sans, sud: true, est: true },
      curseur: 'nwse-resize',
      cx: x + l,
      cy: bas,
      w: e,
      h: e,
    },
    {
      id: 'so',
      bords: { ...sans, sud: true, ouest: true },
      curseur: 'nesw-resize',
      cx: x,
      cy: bas,
      w: e,
      h: e,
    },
  ]
  return zones.map((zone) => ({ ...zone, piece, v }))
})

/** Ajoute une pièce, la sélectionne et met le focus sur son nom. */
function creer(emprise: Emprise) {
  const label = libellePieceParDefaut(props.plan)
  const key = clePiece(label, props.plan)
  emit('modifier', ajouterPiece(props.plan, label, emprise), `${label} ajoutée.`)
  emit('selectionner', key)
  focusNom.value = true
}

function ajouterParBouton() {
  creer(emplacementLibre(props.plan))
}

/* ------------------------------ Sélection ------------------------------ */

const pieceChoisie = computed(
  () => props.plan.pieces.find((p) => p.key === props.selection) ?? null,
)

const objetsParPiece = computed(() => {
  const n = new Map<string, number>()
  for (const o of props.plan.objets)
    n.set(pieceDeObjet(o.key), (n.get(pieceDeObjet(o.key)) ?? 0) + 1)
  return n
})

function choisirPiece(key: PieceKey, event?: Event) {
  event?.stopPropagation()
  emit('selectionner', key)
}

/* ----------------------------- Formulaire ----------------------------- */

const idNom = useId()
const champNom = ref<HTMLInputElement | null>(null)
const focusNom = ref(false)
const nom = ref('')
const saisie = ref<Record<'x' | 'z' | 'largeur' | 'profondeur', string | number>>({
  x: '',
  z: '',
  largeur: '',
  profondeur: '',
})
const erreurFormulaire = ref<string | null>(null)

function remplir(piece: PlanPiece | null) {
  nom.value = piece?.label ?? ''
  saisie.value = piece
    ? {
        x: String(piece.x),
        z: String(piece.z),
        largeur: String(piece.largeur),
        profondeur: String(piece.profondeur),
      }
    : { x: '', z: '', largeur: '', profondeur: '' }
}

watch(
  pieceChoisie,
  async (piece, ancienne) => {
    if (piece?.key !== ancienne?.key) erreurFormulaire.value = null
    remplir(piece)
    if (piece && focusNom.value) {
      focusNom.value = false
      await nextTick()
      champNom.value?.focus()
      champNom.value?.select()
    }
  },
  { immediate: true },
)

function renommer() {
  const piece = pieceChoisie.value
  if (!piece) return
  const label = nom.value.trim()
  if (!label || label === piece.label) {
    nom.value = piece.label
    return
  }
  emit(
    'modifier',
    {
      ...props.plan,
      pieces: props.plan.pieces.map((p) => (p.key === piece.key ? { ...p, label } : p)),
    },
    `Pièce renommée en ${label}.`,
  )
}

/** Lit un nombre saisi, virgule acceptée, arrondi à la grille. */
function lireNombre(valeur: string | number): number | null {
  const texte = String(valeur).trim()
  const n = Number(texte.replace(',', '.'))
  return texte !== '' && Number.isFinite(n) ? aligner(n) : null
}

function redimensionner() {
  const piece = pieceChoisie.value
  if (!piece) return
  const s = saisie.value
  const emprise = {
    x: lireNombre(s.x),
    z: lireNombre(s.z),
    largeur: lireNombre(s.largeur),
    profondeur: lireNombre(s.profondeur),
  }
  if (Object.values(emprise).some((v) => v === null)) {
    erreurFormulaire.value = 'Nombre attendu'
    remplir(piece)
    return
  }
  const valide = emprise as Emprise
  // Taille inchangée : la pièce se déplace avec ses objets ; sinon les objets muraux
  // suivent leur mur et chaque objet doit encore tenir dans la pièce.
  const deplacement = valide.largeur === piece.largeur && valide.profondeur === piece.profondeur
  const erreur =
    erreurEmprise(props.plan, valide, piece.key) ??
    (deplacement ? null : erreurRedimensionnement(props.plan, piece.key, valide, props.gabarits))
  if (erreur) {
    erreurFormulaire.value = erreur
    remplir(piece)
    return
  }
  erreurFormulaire.value = null
  const inchange =
    valide.x === piece.x &&
    valide.z === piece.z &&
    valide.largeur === piece.largeur &&
    valide.profondeur === piece.profondeur
  if (inchange) {
    remplir(piece)
    return
  }
  emit(
    'modifier',
    modifierPiece(props.plan, piece.key, valide, deplacement, props.gabarits),
    `${piece.label} modifiée.`,
  )
}

function supprimer() {
  const piece = pieceChoisie.value
  if (!piece) return
  const n = objetsParPiece.value.get(piece.key) ?? 0
  const detail = n > 0 ? ` et ${n === 1 ? 'son objet' : `ses ${n} objets`}` : ''
  if (!window.confirm(`Supprimer ${piece.label}${detail} ?`)) return
  emit('modifier', supprimerPiece(props.plan, piece.key), `${piece.label} supprimée.`)
  emit('selectionner', null)
}

/** Revêtements proposés pour une cible : le premier est le défaut, de valeur vide. */
function optionsRevetement(cible: Revetement['cible']): { valeur: string; label: string }[] {
  return props.revetements
    .filter((r) => r.cible === cible)
    .map((r, i) => ({ valeur: i === 0 ? '' : r.id, label: r.label }))
}

const optionsSol = computed(() => optionsRevetement('sol'))
const optionsMurs = computed(() => optionsRevetement('murs'))

/** Valeur affichée : un id inconnu ou celui du défaut donne le défaut. */
function valeurRevetement(id: string, options: { valeur: string }[]): string {
  return options.some((o) => o.valeur === id) ? id : ''
}

function changerRevetement(champ: 'revetementSol' | 'revetementMurs', event: Event) {
  const piece = pieceChoisie.value
  if (!piece) return
  const valeur = (event.target as HTMLSelectElement).value
  if (valeur === piece[champ]) return
  emit(
    'modifier',
    {
      ...props.plan,
      pieces: props.plan.pieces.map((p) => (p.key === piece.key ? { ...p, [champ]: valeur } : p)),
    },
    `${piece.label}\u00a0: ${champ === 'revetementSol' ? 'sol modifié' : 'murs modifiés'}.`,
  )
}

const idSol = useId()
const idMurs = useId()

const CHAMPS = [
  { cle: 'x', label: 'X', aria: 'Position x du coin sud-ouest, en mètres' },
  { cle: 'z', label: 'Z', aria: 'Position z du coin sud-ouest, en mètres' },
  { cle: 'largeur', label: 'Largeur', aria: 'Largeur, en mètres' },
  { cle: 'profondeur', label: 'Profondeur', aria: 'Profondeur, en mètres' },
] as const

const BOUTON =
  'inline-flex h-11 cursor-pointer items-center justify-center gap-2 rounded-sm border-2 px-4 font-semibold whitespace-nowrap focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300'
</script>

<template>
  <section
    class="flex flex-col gap-4 rounded-lg border border-neutrals-50 bg-white p-4"
    aria-label="Plan du logement"
  >
    <header class="flex flex-wrap items-center justify-between gap-3">
      <h2 class="text-h3 font-semibold">Plan</h2>
      <button
        type="button"
        :class="[BOUTON, 'border-primary-300 bg-white text-primary-300 max-md:w-full']"
        @click="ajouterParBouton"
      >
        <IconeLucide nom="plus" />
        Ajouter une pièce
      </button>
    </header>

    <div class="grid gap-4 lg:grid-cols-[minmax(0,1fr)_260px] lg:items-start">
      <svg
        ref="svg"
        :viewBox="viewBox"
        class="block h-auto max-h-[520px] w-full cursor-crosshair touch-none rounded-md border border-neutrals-50 bg-white select-none"
        role="group"
        aria-label="Plan des pièces, nord en haut"
        @pointerdown="commencer"
        @pointermove="suivre"
        @pointerup="terminer"
        @pointercancel="annulerTrace"
      >
        <defs>
          <pattern :id="idGrille" width="0.5" height="0.5" patternUnits="userSpaceOnUse">
            <path
              d="M 0.5 0 L 0 0 0 0.5"
              fill="none"
              class="stroke-neutrals-50"
              stroke-width="0.01"
            />
          </pattern>
          <pattern :id="idGrilleMetre" width="1" height="1" patternUnits="userSpaceOnUse">
            <rect width="1" height="1" :fill="`url(#${idGrille})`" />
            <path d="M 1 0 L 0 0 0 1" fill="none" class="stroke-neutrals-50" stroke-width="0.03" />
          </pattern>
        </defs>
        <rect
          :x="cadre.minX"
          :y="-cadre.maxZ"
          :width="cadre.maxX - cadre.minX"
          :height="cadre.maxZ - cadre.minZ"
          :fill="`url(#${idGrilleMetre})`"
        />

        <g
          v-for="piece in plan.pieces"
          :key="piece.key"
          role="button"
          tabindex="0"
          class="outline-none [&:focus-visible>rect]:stroke-accent-300"
          :class="selection === piece.key ? 'cursor-move' : 'cursor-pointer'"
          :aria-label="`${piece.label}, ${dimensions(piece)}`"
          :aria-pressed="selection === piece.key"
          @pointerdown="saisirPiece(piece, $event)"
          @keydown.enter.prevent="choisirPiece(piece.key)"
          @keydown.space.prevent="choisirPiece(piece.key)"
        >
          <rect
            :x="piece.x"
            :y="-(piece.z + piece.profondeur)"
            :width="piece.largeur"
            :height="piece.profondeur"
            stroke-width="0.08"
            :class="
              selection === piece.key
                ? 'fill-primary-100/50 stroke-primary-300'
                : 'fill-white stroke-neutrals-300 hover:fill-neutrals-50/40'
            "
          />
          <text
            :x="piece.x + piece.largeur / 2"
            :y="-(piece.z + piece.profondeur / 2)"
            text-anchor="middle"
            font-size="0.38"
            class="pointer-events-none fill-neutrals-400"
            :font-weight="selection === piece.key ? 600 : 400"
          >
            {{ piece.label }}
          </text>
          <text
            :x="piece.x + piece.largeur / 2"
            :y="-(piece.z + piece.profondeur / 2) + 0.45"
            text-anchor="middle"
            font-size="0.3"
            class="pointer-events-none fill-neutrals-200"
          >
            {{ aire(piece) }}
          </text>
        </g>

        <g
          v-for="objet in plan.objets"
          :key="objet.key"
          class="cursor-pointer"
          @pointerdown.stop="emit('ouvrirObjet', objet.key)"
        >
          <title>{{ objet.label }}</title>
          <circle :cx="objet.x" :cy="-objet.z" r="0.3" fill="transparent" />
          <circle
            :cx="objet.x"
            :cy="-objet.z"
            r="0.16"
            stroke-width="0.05"
            class="stroke-white"
            :class="objetSelectionne === objet.key ? 'fill-primary-300' : 'fill-neutrals-200'"
          />
        </g>

        <g v-for="zone in poignees" :key="zone.id">
          <rect
            :x="zone.cx - zone.w / 2"
            :y="zone.cy - zone.h / 2"
            :width="zone.w"
            :height="zone.h"
            fill="transparent"
            :style="{ cursor: zone.curseur }"
            @pointerdown="saisirPoignee(zone.piece, zone.bords, $event)"
          />
          <rect
            :x="zone.cx - zone.v / 2"
            :y="zone.cy - zone.v / 2"
            :width="zone.v"
            :height="zone.v"
            :stroke-width="zone.v / 4"
            class="pointer-events-none fill-white stroke-primary-300"
          />
        </g>

        <g v-if="brouillon && !brouillonInchange" class="pointer-events-none">
          <rect
            :x="brouillon.x"
            :y="-(brouillon.z + brouillon.profondeur)"
            :width="Math.max(brouillon.largeur, 0.02)"
            :height="Math.max(brouillon.profondeur, 0.02)"
            stroke-width="0.06"
            stroke-dasharray="0.2 0.12"
            :class="
              erreurBrouillon
                ? 'fill-mauvais-100/60 stroke-mauvais-300'
                : 'fill-primary-100/40 stroke-primary-300'
            "
          />
          <text
            :x="brouillon.x + brouillon.largeur / 2"
            :y="-(brouillon.z + brouillon.profondeur) - 0.2"
            text-anchor="middle"
            font-size="0.32"
            :class="erreurBrouillon ? 'fill-mauvais-500' : 'fill-neutrals-400'"
          >
            {{ dimensions(brouillon) }}
          </text>
        </g>

        <g
          class="pointer-events-none"
          :transform="`translate(${cadre.maxX - 0.8} ${-cadre.maxZ + 0.5})`"
        >
          <path d="M 0 0 L 0.22 0.6 L 0 0.48 L -0.22 0.6 Z" class="fill-neutrals-300" />
          <text y="1.05" text-anchor="middle" font-size="0.36" class="fill-neutrals-300">N</text>
        </g>
      </svg>

      <div v-if="pieceChoisie" class="flex flex-col gap-3">
        <form class="flex flex-col gap-1" @submit.prevent="renommer">
          <label :for="idNom" class="text-caption font-semibold text-neutrals-200">Nom</label>
          <input
            :id="idNom"
            ref="champNom"
            v-model="nom"
            maxlength="60"
            class="h-11 rounded-sm border border-neutrals-50 px-3 focus-visible:border-neutrals-300 focus-visible:outline-none"
            @change="renommer"
          />
        </form>
        <form class="grid grid-cols-2 gap-3" @submit.prevent="redimensionner">
          <label v-for="champ in CHAMPS" :key="champ.cle" class="flex min-w-0 flex-col gap-1">
            <span class="text-caption font-semibold text-neutrals-200">
              {{ champ.label }}&nbsp;(m)
            </span>
            <input
              v-model="saisie[champ.cle]"
              type="number"
              step="0.5"
              :min="champ.cle === 'largeur' || champ.cle === 'profondeur' ? 1.5 : undefined"
              inputmode="decimal"
              class="h-11 w-full min-w-0 rounded-sm border border-neutrals-50 px-3 focus-visible:border-neutrals-300 focus-visible:outline-none"
              :aria-label="champ.aria"
              @change="redimensionner"
            />
          </label>
        </form>
        <div v-if="optionsSol.length || optionsMurs.length" class="grid grid-cols-2 gap-3">
          <div v-if="optionsSol.length" class="flex min-w-0 flex-col gap-1">
            <label :for="idSol" class="text-caption font-semibold text-neutrals-200">Sol</label>
            <select
              :id="idSol"
              class="h-11 w-full min-w-0 cursor-pointer rounded-sm border border-neutrals-50 bg-white px-2 focus-visible:border-neutrals-300 focus-visible:outline-none"
              :value="valeurRevetement(pieceChoisie.revetementSol, optionsSol)"
              @change="changerRevetement('revetementSol', $event)"
            >
              <option v-for="o in optionsSol" :key="o.valeur" :value="o.valeur">
                {{ o.label }}
              </option>
            </select>
          </div>
          <div v-if="optionsMurs.length" class="flex min-w-0 flex-col gap-1">
            <label :for="idMurs" class="text-caption font-semibold text-neutrals-200">Murs</label>
            <select
              :id="idMurs"
              class="h-11 w-full min-w-0 cursor-pointer rounded-sm border border-neutrals-50 bg-white px-2 focus-visible:border-neutrals-300 focus-visible:outline-none"
              :value="valeurRevetement(pieceChoisie.revetementMurs, optionsMurs)"
              @change="changerRevetement('revetementMurs', $event)"
            >
              <option v-for="o in optionsMurs" :key="o.valeur" :value="o.valeur">
                {{ o.label }}
              </option>
            </select>
          </div>
        </div>
        <p
          v-if="erreurFormulaire"
          class="flex items-center gap-2 text-caption font-semibold text-mauvais-500"
          role="alert"
        >
          <IconeLucide nom="circle-alert" :taille="16" class="shrink-0" />
          {{ erreurFormulaire }}
        </p>
        <p class="text-caption text-neutrals-200">
          {{ aire(pieceChoisie) }}, {{ objetsParPiece.get(pieceChoisie.key) ?? 0 }} objet{{
            (objetsParPiece.get(pieceChoisie.key) ?? 0) > 1 ? 's' : ''
          }}
        </p>
        <div class="flex gap-3">
          <button
            type="button"
            :class="[BOUTON, 'flex-1 border-neutrals-50 bg-white text-neutrals-300']"
            @click="emit('selectionner', null)"
          >
            Fermer
          </button>
          <button
            type="button"
            :class="[BOUTON, 'flex-1 border-neutrals-50 bg-white text-mauvais-500']"
            @click="supprimer"
          >
            <IconeLucide nom="trash-2" />
            Supprimer
          </button>
        </div>
      </div>

      <div v-else class="flex flex-col gap-1">
        <h3 class="px-2 font-semibold text-neutrals-300">Pièces</h3>
        <p v-if="plan.pieces.length === 0" class="px-2 text-neutrals-200">Aucune pièce</p>
        <ul v-else class="flex flex-col">
          <li v-for="piece in plan.pieces" :key="piece.key">
            <button
              type="button"
              class="flex min-h-11 w-full cursor-pointer items-center gap-3 rounded-sm px-2 py-2 text-left hover:bg-neutrals-50/40 focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-accent-300"
              @click="choisirPiece(piece.key)"
            >
              <span class="min-w-0 flex-1 truncate">{{ piece.label }}</span>
              <span class="shrink-0 text-caption text-neutrals-200">{{ dimensions(piece) }}</span>
            </button>
          </li>
        </ul>
      </div>
    </div>
  </section>
</template>
