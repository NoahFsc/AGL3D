/**
 * Serveur de persistance d'AGL3D : une petite API REST sur SQLite, sous `/api`.
 * Lancement : `npm run server` (Node lit le TypeScript directement). Port `AGL3D_API_PORT`,
 * 5174 par défaut ; Vite lui transmet `/api` en développement.
 *
 * Les dossiers sont vérifiés en détail par le client avant l'envoi ; le serveur contrôle
 * seulement la forme générale (ids en kebab-case, objets et tableaux JSON).
 */
import { createServer, type IncomingMessage, type ServerResponse } from 'node:http'
import { CHEMIN_BASE, ouvrirBase, viderBase } from './db.ts'

const PORT = Number(process.env.AGL3D_API_PORT ?? 5174)
const HOTE = process.env.AGL3D_API_HOST ?? '127.0.0.1'
/** Taille maximale d'un corps de requête. */
const CORPS_MAX = 5 * 1024 * 1024
const KEBAB = /^[a-z0-9]+(-[a-z0-9]+)*$/

const db = ouvrirBase()

const requetes = {
  listeLogements: db.prepare('SELECT dossier FROM logements ORDER BY cree_le, rowid'),
  lireLogement: db.prepare('SELECT dossier FROM logements WHERE id = ?'),
  creerLogement: db.prepare('INSERT INTO logements (id, dossier) VALUES (?, ?)'),
  ecrireLogement: db.prepare(
    'INSERT INTO logements (id, dossier) VALUES (?, ?) ' +
      'ON CONFLICT(id) DO UPDATE SET dossier = excluded.dossier',
  ),
  supprimerLogement: db.prepare('DELETE FROM logements WHERE id = ?'),
  lireEdls: db.prepare('SELECT edls FROM edls WHERE logement_id = ?'),
  ecrireEdls: db.prepare(
    'INSERT INTO edls (logement_id, edls) VALUES (?, ?) ' +
      'ON CONFLICT(logement_id) DO UPDATE SET edls = excluded.edls',
  ),
  supprimerEdls: db.prepare('DELETE FROM edls WHERE logement_id = ?'),
}

/** Erreur renvoyée au client avec son statut HTTP. */
class ErreurHttp extends Error {
  readonly statut: number

  constructor(statut: number, message: string) {
    super(message)
    this.statut = statut
  }
}

type Objet = Record<string, unknown>

function estObjet(v: unknown): v is Objet {
  return typeof v === 'object' && v !== null && !Array.isArray(v)
}

function verifierId(id: string): string {
  if (!KEBAB.test(id)) throw new ErreurHttp(400, `id "${id}" invalide (kebab-case attendu)`)
  return id
}

/** Forme générale d'un dossier de logement construit, dont l'id doit valoir `id`. */
function verifierDossier(corps: unknown, id?: string): Objet & { logement: Objet } {
  if (!estObjet(corps) || !estObjet(corps.logement)) {
    throw new ErreurHttp(400, 'dossier attendu : objet avec un champ logement')
  }
  const idDossier = corps.logement.id
  if (typeof idDossier !== 'string') throw new ErreurHttp(400, 'logement.id manquant')
  verifierId(idDossier)
  if (id !== undefined && idDossier !== id) {
    throw new ErreurHttp(400, `logement.id "${idDossier}" différent de l'URL "${id}"`)
  }
  const plan = corps.plan
  if (!estObjet(plan) || !Array.isArray(plan.pieces) || !Array.isArray(plan.objets)) {
    throw new ErreurHttp(400, 'plan attendu : { pieces: [], objets: [] }')
  }
  return corps as Objet & { logement: Objet }
}

function verifierEdls(corps: unknown): unknown[] {
  if (!Array.isArray(corps) || !corps.every(estObjet)) {
    throw new ErreurHttp(400, "tableau d'états des lieux attendu")
  }
  return corps
}

async function lireCorps(req: IncomingMessage): Promise<unknown> {
  const morceaux: Buffer[] = []
  let taille = 0
  for await (const morceau of req as AsyncIterable<Buffer>) {
    taille += morceau.length
    if (taille > CORPS_MAX) throw new ErreurHttp(413, 'corps trop volumineux')
    morceaux.push(morceau)
  }
  try {
    return JSON.parse(Buffer.concat(morceaux).toString('utf8'))
  } catch {
    throw new ErreurHttp(400, 'JSON invalide')
  }
}

function envoyer(res: ServerResponse, statut: number, corps?: unknown): void {
  if (corps === undefined) {
    res.writeHead(statut).end()
    return
  }
  res.writeHead(statut, { 'Content-Type': 'application/json; charset=utf-8' })
  res.end(JSON.stringify(corps))
}

