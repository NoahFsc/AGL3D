<script setup lang="ts">
/**
 * Fiche du mode Comparer, en lecture seule : l'élément à l'entrée et à la sortie, son
 * évolution et, pour un compteur, la consommation.
 */
import { computed } from 'vue'
import FicheFlottante from '@/components/FicheFlottante.vue'
import type { Edl, Element } from '@/types/edl'
import { comparerElement, type Evolution } from '@/utils/comparaison'
import { BADGES_ETAT, formaterDate, formaterNombre, formaterReleve } from '@/utils/etats'

const props = defineProps<{
  element: Element
  piece: string
  entree: Edl | null
  sortie: Edl | null
  x: number
}>()

const emit = defineEmits<{ fermer: [] }>()

const comparaison = computed(() => comparerElement(props.entree, props.sortie, props.element.key))

const EVOLUTIONS: Record<Evolution, { texte: string; classes: string }> = {
  degrade: { texte: 'Dégradé depuis l’entrée', classes: 'bg-mauvais-100 text-mauvais-500' },
  ameliore: { texte: 'En meilleur état qu’à l’entrée', classes: 'bg-bon-100 text-bon-500' },
  identique: { texte: 'Même état qu’à l’entrée', classes: 'bg-neutrals-50/40 text-neutrals-300' },
  incomplet: {
    texte: 'Pas noté à l’entrée et à la sortie : rien à comparer',
    classes: 'bg-neutrals-50/40 text-neutrals-300',
  },
}

const colonnes = computed(() => [
  { titre: 'Entrée', date: props.entree?.date, constat: comparaison.value.avant },
  { titre: 'Sortie', date: props.sortie?.date, constat: comparaison.value.apres },
])
</script>

<template>
  <FicheFlottante :titre="element.label" :piece="piece" :x="x" @fermer="emit('fermer')">
    <div class="flex flex-1 flex-col gap-4 overflow-y-auto px-5 pb-5">
      <p
        class="rounded-sm px-3 py-2 font-semibold"
        :class="EVOLUTIONS[comparaison.evolution].classes"
      >
        {{ EVOLUTIONS[comparaison.evolution].texte }}
      </p>

      <section v-for="colonne in colonnes" :key="colonne.titre" class="flex flex-col gap-2">
        <h3 class="flex items-baseline justify-between font-semibold">
          {{ colonne.titre }}
          <span class="text-caption font-normal text-neutrals-200">
            {{ colonne.date ? formaterDate(colonne.date) : '' }}
          </span>
        </h3>
        <template v-if="colonne.constat">
          <span
            class="self-start rounded-full px-2 py-0.5 text-caption font-semibold"
            :class="BADGES_ETAT[colonne.constat.etat].classes"
          >
            {{ BADGES_ETAT[colonne.constat.etat].label }}
          </span>
          <p v-if="colonne.constat.releve" class="text-neutrals-300">
            Index {{ formaterReleve(colonne.constat.releve) }}
          </p>
          <p v-if="colonne.constat.commentaire" class="whitespace-pre-line text-neutrals-300">
            {{ colonne.constat.commentaire }}
          </p>
          <p v-else class="text-caption text-neutrals-200">Pas de commentaire</p>
        </template>
        <p v-else class="text-neutrals-200">Pas noté</p>
      </section>

      <p
        v-if="comparaison.consommation !== null"
        class="rounded-sm px-3 py-2"
        :class="
          comparaison.consommation < 0 ? 'bg-mauvais-100 text-mauvais-500' : 'bg-neutrals-50/40'
        "
      >
        <template v-if="comparaison.consommation < 0">
          L'index de sortie est plus petit que celui de l'entrée.
        </template>
        <template v-else>
          Consommation&nbsp;:
          <strong class="font-semibold">
            {{ formaterNombre(comparaison.consommation) }}&nbsp;{{
              comparaison.apres?.releve?.unite
            }}
          </strong>
        </template>
      </p>
    </div>
  </FicheFlottante>
</template>
