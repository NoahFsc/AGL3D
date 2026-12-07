<script setup lang="ts">
/** Éléments de l'état des lieux en cours, par pièce : notés ou à noter. */
import { computed } from 'vue'
import IconeLucide from '@/components/IconeLucide.vue'
import type { Constat, Element, ElementKey, Piece, TypeEdl } from '@/types/edl'
import { BADGES_ETAT, formaterReleve } from '@/utils/etats'

const props = defineProps<{
  type: TypeEdl
  pieces: Piece[]
  elements: Element[]
  constats: Constat[]
  /** Élément dont la fiche est ouverte. */
  selection: ElementKey | null
}>()

const emit = defineEmits<{ ouvrir: [key: ElementKey] }>()

const parElement = computed(() => new Map(props.constats.map((c) => [c.elementKey, c])))

const groupes = computed(() =>
  props.pieces
    .map((piece) => {
      const lignes = props.elements
        .filter((e) => e.pieceKey === piece.key)
        .map((element) => ({ element, constat: parElement.value.get(element.key) ?? null }))
      return { piece, lignes, notes: lignes.filter((l) => l.constat).length }
    })
    .filter((g) => g.lignes.length > 0),
)

const total = computed(() => props.elements.length)
const notes = computed(() => props.elements.filter((e) => parElement.value.has(e.key)).length)
const complet = computed(() => total.value > 0 && notes.value === total.value)
</script>

<template>
  <section
    class="flex flex-col gap-4 rounded-lg border border-neutrals-50 bg-white p-4"
    :aria-label="`Éléments de l'état des lieux de ${type === 'entree' ? 'entrée' : 'sortie'}`"
  >
    <header class="flex flex-col gap-2">
      <h2 class="text-h3 font-semibold">
        {{ type === 'entree' ? 'Entrée' : 'Sortie' }}&nbsp;: éléments
      </h2>
      <p v-if="complet" class="flex items-center gap-2 font-semibold text-bon-500">
        <IconeLucide nom="circle-check" />
        Tous les éléments sont notés
      </p>
      <p v-else class="text-neutrals-200">
        <strong class="font-semibold text-neutrals-400">{{ notes }} sur {{ total }}</strong>
        notés, {{ total - notes }} à noter
      </p>
      <div
        class="h-2 overflow-hidden rounded-full bg-neutrals-50"
        role="progressbar"
        :aria-valuenow="notes"
        aria-valuemin="0"
        :aria-valuemax="total"
        aria-label="Éléments notés"
      >
        <div
          class="h-full rounded-full transition-[width] duration-300"
          :class="complet ? 'bg-bon-300' : 'bg-primary-300'"
          :style="{ width: `${total ? (notes / total) * 100 : 0}%` }"
        />
      </div>
    </header>

    <div v-for="groupe in groupes" :key="groupe.piece.key" class="flex flex-col gap-1">
      <h3 class="flex items-baseline justify-between px-2 font-semibold text-neutrals-300">
        {{ groupe.piece.label }}
        <span class="text-caption font-normal text-neutrals-200">
          {{ groupe.notes }}/{{ groupe.lignes.length }}
        </span>
      </h3>
      <ul class="flex flex-col">
        <li v-for="{ element, constat } in groupe.lignes" :key="element.key">
          <button
            type="button"
            class="flex min-h-11 w-full cursor-pointer items-center gap-3 rounded-sm px-2 py-2 text-left hover:bg-neutrals-50/40 focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-accent-300"
            :class="selection === element.key ? 'bg-neutrals-50/60 font-semibold' : ''"
            :aria-current="selection === element.key ? 'true' : undefined"
            @click="emit('ouvrir', element.key)"
          >
            <IconeLucide
              :nom="constat ? 'circle-check' : 'circle-dashed'"
              class="shrink-0"
              :class="constat ? 'text-primary-300' : 'text-neutrals-200'"
            />
            <span class="min-w-0 flex-1">
              <span class="block truncate">{{ element.label }}</span>
              <span v-if="constat?.releve" class="block text-caption text-neutrals-200">
                Index {{ formaterReleve(constat.releve) }}
              </span>
            </span>
            <span
              v-if="constat"
              class="shrink-0 rounded-full px-2 py-0.5 text-caption font-semibold"
              :class="BADGES_ETAT[constat.etat].classes"
            >
              {{ BADGES_ETAT[constat.etat].label }}
            </span>
            <span v-else class="shrink-0 text-caption text-neutrals-200">À noter</span>
          </button>
        </li>
      </ul>
    </div>
  </section>
</template>
