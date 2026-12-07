<script setup lang="ts">
/** Choix du logement : la démo ou un logement construit, création et suppression. */
import { computed, nextTick, ref, useId } from 'vue'
import IconeLucide from '@/components/IconeLucide.vue'

export interface ChoixLogement {
  id: string
  libelle: string
  /** Vrai pour un logement construit dans le navigateur. */
  construit: boolean
}

const props = defineProps<{
  logements: ChoixLogement[]
  courant: string
}>()

const emit = defineEmits<{
  choisir: [id: string]
  creer: [saisie: { libelle: string; adresse: string }]
  supprimer: [id: string]
}>()

const idSelect = useId()
const formulaireOuvert = ref(false)
const libelle = ref('')
const adresse = ref('')
const champLibelle = ref<HTMLInputElement | null>(null)
const complet = computed(() => libelle.value.trim() !== '' && adresse.value.trim() !== '')

const BOUTON =
  'inline-flex h-11 cursor-pointer items-center justify-center gap-2 rounded-sm border-2 px-4 font-semibold whitespace-nowrap focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-300'

function courantConstruit(): boolean {
  return props.logements.find((l) => l.id === props.courant)?.construit ?? false
}

async function ouvrirFormulaire() {
  formulaireOuvert.value = true
  libelle.value = ''
  adresse.value = ''
  await nextTick()
  champLibelle.value?.focus()
}

function creer() {
  const saisie = { libelle: libelle.value.trim(), adresse: adresse.value.trim() }
  if (!saisie.libelle || !saisie.adresse) return
  emit('creer', saisie)
  formulaireOuvert.value = false
}

function supprimer() {
  const logement = props.logements.find((l) => l.id === props.courant)
  if (!logement?.construit) return
  if (!window.confirm(`Supprimer « ${logement.libelle} » et ses états des lieux ?`)) return
  emit('supprimer', logement.id)
}

function choisir(event: Event) {
  emit('choisir', (event.target as HTMLSelectElement).value)
}
</script>

<template>
  <div class="flex flex-col gap-3">
    <div class="flex flex-wrap items-end gap-3">
      <div class="flex min-w-0 flex-col gap-1 max-md:w-full">
        <label :for="idSelect" class="text-caption font-semibold text-neutrals-200">Logement</label>
        <select
          :id="idSelect"
          class="h-11 min-w-64 cursor-pointer rounded-sm border border-neutrals-50 bg-white px-3 focus-visible:border-neutrals-300 focus-visible:outline-none max-md:min-w-0"
          :value="courant"
          @change="choisir"
        >
          <option v-for="logement in logements" :key="logement.id" :value="logement.id">
            {{ logement.libelle }}
          </option>
        </select>
      </div>
      <button
        type="button"
        :class="[BOUTON, 'border-primary-300 bg-white text-primary-300 max-md:flex-1']"
        :aria-expanded="formulaireOuvert"
        @click="formulaireOuvert ? (formulaireOuvert = false) : ouvrirFormulaire()"
      >
        <IconeLucide nom="plus" />
        Nouveau logement
      </button>
      <button
        v-if="courantConstruit()"
        type="button"
        :class="[BOUTON, 'border-neutrals-50 bg-white text-mauvais-500 max-md:flex-1']"
        @click="supprimer"
      >
        <IconeLucide nom="trash-2" />
        Supprimer
      </button>
    </div>

    <form
      v-if="formulaireOuvert"
      class="flex flex-wrap items-end gap-3 rounded-md border border-neutrals-50 bg-white p-4"
      aria-label="Nouveau logement"
      @submit.prevent="creer"
    >
      <label class="flex min-w-0 flex-1 basis-56 flex-col gap-1">
        <span class="text-caption font-semibold text-neutrals-200">Libellé</span>
        <input
          ref="champLibelle"
          v-model="libelle"
          required
          maxlength="80"
          class="h-11 rounded-sm border border-neutrals-50 px-3 placeholder:text-neutrals-100 focus-visible:border-neutrals-300 focus-visible:outline-none"
          placeholder="Ex. : Studio Bastille"
        />
      </label>
      <label class="flex min-w-0 flex-1 basis-72 flex-col gap-1">
        <span class="text-caption font-semibold text-neutrals-200">Adresse</span>
        <input
          v-model="adresse"
          required
          maxlength="160"
          class="h-11 rounded-sm border border-neutrals-50 px-3 placeholder:text-neutrals-100 focus-visible:border-neutrals-300 focus-visible:outline-none"
          placeholder="Ex. : 3 rue de la Roquette, 75011 Paris"
        />
      </label>
      <div class="flex gap-3 max-md:w-full">
        <button
          type="button"
          :class="[BOUTON, 'border-neutrals-50 bg-white text-neutrals-300 max-md:flex-1']"
          @click="formulaireOuvert = false"
        >
          Annuler
        </button>
        <button
          type="submit"
          :class="[
            BOUTON,
            complet
              ? 'border-primary-300 bg-primary-300 text-white'
              : 'cursor-not-allowed! border-neutrals-50 bg-white text-neutrals-100',
            'max-md:flex-1',
          ]"
          :disabled="!complet"
        >
          Créer
        </button>
      </div>
    </form>
  </div>
</template>
