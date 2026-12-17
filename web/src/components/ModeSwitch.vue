<script setup lang="ts">
/**
 * Boutons Entrée, Sortie et Comparer posés sur la 3D, et message d'aide après un clic sur
 * Entrée ou Sortie. Sortie et Comparer attendent que l'entrée soit faite. Un logement
 * construit ajoute Construire ; sans pièce, seul Construire est actif.
 */
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import IconeLucide from '@/components/IconeLucide.vue'
import type { ModeAffichage } from '@/types/bridge'

export type ModeChoisi = Exclude<ModeAffichage, 'accueil'>

const props = defineProps<{
  mode: ModeAffichage
  entreeFaite: boolean
  /** Une fiche ouverte masque le message d'aide. */
  ficheOuverte: boolean
  /** Logement construit : ajoute le mode Construire. */
  construction?: boolean
  /** Logement sans élément : seul Construire est actif. */
  vide?: boolean
}>()

const emit = defineEmits<{ choisir: [mode: ModeChoisi] }>()

interface Bouton {
  mode: ModeChoisi
  label: string
  apresEntree: boolean
}

const BOUTONS: Bouton[] = [
  { mode: 'entree', label: 'Entrée', apresEntree: false },
  { mode: 'sortie', label: 'Sortie', apresEntree: true },
  { mode: 'comparer', label: 'Comparer', apresEntree: true },
]

const CONSTRUIRE: Bouton = { mode: 'construction', label: 'Construire', apresEntree: false }

const boutons = computed(() => (props.construction ? [CONSTRUIRE, ...BOUTONS] : BOUTONS))

const DUREE_AIDE = 6000

const aideVisible = ref(false)
let minuterie: ReturnType<typeof setTimeout> | undefined

function desactive(bouton: Bouton): boolean {
  if (bouton.mode === 'construction') return false
  if (props.vide) return true
  return bouton.apresEntree && !props.entreeFaite
}

function raison(bouton: Bouton): string {
  if (!desactive(bouton)) return ''
  return props.vide ? "Tracez d'abord une pièce" : "Faites d'abord l'état des lieux d'entrée"
}

/** Seul le mode en cours est rempli : sur l'accueil, aucun bouton ne l'est. */
function classeBouton(bouton: Bouton): string {
  if (desactive(bouton)) return 'cursor-not-allowed border-neutrals-50 bg-white text-neutrals-100'
  return props.mode === bouton.mode
    ? 'cursor-pointer border-primary-300 bg-primary-300 text-white'
    : 'cursor-pointer border-primary-300 bg-white text-primary-300'
}

function masquerAide() {
  clearTimeout(minuterie)
  aideVisible.value = false
}

function choisir(mode: ModeChoisi) {
  emit('choisir', mode)
  masquerAide()
  if (mode === 'comparer' || mode === 'construction') return
  aideVisible.value = true
  minuterie = setTimeout(masquerAide, DUREE_AIDE)
}

watch(
  () =>
    props.mode === 'comparer' ||
    props.mode === 'accueil' ||
    props.mode === 'construction' ||
    props.ficheOuverte,
  (masquer) => {
    if (masquer) masquerAide()
  },
)

onBeforeUnmount(() => clearTimeout(minuterie))
</script>

<template>
  <div class="pointer-events-none absolute inset-0 p-4 pr-16 max-md:p-3 max-md:pr-18">
    <nav
      class="pointer-events-auto flex flex-wrap gap-3 max-md:gap-2"
      aria-label="Choix de l'état des lieux"
    >
      <button
        v-for="bouton in boutons"
        :key="bouton.mode"
        type="button"
        class="inline-flex h-9 items-center justify-center rounded-sm border-2 px-4 whitespace-nowrap shadow-raised focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300 max-md:h-12 max-md:flex-1 max-md:px-3"
        :class="classeBouton(bouton)"
        :aria-pressed="mode === bouton.mode"
        :disabled="desactive(bouton)"
        :title="raison(bouton)"
        @click="choisir(bouton.mode)"
      >
        {{ bouton.label }}
      </button>
    </nav>
  </div>
  <div
    class="pointer-events-none absolute inset-x-0 top-16 flex justify-center px-4 max-md:top-20"
    aria-live="polite"
  >
    <Transition
      enter-active-class="transition duration-200 ease-out"
      enter-from-class="-translate-y-1 opacity-0"
      leave-active-class="transition duration-300 ease-in"
      leave-to-class="opacity-0"
    >
      <p
        v-if="aideVisible"
        class="flex items-center gap-2 rounded-md bg-neutrals-400 px-4 py-3 text-white shadow-raised"
      >
        <IconeLucide nom="mouse-pointer-click" class="shrink-0" />
        Survolez un élément, cliquez pour le noter.
      </p>
    </Transition>
  </div>
</template>
