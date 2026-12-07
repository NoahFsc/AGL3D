using AGL3D.Bridge;
using UnityEditor;
using UnityEngine;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Génère les pièces de l'appartement et les place dans le prefab Appartement. Chaque élément
    /// est un prefab de Assets/Elements, fait de boîtes et de modèles des packs de meubles, avec à
    /// la racine son InspectableElement et un collider englobant. Un fichier par pièce, les formes
    /// dans ElementsBuilder.Shapes.
    ///
    /// Repère des prefabs : x le long du mur, y vers le haut, z vers l'intérieur, dos en z = 0.
    /// Rotation pour un meuble dos à un mur : nord 180°, est -90°, sud 0°, ouest 90°.
    /// </summary>
    public static partial class ElementsBuilder
    {
        private const string Dir = "Assets/Elements";
        private const string MatDir = Dir + "/Materials";
        private const string ApartmentPath = "Assets/Apartment/Appartement.prefab";
        /// <summary>Maillages des boîtes posées directement dans l'appartement (habillage, murs de la porte).</summary>
        private const string ApartmentMeshesDir = "Assets/Apartment/Meshes";

        // Les murs de la maquette sont coupés à cette hauteur : les modèles aussi.
        private const float WallHeight = 1.2f;

        /// <summary>Tous les générateurs : le salon d'abord, dont dépend l'habillage des murs.</summary>
        [MenuItem("AGL3D/Appartement/Tout l'appartement", priority = 0)]
        public static void WholeApartment() => EditApartment(a =>
        {
            LivingRoom(a);
            WallFinishes(a);
            Bedroom(a);
            Kitchen(a);
        });

        /* ------------------------- Ouverture du prefab Appartement ------------------------- */

        /// <summary>Prefab Appartement ouvert par la génération en cours, null en dehors.</summary>
        private static GameObject apartmentOpen;

        /// <summary>
        /// Ouvre le prefab Appartement, lance le générateur et l'enregistre. Pendant une génération
        /// groupée, le prefab déjà ouvert est réutilisé.
        /// </summary>
        private static void EditApartment(System.Action<GameObject> build)
        {
            if (apartmentOpen != null)
            {
                build(apartmentOpen);
                return;
            }
            apartmentOpen = PrefabUtility.LoadPrefabContents(ApartmentPath);
            try
            {
                build(apartmentOpen);
                if (pendingMeshes.Count > 0)
                    throw new System.InvalidOperationException($"{pendingMeshes.Count} maillages non enregistrés : appelez SaveMeshes pour les boîtes posées dans l'appartement.");
                PrefabUtility.SaveAsPrefabAsset(apartmentOpen, ApartmentPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(apartmentOpen);
                apartmentOpen = null;
                pendingMeshes.Clear();
            }
            AssetDatabase.SaveAssets();
        }

        /* ------------------------------- Mesure des pièces ------------------------------- */

        /// <summary>Intérieur d'une pièce, dans le repère de l'appartement : faces intérieures des murs.</summary>
        private struct Room
        {
            public float xMin, xMax, zMin, zMax;
            /// <summary>Ouverture vers le salon, dans le mur ouest (chambre).</summary>
            public float zDoorLow, zDoorHigh;
            public Vector3 Center => new Vector3((xMin + xMax) / 2f, 0f, (zMin + zMax) / 2f);
            public float Width => xMax - xMin;
            public float Depth => zMax - zMin;
        }

        /// <summary>Mesure une pièce entre ses quatre murs (et, si donnés, les deux murs qui bordent sa porte).</summary>
        private static Room MeasureRoom(Transform t, string west, string east, string south, string north, string doorSouth = null, string doorNorth = null)
        {
            Bounds Wall(string name) => Limits(t, t.Find("Murs/" + name));
            var room = new Room { xMin = Wall(west).max.x, xMax = Wall(east).min.x, zMin = Wall(south).max.z, zMax = Wall(north).min.z };
            if (doorSouth != null)
            {
                room.zDoorLow = Wall(doorSouth).max.z;
                room.zDoorHigh = Wall(doorNorth).min.z;
            }
            return room;
        }

        private static Room LivingRoomRoom(Transform t) => MeasureRoom(t, "Mur_Ouest", "Cloison_Salon_Milieu", "Mur_Sud_Ouest", "Mur_Nord");
        private static Room BedroomRoom(Transform t) => MeasureRoom(t, "Cloison_Salon_Nord", "Mur_Est", "Cloison_Chambre_Cuisine", "Mur_Nord", "Cloison_Salon_Milieu", "Cloison_Salon_Nord");
        private static Room KitchenRoom(Transform t) => MeasureRoom(t, "Cloison_Salon_Sud", "Mur_Est", "Mur_Sud_Est", "Cloison_Chambre_Cuisine");

        /// <summary>Limites d'un mur dans le repère de l'appartement (murs non tournés).</summary>
        private static Bounds Limits(Transform apartment, Transform wall)
        {
            var b = wall.GetComponent<Collider>().bounds;
            var min = apartment.InverseTransformPoint(b.min);
            var max = apartment.InverseTransformPoint(b.max);
            var limits = new Bounds((min + max) / 2f, Vector3.zero);
            limits.Encapsulate(min);
            limits.Encapsulate(max);
            return limits;
        }

        /// <summary>Position actuelle d'un élément dans le repère de l'appartement.</summary>
        private static Vector3 CurrentPosition(GameObject apartment, string room, string key)
        {
            var element = apartment.transform.Find($"Elements/{room}/{key}");
            return apartment.transform.InverseTransformPoint(element.position);
        }

        /* ------------------------------ Éléments et décor ------------------------------ */

        /// <summary>
        /// Termine un élément inspectable : clé, prefab dans Assets/Elements, puis remplacement de
        /// l'élément existant dans sa pièce.
        /// </summary>
        private static void Element(GameObject apartment, GameObject root, string key, Vector3 position, Quaternion rotation, string folder = null)
        {
            SetKey(root.AddComponent<InspectableElement>(), key);
            var prefab = Save(root, folder ?? root.name);
            ReplaceElement(apartment, key.Substring(0, key.IndexOf('.')), key, prefab, position, rotation);
        }

        /// <summary>
        /// Prefab de décor, sans clé, avec un collider par meuble : le clic passe entre les meubles
        /// jusqu'au sol, et un clic sur un meuble compte comme un clic dans le vide.
        /// </summary>
        private static GameObject Decor(string path, System.Action<Transform> construire)
        {
            string name = path.Substring(path.LastIndexOf('/') + 1);
            var root = new GameObject(name);
            construire(root.transform);
            foreach (Transform room in root.transform)
            {
                var limits = LocalLimits(room, root.transform);
                var collider = root.AddComponent<BoxCollider>();
                collider.center = limits.center;
                collider.size = limits.size;
            }
            return Save(root, "Decor/" + path, name);
        }

        /// <summary>Collider de la racine, sur toute la boîte de l'élément. Renvoie cette boîte.</summary>
        private static Bounds AddCollider(GameObject root)
        {
            var limits = LocalLimits(root.transform, root.transform);
            var collider = root.AddComponent<BoxCollider>();
            collider.center = limits.center;
            collider.size = limits.size;
            return limits;
        }

        /// <summary>Remplace l'élément par le modèle, au même endroit dans la hiérarchie.</summary>
        private static void ReplaceElement(GameObject apartment, string room, string key, GameObject prefab, Vector3 position, Quaternion rotation)
        {
            var group = apartment.transform.Find("Elements/" + room);
            var old = group.Find(key);
            int index = old != null ? old.GetSiblingIndex() : group.childCount;
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var instance = Place(apartment, prefab, group, key, position, rotation);
            instance.transform.SetSiblingIndex(index);
        }

        /// <summary>Place (ou remplace) un décor dans le groupe Decor de l'appartement.</summary>
        private static void PlaceDecor(GameObject apartment, string name, GameObject prefab, Vector3 position, Quaternion rotation)
        {
            var group = apartment.transform.Find("Decor");
            if (group == null) group = Group("Decor", apartment.transform);
            var old = group.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Place(apartment, prefab, group, name, position, rotation);
        }

        /// <summary>Instance du prefab dans <paramref name="group"/>, position et rotation dans le repère de l'appartement.</summary>
        private static GameObject Place(GameObject apartment, GameObject prefab, Transform group, string name, Vector3 position, Quaternion rotation)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
            instance.name = name;
            instance.transform.position = apartment.transform.TransformPoint(position);
            instance.transform.rotation = apartment.transform.rotation * rotation;
            instance.transform.localScale = Vector3.one;
            return instance;
        }

        private static void SetKey(InspectableElement element, string key)
        {
            var so = new SerializedObject(element);
            so.FindProperty("key").stringValue = key;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject Save(GameObject root, string name) => Save(root, name, name);

        /// <summary>
        /// Enregistre <paramref name="root"/> en prefab Assets/Elements/dossier/nom.prefab, avec les
        /// maillages de ses boîtes dans nom_Maillages.asset, et détruit l'original.
        /// </summary>
        private static GameObject Save(GameObject root, string folderName, string name)
        {
            var folder = $"{Dir}/{folderName}";
            System.IO.Directory.CreateDirectory(folder);
            SaveMeshes($"{folder}/{name}_Maillages.asset", root.transform);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{folder}/{name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static Transform Group(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        /* ------------------------------- Pose des modèles ------------------------------- */

        /// <summary>Limites des rendus de <paramref name="item"/>, dans le repère de <paramref name="marker"/>.</summary>
        private static Bounds LocalLimits(Transform item, Transform marker)
        {
            bool premier = true;
            var limits = new Bounds();
            foreach (var mf in item.GetComponentsInChildren<MeshFilter>())
            {
                var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var p = marker.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (premier) { limits = new Bounds(p, Vector3.zero); premier = false; }
                    else limits.Encapsulate(p);
                }
            }
            return limits;
        }

        /// <summary>Échelle uniforme qui donne au modèle la largeur (x) voulue dans le repère.</summary>
        private static void ScaleToWidth(Transform template, Transform marker, float width) =>
            template.localScale = Vector3.one * (width / LocalLimits(template, marker).size.x);

        /// <summary>Échelle uniforme qui donne au modèle la hauteur (y) voulue dans le repère.</summary>
        private static void ScaleToHeight(Transform template, Transform marker, float height) =>
            template.localScale = Vector3.one * (height / LocalLimits(template, marker).size.y);

        /// <summary>Centre l'objet en x et z sur l'origine de son parent, posé au sol (y = 0).</summary>
        private static void CenterOn(Transform item, Transform marker)
        {
            var l = LocalLimits(item, marker);
            item.localPosition += new Vector3(-l.center.x, -l.min.y, -l.center.z);
        }

        /// <summary>Centre le modèle en x, le pose au sol, dos en z = 0.</summary>
        private static void AlignTo(Transform template, Transform marker)
        {
            var l = LocalLimits(template, marker);
            template.localPosition += new Vector3(-l.center.x, -l.min.y, -l.min.z);
        }

        /// <summary>
        /// Met le modèle aux dimensions voulues (x, y, z dans le repère du parent), puis le pose :
        /// centré en x, au sol, dos en z = 0.
        /// </summary>
        private static void FitTo(Transform template, Transform marker, float width, float height, float depth)
        {
            // Le groupe non tourné prend l'échelle dans les axes du repère, quelle que soit la rotation du modèle.
            var group = Group(template.name, template.parent);
            template.SetParent(group, true);
            var size = LocalLimits(group, marker).size;
            group.localScale = new Vector3(width / size.x, height / size.y, depth / size.z);
            AlignTo(group, marker);
        }

        /* --------------------------- Détails communs aux murs --------------------------- */

        /// <summary>Tableau du pack Low Poly Furniture contre le mur (z = 0), centré en x, à la hauteur voulue.</summary>
        private static void Painting(Transform parent, float height, float yCenter)
        {
            var painting = InstancePack("SM_picture_3", parent);
            painting.name = "Tableau";
            ScaleToHeight(painting, parent, height);
            var l = LocalLimits(painting, parent);
            painting.localPosition += new Vector3(-l.center.x, yCenter - l.center.y, -l.min.z);
        }

        /// <summary>Prise électrique contre le mur (z = 0), centrée en (x, y).</summary>
        private static void Socket(Transform parent, float x, float y)
        {
            var plate = MakeMaterial("Prise_Plaque", new Color(0.86f, 0.86f, 0.84f), 0.02f);
            var hole = MakeMaterial("Prise_Trou", new Color(0.22f, 0.22f, 0.23f));
            var socket = Group("Prise", parent);
            Box("Plaque", socket, new Vector3(x - 0.04f, y - 0.04f, 0f), new Vector3(x + 0.04f, y + 0.04f, 0.012f), plate);
            Cylinder("Socle", socket, new Vector3(x, y, 0.012f), new Vector3(x, y, 0.016f), 0.028f, 8, plate);
            foreach (float dx in new[] { -0.01f, 0.01f })
                Box(dx < 0 ? "Trou_Gauche" : "Trou_Droit", socket, new Vector3(x + dx - 0.003f, y - 0.003f, 0.016f), new Vector3(x + dx + 0.003f, y + 0.003f, 0.0185f), hole);
        }
    }
}
