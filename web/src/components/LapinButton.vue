<script setup lang="ts">
/** Bouton qui donne ou rend la main sur le lapin ; le clavier va à Unity tant que la 3D a le focus. */
defineProps<{ actif: boolean }>()

const emit = defineEmits<{ basculer: [] }>()
</script>

<template>
  <div class="ml-auto flex flex-wrap items-center gap-3 max-md:ml-0 max-md:w-full">
    <button
      type="button"
      class="inline-flex h-9 cursor-pointer items-center justify-center rounded-sm border-2 border-primary-300 px-4 whitespace-nowrap shadow-raised focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300 max-md:h-12 max-md:flex-1 max-md:px-3"
      :class="actif ? 'bg-primary-300 text-white' : 'bg-white text-primary-300'"
      :aria-pressed="actif"
      @click="emit('basculer')"
    >
      {{ actif ? 'Rendre la main' : 'Contrôler le lapin' }}
    </button>
  </div>
</template>
