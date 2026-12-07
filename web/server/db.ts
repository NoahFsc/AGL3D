/**
 * Base SQLite du serveur (`node:sqlite`, sans dépendance). Fichier `web/data/agl3d.db` par
 * défaut, ou `AGL3D_DB`. Le schéma est créé au démarrage s'il n'existe pas.
 */
import { mkdirSync } from 'node:fs'
import { dirname } from 'node:path'
import { DatabaseSync } from 'node:sqlite'
import { fileURLToPath } from 'node:url'

export const CHEMIN_BASE =
  process.env.AGL3D_DB ?? fileURLToPath(new URL('../data/agl3d.db', import.meta.url))

const SCHEMA = `
  CREATE TABLE IF NOT EXISTS logements (
    id TEXT PRIMARY KEY,
    dossier TEXT NOT NULL,          -- dossier complet (JSON), vérifié par le client
    cree_le TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
  );
  CREATE TABLE IF NOT EXISTS edls (
    logement_id TEXT PRIMARY KEY,   -- id d'un logement construit ou d'un dossier statique
    edls TEXT NOT NULL              -- états des lieux (JSON)
  );
`

/** Ouvre la base et crée son schéma. */
export function ouvrirBase(chemin = CHEMIN_BASE): DatabaseSync {
  if (chemin !== ':memory:') mkdirSync(dirname(chemin), { recursive: true })
  const db = new DatabaseSync(chemin)
  db.exec('PRAGMA journal_mode = WAL')
  db.exec(SCHEMA)
  return db
}

/** Vide toutes les tables. */
export function viderBase(db: DatabaseSync): void {
  db.exec('DELETE FROM logements; DELETE FROM edls;')
}
