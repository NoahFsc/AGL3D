<script setup lang="ts">
/**
 * Fiche d'un élément : choix de l'état, commentaire et validation. Le slot accueille des
 * champs propres à un type d'élément, comme l'index dans `MeterCard`.
 */
import { computed, ref, watch } from 'vue'
import FicheFlottante from '@/components/FicheFlottante.vue'
import type { Element, Etat, Releve } from '@/types/edl'

export interface SaisieConstat {
  etat: Etat
  commentaire: string
  /** Index relevé, uniquement pour un compteur. */
  releve?: Releve
}

const props = withDefaults(
  defineProps<{
    element: Element
    piece: string
    /** Constat déjà enregistré, pour préremplir la fiche. */
    constat?: SaisieConstat | null
    x: number
    /** Faux tant que les champs du slot ne sont pas remplis ; `raison` l'explique. */
    pret?: boolean
    raison?: string
    /** Exemple de commentaire affiché dans le champ vide. */
    exemple?: string
  }>(),
  { pret: true, constat: null, raison: undefined, exemple: undefined },
)

const emit = defineEmits<{
  valider: [saisie: SaisieConstat]
  fermer: []
}>()

const OPTIONS: { etat: Etat; label: string; aide: string; classes: string; pastille: string }[] = [
  {
    etat: 'bon',
    label: 'Bon',
    aide: 'Propre, sans défaut visible',
    classes: 'has-checked:border-bon-300 has-checked:bg-bon-100 has-checked:text-bon-500',
    pastille: 'bg-bon-300',
  },
  {
    etat: 'usage',
    label: 'Usage',
    aide: 'Usure normale, petites traces',
    classes: 'has-checked:border-usage-300 has-checked:bg-usage-100 has-checked:text-usage-500',
    pastille: 'bg-usage-300',
  },
  {
    etat: 'mauvais',
    label: 'Mauvais',
    aide: 'Dégradé, à réparer ou remplacer',
    classes:
      'has-checked:border-mauvais-300 has-checked:bg-mauvais-100 has-checked:text-mauvais-500',
    pastille: 'bg-mauvais-300',
  },
]

const etat = ref<Etat | null>(null)
const commentaire = ref('')

watch(
  () => props.element.key,
  () => {
    etat.value = props.constat?.etat ?? null
    commentaire.value = props.constat?.commentaire ?? ''
  },
  { immediate: true },
)

/** Pourquoi Valider est grisé, ou chaîne vide si on peut valider. */
const blocage = computed(() => {
  if (!etat.value) return "Choisissez d'abord un état"
  if (!props.pret) return props.raison ?? 'Complétez la fiche'
  return ''
})

function valider() {
  if (!etat.value || blocage.value) return
  emit('valider', { etat: etat.value, commentaire: commentaire.value.trim() })
}
</script>

<template>
  <FicheFlottante :titre="element.label" :piece="piece" :x="x" @fermer="emit('fermer')">
    <form class="flex min-h-0 flex-1 flex-col" @submit.prevent="valider">
      <div class="flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto px-5 pb-3">
        <fieldset class="flex flex-col gap-2">
          <legend class="mb-2 font-semibold">État</legend>
          <label
            v-for="option in OPTIONS"
            :key="option.etat"
            class="flex cursor-pointer items-center gap-3 rounded-sm border-2 border-neutrals-50 px-3 py-2 has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-accent-300"
            :class="option.classes"
          >
            <input v-model="etat" type="radio" name="etat" :value="option.etat" class="sr-only" />
            <span
              class="size-4 shrink-0 rounded-full"
              :class="option.pastille"
              aria-hidden="true"
            />
            <span class="flex flex-col">
              <span class="font-semibold">{{ option.label }}</span>
              <span class="text-caption">{{ option.aide }}</span>
            </span>
          </label>
        </fieldset>

        <slot />

        <label class="flex flex-col gap-2">
          <span class="font-semibold">Commentaire</span>
          <textarea
            v-model="commentaire"
            rows="2"
            maxlength="500"
            class="resize-none rounded-sm border border-neutrals-50 px-3 py-2 placeholder:text-neutrals-100 focus-visible:border-neutrals-300 focus-visible:outline-none"
            :placeholder="exemple ?? 'Ex. : rayure de 10 cm sous la fenêtre'"
          />
        </label>
      </div>

      <div class="shrink-0 px-5 pt-2 pb-5">
        <button
          type="submit"
          class="inline-flex h-11 w-full items-center justify-center rounded-sm border-2 px-4 font-semibold focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300"
          :class="
            blocage
              ? 'cursor-not-allowed border-neutrals-50 bg-white text-neutrals-100'
              : 'cursor-pointer border-primary-300 bg-primary-300 text-white'
          "
          :disabled="!!blocage"
          :title="blocage"
        >
          Valider
        </button>
      </div>
    </form>
  </FicheFlottante>
</template>
