# Constructeur d'appartement

Module qui permet de créer son propre logement : on trace les pièces sur un plan, on pose des
objets d'un catalogue dans la 3D, on les nomme, puis on fait l'état des lieux d'entrée, de
sortie et la comparaison exactement comme sur l'appartement de démo.

La démo reste telle quelle : son prefab `Appartement` est masqué quand un logement construit
est chargé, et réaffiché quand on revient à la démo.

## Partage des rôles

- **Vue** est la source de vérité. Elle garde le plan dans le dossier du logement, crée les
  clés et les libellés, enregistre tout dans le navigateur.
- **Unity** affiche le plan qu'on lui envoie (`loadPlan`) et gère la pose des objets en 3D
  (aperçu sous la souris, alignement, murs). Quand l'utilisateur pose un objet, Unity
  l'annonce (`placed`) et Vue met le plan à jour puis le renvoie.
- Les pièces se tracent dans un **plan 2D côté Vue** (grille SVG), pas dans la 3D.

## Plan

Unités en mètres, repère de la 3D : `x` vers l'est, `z` vers le nord, origine libre. Le nord
est en haut du plan 2D (y SVG = -z).

```ts
interface PlanPiece {
  key: PieceKey      // kebab-case, unique, jamais "overview", figée à la création
  label: string      // modifiable
  x: number          // coin sud-ouest de l'emprise
  z: number
  largeur: number    // le long de x, multiple de 0,5, minimum 1,5
  profondeur: number // le long de z, multiple de 0,5, minimum 1,5
  revetementSol: string  // id d'un revêtement de sol, vide = revêtement par défaut
  revetementMurs: string // id d'un revêtement de murs, vide = revêtement par défaut
}

interface PlanObjet {
  key: ElementKey    // "<pieceKey>.<suffixe>", unique
  type: string       // id du catalogue, ex. "lit"
  label: string      // modifiable, ex. "Lit double"
  categorie: CategorieElement // copiée du catalogue, modifiable
  unite?: string     // compteurs seulement, copiée du catalogue
  x: number          // position du point d'ancrage (voir plus bas)
  z: number
  rotation: number   // degrés autour de y : 0, 90, 180 ou 270
}

interface Plan {
  pieces: PlanPiece[]
  objets: PlanObjet[]
}
```

Les pièces ne se chevauchent pas (Vue refuse un tracé qui chevauche). Deux pièces peuvent se
toucher : chacune a ses propres murs, posés à l'intérieur de son emprise, ce qui donne une
cloison double.

### Éléments générés par pièce

Pour chaque pièce, Unity génère et Vue déclare ces deux éléments, avec ces clés exactes :

| Clé              | Libellé | Catégorie |
| ---------------- | ------- | --------- |
| `<piece>.sol`    | Sol     | sol       |
| `<piece>.murs`   | Murs    | mur       |

Les quatre murs d'une pièce forment **un seul élément** `<piece>.murs`, pour la lisibilité :
une seule étiquette, posée sur le mur nord ; un clic sur n'importe lequel des quatre murs
sélectionne l'élément, et la surbrillance comme le passage au rouge couvrent les quatre.

Mur nord = côté `z` max, est = côté `x` max. Murs de 0,08 m d'épaisseur et 1,2 m de haut
(même hauteur que la maquette de démo), à l'intérieur de l'emprise. Le sol couvre l'intérieur.

### Revêtements

Chaque pièce choisit un revêtement de sol et un revêtement de murs parmi ceux de la maquette de
démo. Unity les définit et les envoie dans `ready` (`revetements`), Vue les propose dans le
panneau de la pièce. Liste visée :

| id                 | Cible | Libellé              | Rendu |
| ------------------ | ----- | -------------------- | ----- |
| `uni`              | sol   | Sol uni              | matériau actuel `Plan_Sol` (défaut) |
| `parquet-chene`    | sol   | Parquet chêne        | lames du salon (`Parquet_Clair/Moyen/Fonce`) |
| `parquet-clair`    | sol   | Parquet clair        | lames de la chambre (`ParquetChambre_*`) |
| `carrelage`        | sol   | Carrelage            | damier de la cuisine (`CarrelageCuisine_*` et joint) |
| `blanc`            | murs  | Peinture blanche     | matériau actuel `Plan_Mur` (défaut) |
| `beige`            | murs  | Peinture beige       | teinte du salon (`Apartment/Materials/Mur.mat`) |
| `vert-sauge`       | murs  | Vert sauge           | peinture de la chambre (`MurChambre_Peinture`) |
| `bleu-gris`        | murs  | Bleu gris            | peinture de la cuisine (`MurCuisine_Peinture`) |

Le revêtement de murs ne s'applique qu'aux faces intérieures ; chapeaux et faces extérieures
gardent leur rendu. Lames et carreaux sont générés à l'exécution, à l'échelle de la démo et
découpés à la taille de la pièce. Un id inconnu ou vide donne le défaut.