/** Lit une colonne JSON enregistrée. */
function json(ligne: unknown, colonne: string): unknown {
  return JSON.parse(String((ligne as Record<string, unknown>)[colonne]))
}

async function router(req: IncomingMessage, res: ServerResponse): Promise<void> {
  const url = new URL(req.url ?? '/', 'http://localhost')
  const chemin = url.pathname.replace(/\/+$/, '')
  const methode = req.method ?? 'GET'
  const segments = chemin.split('/').filter(Boolean).map(decodeURIComponent)
  if (segments[0] !== 'api') throw new ErreurHttp(404, 'route inconnue')
  const [, ressource, id, ...reste] = segments
  if (reste.length > 0) throw new ErreurHttp(404, 'route inconnue')

  if (ressource === 'health' && !id && methode === 'GET') {
    return envoyer(res, 200, { ok: true })
  }

  if (ressource === 'reset' && !id && methode === 'POST') {
    viderBase(db)
    return envoyer(res, 204)
  }

  if (ressource === 'logements' && !id) {
    if (methode === 'GET') {
      const logements = requetes.listeLogements
        .all()
        .map((ligne) => (json(ligne, 'dossier') as { logement: unknown }).logement)
      return envoyer(res, 200, logements)
    }
    if (methode === 'POST') {
      const dossier = verifierDossier(await lireCorps(req))
      const idDossier = dossier.logement.id as string
      if (requetes.lireLogement.get(idDossier)) {
        throw new ErreurHttp(409, `le logement "${idDossier}" existe déjà`)
      }
      requetes.creerLogement.run(idDossier, JSON.stringify(dossier))
      // Un ancien logement du même id a pu laisser des constats.
      requetes.supprimerEdls.run(idDossier)
      return envoyer(res, 201, dossier)
    }
  }

  if (ressource === 'logements' && id) {
    verifierId(id)
    if (methode === 'GET') {
      const ligne = requetes.lireLogement.get(id)
      if (!ligne) throw new ErreurHttp(404, `logement "${id}" introuvable`)
      return envoyer(res, 200, json(ligne, 'dossier'))
    }
    if (methode === 'PUT') {
      const dossier = verifierDossier(await lireCorps(req), id)
      requetes.ecrireLogement.run(id, JSON.stringify(dossier))
      return envoyer(res, 200, dossier)
    }
    if (methode === 'DELETE') {
      requetes.supprimerLogement.run(id)
      requetes.supprimerEdls.run(id)
      return envoyer(res, 204)
    }
  }

  if (ressource === 'edls' && id) {
    verifierId(id)
    if (methode === 'GET') {
      const ligne = requetes.lireEdls.get(id)
      return envoyer(res, 200, ligne ? json(ligne, 'edls') : [])
    }
    if (methode === 'PUT') {
      const edls = verifierEdls(await lireCorps(req))
      requetes.ecrireEdls.run(id, JSON.stringify(edls))
      return envoyer(res, 200, edls)
    }
    if (methode === 'DELETE') {
      requetes.supprimerEdls.run(id)
      return envoyer(res, 204)
    }
  }

  throw new ErreurHttp(404, `${methode} ${chemin} : route inconnue`)
}

const serveur = createServer((req, res) => {
  router(req, res).catch((e: unknown) => {
    const statut = e instanceof ErreurHttp ? e.statut : 500
    if (statut === 500) console.error('[AGL3D] Erreur serveur', e)
    const message = e instanceof ErreurHttp ? e.message : 'erreur interne'
    if (!res.headersSent) envoyer(res, statut, { erreur: message })
    else res.end()
  })
})

serveur.on('error', (e: NodeJS.ErrnoException) => {
  if (e.code === 'EADDRINUSE') {
    console.error(
      `[AGL3D] Le port ${PORT} est déjà pris : un autre serveur AGL3D tourne sans doute déjà.\n` +
        `Arrêtez-le, ou choisissez un autre port : AGL3D_API_PORT=5175 npm run dev`,
    )
  } else {
    console.error("[AGL3D] Le serveur n'a pas pu démarrer", e)
  }
  process.exit(1)
})

serveur.listen(PORT, HOTE, () => {
  console.log(`[AGL3D] API sur http://${HOTE}:${PORT}/api, base ${CHEMIN_BASE}`)
})

function arreter() {
  serveur.close()
  db.close()
  process.exit(0)
}

process.on('SIGINT', arreter)
process.on('SIGTERM', arreter)
