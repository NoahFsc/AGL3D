import { onBeforeUnmount, onMounted, ref, watch, type Ref } from 'vue'

/**
 * Plein écran de `cadre`, avec l'API du navigateur quand elle existe ; sinon (Safari sur
 * iPhone) le cadre couvre simplement la fenêtre. Échap en sort dans les deux cas.
 */
export function usePleinEcran(cadre: Ref<HTMLElement | null>) {
  const pleinEcran = ref(false)

  async function basculerPleinEcran() {
    if (pleinEcran.value) {
      pleinEcran.value = false
      if (document.fullscreenElement) await document.exitFullscreen().catch(() => {})
      return
    }
    pleinEcran.value = true
    await cadre.value?.requestFullscreen?.().catch(() => {})
  }

  function suivreNavigateur() {
    if (!document.fullscreenElement) pleinEcran.value = false
  }

  function quitterAvecEchap(event: KeyboardEvent) {
    if (event.key === 'Escape' && pleinEcran.value && !document.fullscreenElement) {
      pleinEcran.value = false
    }
  }

  onMounted(() => {
    document.addEventListener('fullscreenchange', suivreNavigateur)
    window.addEventListener('keydown', quitterAvecEchap)
  })
  onBeforeUnmount(() => {
    document.removeEventListener('fullscreenchange', suivreNavigateur)
    window.removeEventListener('keydown', quitterAvecEchap)
  })

  watch(pleinEcran, (actif) => document.body.classList.toggle('overflow-hidden', actif))

  return { pleinEcran, basculerPleinEcran }
}
