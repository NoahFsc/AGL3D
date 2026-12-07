/** `npm run db:reset` : vide toutes les tables de la base. */
import { CHEMIN_BASE, ouvrirBase, viderBase } from './db.ts'

const db = ouvrirBase()
viderBase(db)
db.close()
console.log(`[AGL3D] Base vidée : ${CHEMIN_BASE}`)
