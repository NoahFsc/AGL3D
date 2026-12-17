<script setup lang="ts">
/** Catalogue du constructeur, par catégorie : choisir un objet lance sa pose dans la 3D. */
import { computed } from 'vue'
import IconeLucide from '@/components/IconeLucide.vue'
import type { CatalogueItem } from '@/types/bridge'
import { GROUPES_CATALOGUE, iconeObjet } from '@/utils/catalogue'

const props = defineProps<{
  catalogue: CatalogueItem[]
  /** Type en cours de pose, pour le mettre en avant. */
  typeEnPose: string | null
  /** Faux tant qu'aucune pièce n'est tracée. */
  actif: boolean
}>()

const emit = defineEmits<{ choisir: [item: CatalogueItem] }>()

const groupes = computed(() =>
  GROUPES_CATALOGUE.map((g) => ({
    ...g,
    items: props.catalogue.filter((item) => item.categorie === g.categorie),
  })).filter((g) => g.items.length > 0),
)
</script>

<template>
  <section
    class="flex flex-col gap-4 rounded-lg border border-neutrals-50 bg-white p-4"
    aria-label="Catalogue d'objets"
  >
    <h2 class="text-h3 font-semibold">Catalogue</h2>
    <p v-if="catalogue.length === 0" class="text-neutrals-200">Catalogue indisponible</p>
    <p v-else-if="!actif" class="text-neutrals-200">Tracez d'abord une pièce.</p>

    <div v-for="groupe in groupes" :key="groupe.categorie" class="flex flex-col gap-1">
      <h3 class="px-2 font-semibold text-neutrals-300">{{ groupe.titre }}</h3>
      <ul class="flex flex-col">
        <li v-for="item in groupe.items" :key="item.id">
          <button
            type="button"
            class="flex min-h-11 w-full items-center gap-3 rounded-sm px-2 py-2 text-left focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-accent-300 disabled:cursor-not-allowed disabled:text-neutrals-100"
            :class="[
              typeEnPose === item.id ? 'bg-neutrals-50/60 font-semibold' : '',
              actif ? 'cursor-pointer hover:bg-neutrals-50/40' : '',
            ]"
            :aria-pressed="typeEnPose === item.id"
            :disabled="!actif"
            @click="emit('choisir', item)"
          >
            <IconeLucide
              :nom="iconeObjet(item.id)"
              class="shrink-0"
              :class="actif ? 'text-primary-300' : ''"
            />
            <span class="min-w-0 flex-1 truncate">{{ item.label }}</span>
          </button>
        </li>
      </ul>
    </div>
  </section>
</template>
