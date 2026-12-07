<script setup lang="ts">
/**
 * Cadre commun des fiches posées sur la 3D : titre, pièce, croix de fermeture. La fiche se
 * cale sur le bord opposé au point cliqué pour ne pas cacher l'élément. Échap la ferme.
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, useId, watch } from 'vue'
import IconeLucide from '@/components/IconeLucide.vue'

const props = defineProps<{
  titre: string
  piece: string
  /** Abscisse du point cliqué, de 0 à 1 dans le canvas. */
  x: number
}>()

const emit = defineEmits<{ fermer: [] }>()

const idTitre = useId()
const elTitre = ref<HTMLElement | null>(null)
const aGauche = computed(() => props.x > 0.55)

/** Le focus va au titre à l'ouverture et quand un autre élément est choisi. */
watch(
  () => props.titre,
  async () => {
    await nextTick()
    elTitre.value?.focus()
  },
  { immediate: true },
)

function fermerAvecEchap(event: KeyboardEvent) {
  if (event.key === 'Escape') emit('fermer')
}

onMounted(() => document.addEventListener('keydown', fermerAvecEchap))
onBeforeUnmount(() => document.removeEventListener('keydown', fermerAvecEchap))
</script>

<template>
  <aside
    class="absolute top-16 bottom-16 flex w-80 flex-col overflow-hidden rounded-md border border-neutrals-50 bg-white shadow-raised max-md:inset-x-3 max-md:top-auto max-md:bottom-3 max-md:max-h-[calc(100%-1.5rem)] max-md:w-auto"
    :class="aGauche ? 'left-4' : 'right-4'"
    role="dialog"
    :aria-labelledby="idTitre"
  >
    <header class="flex items-start gap-3 px-5 pt-5 pb-3">
      <div class="min-w-0 flex-1">
        <h2 :id="idTitre" ref="elTitre" tabindex="-1" class="text-h3 font-semibold outline-none">
          {{ titre }}
        </h2>
        <p class="text-neutrals-200">{{ piece }}</p>
      </div>
      <button
        type="button"
        class="-mt-1 -mr-2 inline-flex size-11 shrink-0 cursor-pointer items-center justify-center rounded-sm text-neutrals-300 hover:bg-neutrals-50/40 focus-visible:outline-2 focus-visible:outline-accent-300"
        aria-label="Fermer la fiche"
        title="Fermer (Échap)"
        @click="emit('fermer')"
      >
        <IconeLucide nom="x" />
      </button>
    </header>

    <slot />
  </aside>
</template>