### Ouvertures

Les portes et les fenêtres découpent le mur contre lequel elles sont posées, et aussi le mur
de la pièce voisine s'il est dos à dos (cloison double) : on voit à travers. Porte : ouverture
sur toute la hauteur du mur. Fenêtre : ouverture entre son allège et son haut (ou le haut du
mur s'il est plus bas), un morceau de mur reste dessous. La largeur de l'ouverture est celle
de l'objet. Unity recalcule les murs quand une porte ou une fenêtre est posée, déplacée ou
supprimée.

### Collisions

Un objet ne peut pas en chevaucher un autre : pendant la pose, l'aperçu passe au rouge et le
clic ne pose rien si son emprise (boîte englobante légèrement réduite, pour que deux objets
puissent se toucher) recoupe celle d'un objet déjà posé. Cela vaut aussi le long des murs :
une fenêtre ne peut pas recouvrir un compteur. L'objet déplacé ne compte pas contre lui-même.

### Objets

- **Point d'ancrage** : pour un objet libre, le centre de son emprise au sol. Pour un objet
  mural (porte, fenêtre, compteurs, placard…), le point du mur intérieur contre lequel il est
  adossé ; Unity choisit la rotation qui met son dos contre ce mur (nord 180°, est -90° soit
  270°, sud 0°, ouest 90°).
- **Pièce d'un objet** : celle dont l'intérieur contient le point d'ancrage. Unity la renvoie
  dans `placed`. Si un objet déplacé change de pièce, Vue change le préfixe de sa clé.
- **Clé d'un nouvel objet** : `<piece>.<type>`, puis `<piece>.<type>-2`, `-3`… si elle existe.
- **Libellé d'un nouvel objet** : celui du catalogue, suivi de « 2 », « 3 »… s'il existe déjà
  dans la pièce.

## Catalogue

Défini côté Unity (ScriptableObject `PlanCatalog`, prefabs de `Assets/Elements`) et envoyé à
Vue dans `ready`. Ids en kebab-case. Liste visée (Unity peut en retirer un dont le prefab ne
convient pas, par exemple taillé pour une pièce précise) :

| id                     | Libellé                | Catégorie  | Mural | Unité |
| ---------------------- | ---------------------- | ---------- | ----- | ----- |
| porte                  | Porte                  | ouvrant    | oui   |       |
| fenetre                | Fenêtre                | ouvrant    | oui   |       |
| compteur-eau           | Compteur d'eau         | compteur   | oui   | m³    |
| compteur-electricite   | Compteur d'électricité | compteur   | oui   | kWh   |
| placard                | Placard                | rangement  | oui   |       |
| evier                  | Évier                  | equipement | oui   |       |
| plan-de-travail        | Plan de travail        | equipement | oui   |       |
| refrigerateur          | Réfrigérateur          | equipement | oui   |       |
| lit                    | Lit                    | mobilier   | non   |       |
| chevet                 | Table de chevet        | mobilier   | non   |       |
| bureau                 | Bureau                 | mobilier   | non   |       |
| canape                 | Canapé                 | mobilier   | non   |       |
| fauteuil               | Fauteuil               | mobilier   | non   |       |
| table-basse            | Table basse            | mobilier   | non   |       |
| television             | Meuble télé            | mobilier   | non   |       |
| table                  | Table et chaises       | mobilier   | non   |       |
| lampadaire             | Lampadaire             | mobilier   | non   |       |
| plante                 | Plante                 | mobilier   | non   |       |

La catégorie `mobilier` s'ajoute à `CategorieElement`. Les repères bleus des compteurs se
reconnaissent désormais à la catégorie `compteur` (via le type de l'objet), plus seulement aux
clés de la démo.

## Messages ajoutés au contrat

Mêmes règles que `docs/contrat-messages.md` (JsonUtility : contenu toujours objet, camelCase).

### Vue vers Unity

| Type          | Contenu                                                  | Effet |
| ------------- | -------------------------------------------------------- | ----- |
| `loadPlan`    | `{ demo: boolean, pieces: PlanPiece[], objets: PlanObjet[] }` | `demo: true` : affiche l'appartement de démo et ignore le reste. Sinon masque la démo et construit (ou met à jour) le plan. Unity répond `planLoaded`. |
| `startPlacing`| `{ type: string, key: string }`                          | Aperçu de l'objet `type` sous la souris. `key` vide : nouvel objet ; sinon déplacement de l'objet existant (masqué pendant le déplacement). |
| `stopPlacing` | `{}`                                                     | Annule la pose en cours, sans réponse. |

`init` accepte un nouveau mode `construction` : pas de rotation d'accueil, la caméra reste
libre, clics sur les objets comme d'habitude (`pointSelected`). Vue envoie `setPoints` vide en
construction.

### Unity vers Vue

| Type               | Contenu | Quand |
| ------------------ | ------- | ----- |
| `ready`            | `{ keys: string[], catalogue: CatalogueItem[], revetements: Revetement[] }` | Au démarrage (les champs `catalogue` et `revetements` s'ajoutent). |
| `planLoaded`       | `{ keys: string[] }` | Après chaque `loadPlan` : clés des éléments présents. Vue renvoie alors `setPoints`. |
| `placed`           | `{ key: string, type: string, room: string, x: number, z: number, rotation: number }` | Clic gauche pendant la pose, dans une pièce. `key` = celle de `startPlacing` (vide pour un nouvel objet). La pose s'arrête. |
| `placingCancelled` | `{}` | Échap pendant la pose. |

```ts
interface CatalogueItem {
  id: string
  label: string
  categorie: CategorieElement
  unite: string   // vide sauf compteurs
  mural: boolean
}

interface Revetement {
  id: string
  label: string
  cible: 'sol' | 'murs'
}
```

Pendant la pose : la touche R tourne l'objet libre d'un quart de tour, la molette zoome, le
clic droit tourne la caméra, un clic hors des pièces ne pose rien. L'aperçu est vert dans une
pièce, rouge ailleurs. Le survol et la sélection des éléments sont coupés pendant la pose.

## Données et stockage (Vue)

- `Dossier` passe en `schemaVersion: 3` avec un champ optionnel `plan`. Un dossier sans `plan`
  est la maquette de démo. Le fichier `appart-demo.json` reste valide (2 ou 3 acceptés).
- `pieces` et `elements` sont recalculés depuis le plan à chaque enregistrement, et le
  dossier est vérifié avant d'être écrit, pour que le reste de l'application ne change pas.
- Supprimer un objet ne supprime pas ses constats : ils sont simplement ignorés.

## Persistance

Les données vont d'abord au **serveur** (`web/server`, Node et SQLite intégré `node:sqlite`,
base `web/data/agl3d.db`, non versionnée). Au chargement, la page interroge
`GET /api/health` ; si le serveur ne répond pas, elle se rabat sur le **navigateur**
(`localStorage`) et l'en-tête affiche « Hors connexion · enregistré sur cet appareil ».
Le dossier de démo reste dans tous les cas le fichier statique `appart-demo.json`.

| Données             | Serveur (table)               | Navigateur (clé)                              |
| ------------------- | ----------------------------- | --------------------------------------------- |
| Logements construits | `logements(id, dossier JSON)` | `agl3d:logements` (ids) et `agl3d:dossier:<id>` |
| Constats            | `edls(logement_id, edls JSON)` | `agl3d:edls:<id>`                            |

API sous `/api` : `GET /health`, `GET|POST /logements`, `GET|PUT|DELETE /logements/<id>`,
`GET|PUT|DELETE /edls/<id>` (démo comprise) et `POST /reset`, qui vide tout. Le serveur
contrôle la forme générale (ids en kebab-case, objets JSON) ; la vérification détaillée est
faite par la page avant l'envoi. Le bouton « Réinitialiser les données » appelle `resetAll`
sur le stockage actif. Le dernier logement ouvert reste mémorisé dans le navigateur
(`agl3d:logement-courant`).

## Parcours

1. Un sélecteur de logement en haut de la page : la démo, les logements construits, et
   « Nouveau logement » (libellé, adresse).
2. Un logement construit propose le mode **Construire** en plus d'Entrée, Sortie, Comparer.
   Un logement neuf s'ouvre directement en construction.
3. En construction : le plan 2D des pièces sous la 3D (tracer, sélectionner, renommer,
   redimensionner, supprimer), le catalogue à droite. Choisir un objet lance la pose dans la
   3D. Cliquer un objet posé ouvre sa fiche de construction : nom, catégorie, pivoter,
   déplacer, supprimer. La touche R pivote l'objet sélectionné d'un quart de tour (objets
   libres seulement), sauf quand le focus est dans un champ.
   Sur le plan 2D, une pièce sélectionnée se déplace en la glissant (ses objets suivent) et se
   redimensionne avec des poignées sur ses bords et ses coins. Au redimensionnement, les objets
   muraux suivent leur mur (d'après leur rotation) et les objets libres restent en place ;
   l'aperçu passe au rouge si la nouvelle emprise chevauche une autre pièce, fait moins de
   1,5 m ou si un objet dépasserait de l'intérieur de la pièce, et rien n'est appliqué. Pour
   ce contrôle, chaque article du catalogue envoyé dans `ready` porte son emprise sans
   rotation : `xMin`, `xMax`, `zMin`, `zMax`, relatives au point d'ancrage.
4. Ensuite Entrée, Sortie et Comparer fonctionnent comme sur la démo. Pas de lapin ni de jeu
   de démo sur un logement construit.
