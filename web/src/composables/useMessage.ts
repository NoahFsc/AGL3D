import { onBeforeUnmount, ref } from 'vue'

/** Message de confirmation en bas de l'écran, effacé au bout de quelques secondes. */
export function useMessage(duree = 4000) {
  const message = ref<{ texte: string; erreur: boolean } | null>(null)
  let minuterie: ReturnType<typeof setTimeout> | undefined

  function afficherMessage(texte: string, erreur = false) {
    message.value = { texte, erreur }
    clearTimeout(minuterie)
    minuterie = setTimeout(() => (message.value = null), duree)
  }

  onBeforeUnmount(() => clearTimeout(minuterie))

  return { message, afficherMessage }
}
