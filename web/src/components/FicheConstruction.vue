<script setup lang="ts">
/** Fiche d'un objet posé, en construction : nom, catégorie, pivoter, déplacer, supprimer. */
import { computed, ref, useId, watch } from 'vue'
import FicheFlottante from '@/components/FicheFlottante.vue'
import IconeLucide from '@/components/IconeLucide.vue'
import { CATEGORIES, type CategorieElement, type PlanObjet } from '@/types/edl'
import { LIBELLES_CATEGORIE } from '@/utils/catalogue'

const props = defineProps<{
  objet: PlanObjet
  piece: string
  x: number
  /** Objet adossé à un mur : Unity choisit sa rotation, on ne le pivote pas. */
  mural: boolean
}>()

const emit = defineEmits<{
  renommer: [label: string]
  categorie: [categorie: CategorieElement]
  pivoter: []
  deplacer: []
  supprimer: []
  fermer: []
}>()

const idNom = useId()
const idCategorie = useId()
const nom = ref('')

watch(
  () => [props.objet.key, props.objet.label],
  () => (nom.value = props.objet.label),
  { immediate: true },
)

/** Compteur seulement pour un objet qui a une unité, sinon son index n'aurait pas d'unité. */
const categories = computed(() =>
  CATEGORIES.filter((c) => c !== 'compteur' || props.objet.unite || props.objet.categorie === c),
)

function renommer() {
  const label = nom.value.trim()
  if (!label) {
    nom.value = props.objet.label
    return
  }
  if (label !== props.objet.label) emit('renommer', label)
}

function changerCategorie(event: Event) {
  emit('categorie', (event.target as HTMLSelectElement).value as CategorieElement)
}

const BOUTON =
  'inline-flex h-11 w-full cursor-pointer items-center justify-center gap-2 rounded-sm border-2 px-4 font-semibold focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300'
</script>

<template>
  <FicheFlottante :titre="objet.label" :piece="piece" :x="x" @fermer="emit('fermer')">
    <div class="flex min-h-0 flex-1 flex-col gap-4 overflow-y-auto px-5 pb-5">
      <form class="flex flex-col gap-2" @submit.prevent="renommer">
        <label :for="idNom" class="font-semibold">Nom</label>
        <input
          :id="idNom"
          v-model="nom"
          maxlength="80"
          class="h-11 rounded-sm border border-neutrals-50 px-3 focus-visible:border-neutrals-300 focus-visible:outline-none"
          @change="renommer"
        />
      </form>

      <div class="flex flex-col gap-2">
        <label :for="idCategorie" class="font-semibold">Catégorie</label>
        <select
          :id="idCategorie"
          class="h-11 cursor-pointer rounded-sm border border-neutrals-50 bg-white px-3 focus-visible:border-neutrals-300 focus-visible:outline-none"
          :value="objet.categorie"
          @change="changerCategorie"
        >
          <option v-for="c in categories" :key="c" :value="c">{{ LIBELLES_CATEGORIE[c] }}</option>
        </select>
      </div>

      <div class="flex flex-col gap-3 pt-2">
        <button
          v-if="!mural"
          type="button"
          :class="[BOUTON, 'border-primary-300 bg-white text-primary-300']"
          @click="emit('pivoter')"
        >
          <IconeLucide nom="rotate-cw" />
          Pivoter
        </button>
        <button
          type="button"
          :class="[BOUTON, 'border-primary-300 bg-primary-300 text-white']"
          @click="emit('deplacer')"
        >
          <IconeLucide nom="move" />
          Déplacer
        </button>
        <button
          type="button"
          :class="[BOUTON, 'border-neutrals-50 bg-white text-mauvais-500']"
          @click="emit('supprimer')"
        >
          <IconeLucide nom="trash-2" />
          Supprimer
        </button>
      </div>
    </div>
  </FicheFlottante>
</template>
