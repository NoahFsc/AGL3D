# AGL3D, état des lieux en 3D

Projet du M2 MIAGE. L'application remplace la grille papier d'un état des lieux par une
maquette 3D d'appartement : on clique sur un élément, on note son état, et un repère
coloré apparaît dessus. On refait l'inspection à la sortie du locataire, puis le mode
Comparer fait passer au rouge ce qui s'est dégradé.

Le [cahier des charges](<docs/Cahier des charges.pdf>) décrit le comportement attendu, et le
[journal de bord](<docs/Journal de bord.pdf>) le travail de chaque séance.

## Fonctionnalités

- **Accueil** : la maquette tourne lentement. Entrée, Sortie et Comparer se choisissent
  au-dessus de la 3D ; Sortie et Comparer attendent que l'entrée soit faite.
- **Inspection** : le survol illumine un élément, le clic ouvre sa fiche (état Bon, Usage
  ou Mauvais, commentaire). Le repère prend la couleur de l'état : vert, orange, rouge.
- **Compteurs** : la fiche d'un compteur demande l'index et calcule la consommation à la
  sortie.
- **Comparaison** : les éléments dégradés passent progressivement au rouge, la liste des
  défauts amène la caméra sur chacun.
- **Navigation** : vue d'ensemble, salon, chambre, cuisine ; la caméra reste au-dessus des
  murs.
- **Le lapin** : il se promène dans l'appartement, et on peut le piloter au clavier.
- **Constructeur** : en plus du T2 de démo, on crée son propre logement. Les pièces se
  tracent sur un plan 2D, puis se déplacent et se redimensionnent ; un catalogue de
  18 objets (portes, fenêtres, compteurs, mobilier) se pose en 3D, et chaque pièce reçoit
  un sol et des murs au choix. Le logement construit s'inspecte comme la démo.
- **Logements** : un sélecteur passe de la démo à un logement construit, en crée ou en
  supprime un.
- **Plein écran** : la 3D et ses boutons passent en plein écran, Échap en sort.
- **Enregistrement** : les logements et les constats sont gardés par un petit serveur
  SQLite, ou dans le navigateur sans serveur. Un bouton charge un jeu de démo avec une
  entrée et une sortie.

| Action | Résultat |
| ------ | -------- |
| Clic droit maintenu et glisser | Tourner autour de l'appartement |
| Molette | Zoomer |
| Clic sur un élément ou son repère | Ouvrir sa fiche |
| Échap, ou clic dans le vide | Fermer la fiche |
| ZQSD ou flèches, Maj, Espace | Piloter le lapin : avancer, courir, sauter |
| ZQSD ou flèches, sans le lapin | Faire glisser la caméra au-dessus du plan |
| Glisser sur le plan 2D (Construire) | Tracer, déplacer ou redimensionner une pièce |
| Clic après un choix dans le catalogue | Poser l'objet ; R le tourne, Échap annule |

## Architecture

La 3D est un projet Unity 6 (URP) exporté en WebGL. Une application Vue 3 l'affiche, gère
les fiches et enregistre les constats auprès d'un petit serveur Node et SQLite. Les deux échangent des messages JSON décrits dans
le [contrat de messages](docs/contrat-messages.md).

```
unity/Assets/
├── Scripts/
│   ├── Bridge/        Échange de messages avec la page, clé des éléments
│   ├── Camera/        Orbite, vues des pièces, déplacement vers un élément
│   ├── Interaction/   Survol, clic, son de validation
│   ├── Markers/       Étiquettes colorées, passage au rouge des éléments dégradés
│   ├── Apartment/     Rotation de la maquette sur l'accueil
│   ├── Plan/          Constructeur : logement construit, catalogue, pose des objets
│   └── Rabbit/        Balade et pilotage du lapin
├── Editor/            Générateurs des pièces, des repères et de la scène, import des packs
├── Apartment/         Prefab de la maquette
├── Elements/          Prefabs des éléments à inspecter
├── Plan/              Catalogue du constructeur et matériaux des pièces construites
├── CameraRig/, Interaction/, Markers/, Rabbit/
├── Plugins/WebGL/     Envoi des messages vers la page
└── Scenes/Main.unity  Seule scène du build

web/src/
├── App.vue            Page d'état des lieux et du constructeur
├── components/        Fiches, listes, boutons posés sur la 3D, plan 2D, catalogue
├── composables/       Chargement du build Unity et file de messages
├── repositories/      Accès aux données (serveur, ou JSON du logement et navigateur)
├── types/             Modèle d'un état des lieux, contrat de messages
└── utils/             Comparaison entrée/sortie, géométrie du plan, formats

web/server/            Serveur de persistance (Node et SQLite)
```

Chaque objet cliquable porte un `InspectableElement` avec une clé stable, par exemple
`salon.mur-ouest`, que reprend le fichier
[`appart-demo.json`](web/public/data/appart-demo/appart-demo.json).

Le code Unity est en anglais. Les clés des éléments, les noms des objets de la scène et le
contrat de messages gardent le vocabulaire métier en français, comme l'application Vue.

Certains meubles viennent de deux packs gratuits de l'Asset Store dont la licence
interdit la publication :
[Low Poly Furniture Pack Free](https://assetstore.unity.com/packages/package/389770) et
[Furniture Mega Pack - Free](https://assetstore.unity.com/packages/package/330002). Une fois
ajoutés à son compte et téléchargés dans le Package Manager (Download, sans Import), le menu
**AGL3D > Importer les packs de l'Asset Store** n'en extrait que les fichiers utilisés par
le projet, environ 100 sur 1 600. Unity le propose aussi à l'ouverture s'ils manquent.

## Lancer en local

Le build WebGL (Unity 6000.6.4f1, profil Web) se fait dans `web/public/unity/`, puis :

```bash
cd web && npm install && npm run dev
```

`npm run dev` lance ensemble le serveur de persistance (Node et SQLite, base
`web/data/agl3d.db`, port 5174 ou `AGL3D_API_PORT`) et Vite, qui lui transmet `/api`.
`npm run server` lance le serveur seul, `npm run db:reset` vide la base. Sans serveur, la
page enregistre les données dans le navigateur.
