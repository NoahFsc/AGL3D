import type { EdlRepository } from './EdlRepository'
import { JsonRepository } from './JsonRepository'

export type { EdlRepository } from './EdlRepository'

/** Implémentation utilisée par l'application. */
export const edlRepository: EdlRepository = new JsonRepository()
