# Contrat de messages entre Vue et Unity

La page Vue et le build Unity WebGL échangent des messages JSON. Ce document les décrit ;
le code qui les implémente se trouve dans ces fichiers :

| Côté  | Fichier                                                                     |
| ----- | --------------------------------------------------------------------------- |
| Vue   | `web/src/types/bridge.ts` et `web/src/composables/useUnity.ts`              |
| Unity | `unity/Assets/Scripts/Bridge/BridgeMessages.cs` et `WebBridge.cs`           |
| JS    | `unity/Assets/Plugins/WebGL/AGL3DBridge.jslib`                              |

## Format d'un message

Chaque message est un objet JSON avec un type et un contenu :

```json
{ "type": "<nom>", "payload": { ... } }
```

## Envoi d'un message

Pour envoyer un message à Unity, Vue appelle
`unityInstance.SendMessage('WebBridge', 'Receive', json)`. Côté Unity, la méthode
`WebBridge.Receive(string json)` reçoit tous les messages. Elle lit le type, convertit
le contenu, puis déclenche l'événement C# correspondant, par exemple `InitReceived` ou
`SetPointsReceived`. Les autres scripts Unity s'abonnent à ces événements. Le GameObject
qui porte `WebBridge` doit s'appeler exactement `WebBridge`.

Pour envoyer un message à Vue, un script Unity appelle `WebBridge.Emit(type, payload)`.
Cette méthode appelle la fonction JavaScript `AGL3D_Emit` du fichier `.jslib`, qui
déclenche un événement DOM `agl3d` sur le canvas Unity. `useUnity` écoute cet
événement. Dans l'Éditeur Unity, `Emit` écrit seulement le message dans la Console.

## Limites de JsonUtility

Unity lit le JSON avec JsonUtility, qui impose trois règles :

- Le contenu d'un message est toujours un objet, jamais un tableau. C'est pour ça que
  `setPoints` envoie `{ "points": [...] }`.
- Une chaîne absente ou `null` arrive vide côté Unity. Les nombres et les booléens ne
  peuvent pas être `null`.
- Les noms de champs sont en camelCase et identiques des deux côtés.

## Conventions

Une clé d'élément a la forme `<piece>.<element>` en kebab-case, par exemple
`salon.mur-ouest`. Unity la stocke dans `InspectableElement.key`, et le JSON de l'état
des lieux dans `Element.key`. On ne renomme jamais une clé sans mettre à jour les deux.

Une clé de pièce vaut `salon`, `chambre` ou `cuisine`. La valeur `overview` désigne la
vue d'ensemble de l'appartement.

L'état d'un élément vaut `bon`, `usage` ou `mauvais`. Unity colore le repère en vert,
orange ou rouge. Dans `setPoints`, un état vide signale un élément pas encore noté : son
repère est gris. Les repères des compteurs restent bleus quel que soit leur état. Le
survol d'un élément utilise une autre couleur, pour ne pas le confondre avec un état.

Le mode vaut `accueil`, `entree`, `sortie`, `comparer` ou `construction`. En mode
`accueil`, la caméra montre tout l'appartement et la maquette tourne lentement. En mode
`construction` (logement construit), rien ne tourne et la caméra reste libre.

Les coordonnées écran vont de 0 à 1 dans le canvas, avec l'origine en haut à gauche.
Elles ne dépendent pas de la densité de pixels de l'écran. Pour placer une carte à
côté du point cliqué, Vue les multiplie par la largeur et la hauteur du canvas.

## Démarrage

1. Vue charge le build avec `createUnityInstance`.
2. Unity démarre. Chaque `InspectableElement` s'enregistre.
3. Une image après le démarrage, quand tous les scripts Unity se sont abonnés aux
   événements de `WebBridge`, `WebBridge` envoie `ready` avec la liste des clés.
4. Vue envoie `init` avec le mode `accueil`. Quand l'utilisateur choisit un mode, Vue
   renvoie `init` avec ce mode, puis `setPoints` avec les éléments déjà notés.
5. L'utilisateur interagit. Les deux côtés échangent des messages.
6. Quand le composant Vue disparaît, Vue appelle `Quit()` pour arrêter Unity.

Vue n'envoie rien avant d'avoir reçu `ready`. À la réception de `ready`, Vue peut
comparer les clés reçues à celles du JSON et signaler dans la console celles qui
manquent d'un côté ou de l'autre.

## Messages de Vue vers Unity

