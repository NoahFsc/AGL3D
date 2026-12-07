import { onBeforeUnmount, onMounted, ref, type Ref } from 'vue'
import type UnityViewer from '@/components/UnityViewer.vue'

/** Ce que les composables utilisent de la 3D. */
export type Vue3d = Pick<InstanceType<typeof UnityViewer>, 'send' | 'focus'>

/** Touches du pilotage qui feraient aussi défiler la page. */
const TOUCHES_DEFILEMENT = new Set(['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', ' '])

/** Pilotage du lapin au clavier, caméra derrière lui. */
export function usePilotageLapin(viewer: Ref<Vue3d | null>) {
  const lapinPilote = ref(false)

  /** Prend le contrôle du lapin, ou le rend en revenant à la vue d'ensemble. */
  function basculerLapin() {
    if (lapinPilote.value) {
      arreterPilotage()
      viewer.value?.send('focusRoom', { room: 'overview' })
      return
    }
    lapinPilote.value = true
    viewer.value?.send('controleLapin', { actif: true })
    // Le clavier va à Unity tant que le canvas a le focus.
    viewer.value?.focus()
  }

  /** Rend la main sur le lapin sans bouger la caméra. */
  function arreterPilotage() {
    if (!lapinPilote.value) return
    lapinPilote.value = false
    viewer.value?.send('controleLapin', { actif: false })
  }

  /** Pendant le pilotage, les flèches et Espace pilotent le lapin sans faire défiler la page. */
  function bloquerDefilement(event: KeyboardEvent) {
    if (!lapinPilote.value || !TOUCHES_DEFILEMENT.has(event.key)) return
    const cible = event.target as HTMLElement | null
    if (cible?.closest('input, textarea, select, [contenteditable="true"]')) return
    event.preventDefault()
  }

  onMounted(() => window.addEventListener('keydown', bloquerDefilement))
  onBeforeUnmount(() => window.removeEventListener('keydown', bloquerDefilement))

  return { lapinPilote, basculerLapin, arreterPilotage }
}
