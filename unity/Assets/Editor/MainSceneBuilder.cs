using System.Linq;
using AGL3D.Bridge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Crée la scène principale <c>Main.unity</c>, seule scène du build, ou lui ajoute les
    /// prefabs qui manquent (Appartement, CameraRig, Interaction), puis y installe le
    /// constructeur d'appartement (<see cref="PlanSetup"/>).
    /// </summary>
    public static class MainSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        private const string ApartmentPrefabPath = "Assets/Apartment/Appartement.prefab";
        private const string CameraRigPrefabPath = "Assets/CameraRig/CameraRig.prefab";

        /// <summary>Survol, clic et son de validation.</summary>
        private const string InteractionPrefabPath = "Assets/Interaction/Interaction.prefab";

        [MenuItem("AGL3D/Créer ou compléter la scène principale")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) CreateScene();

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            bool changed = EnsurePrefab(scene, CameraRigPrefabPath);
            changed |= EnsurePrefab(scene, ApartmentPrefabPath);
            UpdateInteractionPrefab();
            changed |= EnsurePrefab(scene, InteractionPrefabPath);
            if (changed) EditorSceneManager.SaveScene(scene);

            AddToBuildSettings();
            AssetDatabase.SaveAssets();

            // Constructeur d'appartement : catalogue, PlanBuilder et PlacementTool.
            PlanSetup.All();
        }

        private static void CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var light = new GameObject("Directional Light", typeof(Light));
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var l = light.GetComponent<Light>();
            l.type = LightType.Directional;
            l.shadows = LightShadows.Soft;
            l.intensity = 1.2f;

            new GameObject(WebBridge.GameObjectName, typeof(WebBridge));

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[MainSceneBuilder] {ScenePath} créée.");
        }

        /// <summary>Ajoute une instance du prefab à la racine de la scène si elle n'y est pas.</summary>
        private static bool EnsurePrefab(Scene scene, string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning($"[MainSceneBuilder] Prefab introuvable : {path}");
                return false;
            }
            if (scene.GetRootGameObjects().Any(go => IsInstanceOf(go, prefab))) return false;

            PrefabUtility.InstantiatePrefab(prefab, scene);
            Debug.Log($"[MainSceneBuilder] {prefab.name} ajouté à {ScenePath}.");
            return true;
        }

        private static bool IsInstanceOf(GameObject go, GameObject prefab)
        {
            return PrefabUtility.GetCorrespondingObjectFromSource(go) == prefab;
        }

        /// <summary>Crée le prefab Interaction, ou lui ajoute les composants qui manquent.</summary>
        private static void UpdateInteractionPrefab()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(InteractionPrefabPath) == null)
            {
                var created = new GameObject("Interaction", typeof(HoverHighlighter), typeof(ElementSelector),
                    typeof(ValidationSound));
                PrefabUtility.SaveAsPrefabAsset(created, InteractionPrefabPath);
                Object.DestroyImmediate(created);
                return;
            }

            var root = PrefabUtility.LoadPrefabContents(InteractionPrefabPath);
            try
            {
                bool changed = false;
                if (!root.TryGetComponent<HoverHighlighter>(out _)) { root.AddComponent<HoverHighlighter>(); changed = true; }
                if (!root.TryGetComponent<ElementSelector>(out _)) { root.AddComponent<ElementSelector>(); changed = true; }
                if (!root.TryGetComponent<ValidationSound>(out _)) { root.AddComponent<ValidationSound>(); changed = true; }
                if (!changed) return;
                PrefabUtility.SaveAsPrefabAsset(root, InteractionPrefabPath);
                Debug.Log($"[MainSceneBuilder] {InteractionPrefabPath} mis à jour.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Main.unity est la seule scène du build.</summary>
        private static void AddToBuildSettings()
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
