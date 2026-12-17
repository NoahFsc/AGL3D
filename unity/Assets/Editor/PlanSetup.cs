using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Constructeur d'appartement (docs/constructeur.md) : crée le catalogue des objets à poser
    /// et des revêtements, avec ses matériaux, dans Assets/Plan, puis installe PlanBuilder et PlacementTool dans la
    /// scène principale. <see cref="All"/> enchaîne les deux, en mode batch aussi.
    /// </summary>
    public static class PlanSetup
    {
        private const string Dir = "Assets/Plan";
        private const string MatDir = Dir + "/Materials";
        public const string CatalogPath = Dir + "/Catalogue.asset";
        private const string ElementsDir = "Assets/Elements";
        private const string ObjectName = "Constructeur";

        /// <summary>Entrée du catalogue : id, libellé, catégorie, unité, mural, dans le mur, prefab.</summary>
        private static readonly
            (string id, string label, string category, string unit, bool wall, bool through, string prefab)[] Items =
        {
            ("porte", "Porte", "ouvrant", "", true, true, "PorteEntree/PorteEntree"),
            ("fenetre", "Fenêtre", "ouvrant", "", true, true, "Decor/Fenetre/Fenetre"),
            ("compteur-eau", "Compteur d'eau", "compteur", "m³", true, false, "CompteurEau/CompteurEau"),
            ("compteur-electricite", "Compteur d'électricité", "compteur", "kWh", true, false,
                "CompteurElectricite/CompteurElectricite"),
            ("placard", "Placard", "rangement", "", true, false, "Placard/Placard"),
            ("evier", "Évier", "equipement", "", true, false, "Evier/Evier"),
            ("plan-de-travail", "Plan de travail", "equipement", "", true, false, "PlanDeTravail/PlanDeTravail"),
            ("refrigerateur", "Réfrigérateur", "equipement", "", true, false,
                "Decor/Cuisine/Refrigerateur/Refrigerateur"),
            ("lit", "Lit", "mobilier", "", false, false, "Decor/Chambre/Lit/Lit"),
            ("chevet", "Table de chevet", "mobilier", "", false, false, "Decor/Chambre/Chevet/Chevet"),
            ("bureau", "Bureau", "mobilier", "", false, false, "Decor/Chambre/Bureau/Bureau"),
            ("canape", "Canapé", "mobilier", "", false, false, "Decor/Canape/Canape"),
            ("fauteuil", "Fauteuil", "mobilier", "", false, false, "Decor/Salon/Fauteuil/Fauteuil"),
            ("table-basse", "Table basse", "mobilier", "", false, false, "Decor/Salon/TableBasse/TableBasse"),
            ("television", "Meuble télé", "mobilier", "", false, false, "Decor/Salon/Television/Television"),
            ("table", "Table et chaises", "mobilier", "", false, false, "Decor/Cuisine/Table/Table"),
            ("lampadaire", "Lampadaire", "mobilier", "", false, false, "Decor/Salon/Lampadaire/Lampadaire"),
            ("plante", "Plante", "mobilier", "", false, false, "Decor/Salon/Plante/Plante"),
        };

        /// <summary>
        /// Revêtements des pièces construites, repris de la démo. Le premier de chaque cible est
        /// le défaut.
        /// </summary>
        private static PlanCatalog.Finish[] Finishes()
        {
            Material M(string name) =>
                AssetDatabase.LoadAssetAtPath<Material>($"{ElementsDir}/Materials/{name}.mat");
            PlanCatalog.Finish F(string id, string label, string target, PlanCatalog.Pattern pattern,
                Material baseMaterial, params Material[] parts)
            {
                if (baseMaterial == null)
                    Debug.LogWarning($"[PlanSetup] Matériau introuvable pour le revêtement \"{id}\".");
                return new PlanCatalog.Finish
                {
                    id = id, label = label, target = target, pattern = pattern,
                    baseMaterial = baseMaterial, parts = parts,
                };
            }
            const string floor = PlanCatalog.FloorTarget, walls = PlanCatalog.WallsTarget;
            return new[]
            {
                F("uni", "Sol uni", floor, PlanCatalog.Pattern.Plain, FloorMaterial()),
                F("parquet-chene", "Parquet chêne", floor, PlanCatalog.Pattern.LivingRoomPlanks, M("Parquet_Fonce"),
                    M("Parquet_Clair"), M("Parquet_Moyen"), M("Parquet_Fonce")),
                F("parquet-clair", "Parquet clair", floor, PlanCatalog.Pattern.BedroomPlanks, M("ParquetChambre_Fonce"),
                    M("ParquetChambre_Clair"), M("ParquetChambre_Moyen"), M("ParquetChambre_Fonce")),
                F("carrelage", "Carrelage", floor, PlanCatalog.Pattern.Tiles, M("CarrelageCuisine_Joint"),
                    M("CarrelageCuisine_Clair"), M("CarrelageCuisine_Fonce")),
                F("blanc", "Peinture blanche", walls, PlanCatalog.Pattern.Plain, WallMaterial()),
                F("beige", "Peinture beige", walls, PlanCatalog.Pattern.Plain,
                    AssetDatabase.LoadAssetAtPath<Material>("Assets/Apartment/Materials/Mur.mat")),
                F("vert-sauge", "Vert sauge", walls, PlanCatalog.Pattern.Plain, M("MurChambre_Peinture")),
                F("bleu-gris", "Bleu gris", walls, PlanCatalog.Pattern.Plain, M("MurCuisine_Peinture")),
            };
        }

        [MenuItem("AGL3D/Constructeur/Tout (catalogue et scène)", priority = 0)]
        public static void All()
        {
            Catalog();
            Scene();
        }

        /// <summary>Crée ou met à jour Assets/Plan/Catalogue.asset à partir des prefabs de Assets/Elements.</summary>
        [MenuItem("AGL3D/Constructeur/Catalogue")]
        public static PlanCatalog Catalog()
        {
            System.IO.Directory.CreateDirectory(Dir);
            var catalog = AssetDatabase.LoadAssetAtPath<PlanCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<PlanCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            var entries = Items.Select(i =>
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ElementsDir}/{i.prefab}.prefab");
                if (prefab == null) Debug.LogWarning($"[PlanSetup] Prefab introuvable pour \"{i.id}\" : {i.prefab}");
                return new PlanCatalog.Entry
                {
                    id = i.id, label = i.label, category = i.category, unit = i.unit,
                    wallMounted = i.wall, throughWall = i.through, prefab = prefab,
                };
            }).Where(e => e.prefab != null);
            catalog.SetEntries(entries);
            catalog.SetFinishes(Finishes());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PlanSetup] {CatalogPath} : {catalog.Entries.Count} objets.");
            return catalog;
        }

        /// <summary>Ajoute (ou complète) le GameObject Constructeur de la scène principale.</summary>
        [MenuItem("AGL3D/Constructeur/Installer dans la scène")]
        public static void Scene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<PlanCatalog>(CatalogPath) == null) Catalog();

            var scene = EditorSceneManager.OpenScene(MainSceneBuilder.ScenePath, OpenSceneMode.Single);
            // Chargé après l'ouverture de la scène, qui décharge les assets non référencés.
            var catalog = AssetDatabase.LoadAssetAtPath<PlanCatalog>(CatalogPath);
            var go = scene.GetRootGameObjects().FirstOrDefault(r => r.name == ObjectName)
                ?? new GameObject(ObjectName);
            if (!go.TryGetComponent(out PlanBuilder builder)) builder = go.AddComponent<PlanBuilder>();
            if (!go.TryGetComponent(out PlacementTool _)) go.AddComponent<PlacementTool>();

            var apartmentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Apartment/Appartement.prefab");
            var roots = scene.GetRootGameObjects();
            var demo = roots.FirstOrDefault(r => PrefabUtility.GetCorrespondingObjectFromSource(r) == apartmentPrefab);
            if (demo == null) Debug.LogWarning("[PlanSetup] Instance du prefab Appartement introuvable dans la scène.");
            var turntable = roots.Select(r => r.GetComponentInChildren<HomeTurntable>(true)).FirstOrDefault(t => t != null);
            if (turntable == null) Debug.LogWarning("[PlanSetup] HomeTurntable introuvable dans la scène.");

            var so = new SerializedObject(builder);
            so.FindProperty("catalog").objectReferenceValue = catalog;
            so.FindProperty("demo").objectReferenceValue = demo;
            so.FindProperty("turntable").objectReferenceValue = turntable;
            so.FindProperty("floorMaterial").objectReferenceValue = FloorMaterial();
            so.FindProperty("wallMaterial").objectReferenceValue = WallMaterial();
            // Même dessus de mur que la démo.
            var cap = AssetDatabase.LoadAssetAtPath<Material>(ElementsDir + "/Materials/Mur_Chapeau.mat");
            if (cap == null) cap = MakeMaterial("Plan_Chapeau", new Color(0.23f, 0.24f, 0.26f), 0.1f);
            so.FindProperty("capMaterial").objectReferenceValue = cap;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PlanSetup] {ObjectName} installé dans {MainSceneBuilder.ScenePath}.");
        }

        private static Material FloorMaterial() => MakeMaterial("Plan_Sol", new Color(0.76f, 0.62f, 0.46f), 0.25f);

        private static Material WallMaterial() => MakeMaterial("Plan_Mur", new Color(0.91f, 0.89f, 0.85f), 0.1f);

        /// <summary>Matériau URP Lit de couleur unie dans Assets/Plan/Materials, créé ou mis à jour.</summary>
        private static Material MakeMaterial(string name, Color color, float smoothness)
        {
            System.IO.Directory.CreateDirectory(MatDir);
            var path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial.shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