| Type           | Contenu                                                   | Ce que fait Unity |
| -------------- | --------------------------------------------------------- | ----------------- |
| `init`         | `{ dossierId: string, mode: "accueil" \| "entree" \| "sortie" \| "comparer" \| "construction" }` | Retire la sélection et applique le mode. En `accueil`, montre tout l'appartement et le fait tourner lentement. |
| `setPoints`    | `{ points: [{ key, label, etat, degrade }] }`             | Remplace tous les repères. Vue envoie tous les éléments du dossier, dans l'ordre de la liste, y compris sur l'accueil. Chaque point reçoit un repère coloré selon son `etat`, gris si `etat` est vide. En mode Comparer, les éléments avec `degrade: true` passent progressivement au rouge. Unity ignore une clé inconnue et affiche un avertissement. |
| `focusRoom`    | `{ room: string }`, une clé de pièce ou `"overview"`      | Déplace la caméra vers la pièce en environ une seconde, puis envoie `roomChanged`. |
| `focusElement` | `{ key: string }`                                         | Rapproche la caméra de l'élément. Sert à la liste des défauts en mode Comparer. |
| `select`       | `{ key: string \| null }`                                 | Met l'élément en surbrillance. `null` ou une chaîne vide retire la sélection, par exemple quand l'utilisateur ferme la fiche avec Échap. Unity n'envoie pas `pointSelected` en réponse, pour éviter une boucle. |
| `controleLapin` | `{ actif: boolean }`                                     | Avec `true`, le lapin se pilote au clavier (Z/W ou flèche haut pour avancer, S ou flèche bas pour reculer, Q/A et D ou flèches gauche et droite pour tourner, Maj pour courir, Espace pour sauter) et la caméra le suit, juste derrière lui. Avec `false`, le lapin reprend sa balade et la caméra cesse de le suivre : Vue envoie ensuite `focusRoom` pour la replacer. Le canvas doit avoir le focus pour recevoir le clavier. |

Exemples :

```json
{ "type": "init",      "payload": { "dossierId": "appart-demo", "mode": "accueil" } }
{ "type": "setPoints", "payload": { "points": [
  { "key": "salon.mur-ouest", "label": "Mur ouest", "etat": "mauvais", "degrade": true },
  { "key": "salon.sol",       "label": "Sol",       "etat": "bon",     "degrade": false }
] } }
{ "type": "focusElement", "payload": { "key": "cuisine.evier" } }
{ "type": "select",       "payload": { "key": null } }
```

## Messages de Unity vers Vue

| Type            | Contenu                                  | Quand Unity l'envoie |
| --------------- | ---------------------------------------- | -------------------- |
| `ready`         | `{ keys: string[], catalogue: CatalogueItem[], revetements: Revetement[] }` | Une seule fois, au démarrage de `WebBridge`, avec les clés de tous les `InspectableElement` actifs, le catalogue et les revêtements du constructeur. |
| `pointSelected` | `{ key: string, x: number, y: number }`  | Quand l'utilisateur clique sur un élément ou sur son repère. |
| `deselected`    | `{}`                                     | Quand l'utilisateur clique dans le vide. Vue ferme la fiche. |
| `roomChanged`   | `{ room: string }`                       | Quand la caméra a fini de se déplacer, après un `focusRoom` ou quand l'utilisateur change de pièce en naviguant librement. |

Le survol reste entièrement dans Unity. Il n'envoie aucun message.

Exemple :

```json
{ "type": "pointSelected", "payload": { "key": "salon.mur-ouest", "x": 0.42, "y": 0.61 } }
```

## Constructeur d'appartement

Un logement construit (pièces et objets posés depuis Vue) ajoute ces messages. Les types
`PlanPiece` et `PlanObjet` sont décrits dans `web/src/types/edl.ts` :

| Sens         | Type               | Contenu |
| ------------ | ------------------ | ------- |
| Vue -> Unity | `loadPlan`         | `{ demo: boolean, pieces: PlanPiece[], objets: PlanObjet[] }` |
| Vue -> Unity | `startPlacing`     | `{ type: string, key: string }` |
| Vue -> Unity | `stopPlacing`      | `{}` |
| Unity -> Vue | `planLoaded`       | `{ keys: string[] }` |
| Unity -> Vue | `placed`           | `{ key, type, room, x, z, rotation }` |
| Unity -> Vue | `placingCancelled` | `{}` |

Côté Unity, `PlanBuilder` construit le logement et `PlacementTool` gère la pose
(`unity/Assets/Scripts/Plan/`).

## Modifier le contrat

Un changement de message touche ensemble ce fichier, `bridge.ts` et `BridgeMessages.cs`.
Ajouter un message ou un champ optionnel ne casse pas l'autre côté ; renommer ou supprimer
le casse, et demande de mettre à jour Vue et Unity en même temps.
