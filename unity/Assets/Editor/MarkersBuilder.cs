using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Crée ou met à jour les étiquettes : les sprites (cadre arrondi, goutte, éclair),
    /// le matériau qui les affiche par-dessus les murs, le prefab <c>PointMarker</c> et l'objet
    /// <c>Reperes</c> de la scène principale. Se relance sans risque : ce qui existe déjà est
    /// mis à jour, pas dupliqué.
    /// </summary>
    public static class MarkersBuilder
    {
        private const string Folder = "Assets/Markers";
        private const string PrefabFilePath = Folder + "/PointMarker.prefab";
        private const string SceneFilePath = "Assets/Scenes/Main.unity";
        private const string ObjectName = "Reperes";

        private const float StemHeight = 22f;
        private const int LabelFontSize = 18;

        [MenuItem("AGL3D/Créer ou mettre à jour les repères")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Markers");

            var frame = CreateSprite("Frame", 48, FrameCoverage, 16);
            var drop = CreateSprite("Drop", 64, DropCoverage, 0);
            var bolt = CreateSprite("Bolt", 64, BoltCoverage, 0);
            var material = OverlayMaterial();
            CreatePrefab(frame, drop, bolt, material);
            AddToMainScene();

            AssetDatabase.SaveAssets();
            Debug.Log("[MarkersBuilder] Repères prêts.");
        }

        /* ------------------------------- Sprites ------------------------------- */

        /// <summary>Dessine une forme blanche anticrénelée (4×4 échantillons par pixel) et l'importe en sprite.</summary>
        private static Sprite CreateSprite(string name, int size, Func<float, float, bool> inside, int edge)
        {
            string path = $"{Folder}/{name}.png";
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int covered = 0;
                    for (int sy = 0; sy < 4; sy++)
                        for (int sx = 0; sx < 4; sx++)
                            if (inside((x + (sx + 0.5f) / 4f) / size, 1f - (y + (sy + 0.5f) / 4f) / size)) covered++;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, covered / 16f));
                }
            }
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);

            var import = (TextureImporter)AssetImporter.GetAtPath(path);
            import.textureType = TextureImporterType.Sprite;
            import.spriteImportMode = SpriteImportMode.Single;
            import.spriteBorder = new Vector4(edge, edge, edge, edge);
            import.mipmapEnabled = false;
            import.alphaIsTransparency = true;
            import.wrapMode = TextureWrapMode.Clamp;
            import.filterMode = FilterMode.Bilinear;
            import.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Carré aux coins arrondis (rayon 1/3), étiré en 9 tranches.</summary>
        private static bool FrameCoverage(float u, float v)
        {
            const float r = 1f / 3f;
            float dx = Mathf.Max(Mathf.Abs(u - 0.5f) - (0.5f - r), 0f);
            float dy = Mathf.Max(Mathf.Abs(v - 0.5f) - (0.5f - r), 0f);
            return dx * dx + dy * dy <= r * r;
        }

        /// <summary>Goutte d'eau : un disque en bas et une pointe vers le haut (v vers le bas).</summary>
        private static bool DropCoverage(float u, float v)
        {
            float cx = 0.5f, cy = 0.62f, r = 0.28f;
            if ((u - cx) * (u - cx) + (v - cy) * (v - cy) <= r * r) return true;
            return InPolygon(u, v, new[] { new Vector2(0.5f, 0.06f), new Vector2(0.26f, 0.48f), new Vector2(0.74f, 0.48f) });
        }

        /// <summary>Éclair, d'après l'icône « zap » de Lucide (grille 24 × 24, v vers le bas).</summary>
        private static bool BoltCoverage(float u, float v)
        {
            var points = new[] { (13f, 2f), (3f, 14f), (12f, 14f), (11f, 22f), (21f, 10f), (12f, 10f) }
                .Select(p => new Vector2(p.Item1 / 24f, p.Item2 / 24f)).ToArray();
            return InPolygon(u, v, points);
        }

        private static bool InPolygon(float x, float y, Vector2[] p)
        {
            bool inside = false;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            {
                if ((p[i].y > y) != (p[j].y > y)
                    && x < (p[j].x - p[i].x) * (y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                    inside = !inside;
            }
            return inside;
        }

        /* ------------------------------ Matériau ------------------------------- */

        /// <summary>Matériau du shader LabelOnTop : les étiquettes restent visibles derrière les murs.</summary>
        private static Material OverlayMaterial()
        {
            string path = $"{Folder}/Label.mat";
            var shader = AssetDatabase.LoadAssetAtPath<Shader>($"{Folder}/LabelOnTop.shader");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            EditorUtility.SetDirty(material);
            return material;
        }

        /* ------------------------------- Prefab -------------------------------- */

        private static void CreatePrefab(Sprite frameSprite, Sprite drop, Sprite bolt, Material material)
        {
            var root = new GameObject("PointMarker");

            var labelPanel = new GameObject("Etiquette", typeof(RectTransform), typeof(Canvas), typeof(BoxCollider));
            labelPanel.transform.SetParent(root.transform, false);
            var canvas = labelPanel.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;
            var labelRect = (RectTransform)labelPanel.transform;
            labelRect.sizeDelta = Vector2.zero;

            var stem = CreateImage("Tige", labelPanel.transform, null, material);
            var rectTige = (RectTransform)stem.transform;
            rectTige.pivot = new Vector2(0.5f, 0f);
            rectTige.anchoredPosition = Vector2.zero;
            rectTige.sizeDelta = new Vector2(2f, StemHeight);

            var border = CreateImage("Cadre", labelPanel.transform, frameSprite, material);
            border.type = UnityEngine.UI.Image.Type.Sliced;
            border.pixelsPerUnitMultiplier = 1.4f;
            var frameRect = (RectTransform)border.transform;
            frameRect.pivot = new Vector2(0.5f, 0f);
            frameRect.anchoredPosition = new Vector2(0f, StemHeight);
            var borderGroup = border.gameObject.AddComponent<HorizontalLayoutGroup>();
            borderGroup.padding = new RectOffset(2, 2, 2, 2);
            SetControl(borderGroup);
            var fitter = border.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var background = CreateImage("Fond", border.transform, frameSprite, material);
            background.type = UnityEngine.UI.Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 1.6f;
            var backgroundGroup = background.gameObject.AddComponent<HorizontalLayoutGroup>();
            backgroundGroup.padding = new RectOffset(14, 14, 7, 7);
            backgroundGroup.spacing = 6f;
            backgroundGroup.childAlignment = TextAnchor.MiddleCenter;
            SetControl(backgroundGroup);

            var icon = CreateImage("Icone", background.transform, drop, material);
            icon.preserveAspect = true;
            var iconSize = icon.gameObject.AddComponent<LayoutElement>();
            iconSize.preferredWidth = LabelFontSize;
            iconSize.preferredHeight = LabelFontSize;

            var labelText = new GameObject("Texte", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            labelText.transform.SetParent(background.transform, false);
            labelText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labelText.fontSize = LabelFontSize;
            labelText.fontStyle = FontStyle.Bold;
            labelText.alignment = TextAnchor.MiddleLeft;
            labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
            labelText.verticalOverflow = VerticalWrapMode.Overflow;
            labelText.raycastTarget = false;
            labelText.material = material;
            labelText.text = "1 · Élément";

            var marker = root.AddComponent<PointMarker>();
            var fields = new SerializedObject(marker);
            fields.FindProperty("labelPanel").objectReferenceValue = labelRect;
            fields.FindProperty("frame").objectReferenceValue = frameRect;
            fields.FindProperty("border").objectReferenceValue = border;
            fields.FindProperty("background").objectReferenceValue = background;
            fields.FindProperty("stem").objectReferenceValue = stem;
            fields.FindProperty("icon").objectReferenceValue = icon;
            fields.FindProperty("labelText").objectReferenceValue = labelText;
            fields.FindProperty("clickArea").objectReferenceValue = labelPanel.GetComponent<BoxCollider>();
            fields.FindProperty("drop").objectReferenceValue = drop;
            fields.FindProperty("bolt").objectReferenceValue = bolt;
            fields.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabFilePath);
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static Image CreateImage(string name, Transform parent, Sprite sprite, Material material)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.sprite = sprite;
            image.material = material;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Le groupe dimensionne ses enfants à leur taille préférée, sans les étirer.</summary>
        private static void SetControl(HorizontalLayoutGroup group)
        {
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;
        }

        /* -------------------------------- Scène -------------------------------- */

        /// <summary>Ajoute l'objet Reperes à la racine de Main s'il n'y est pas, et le relie au prefab.</summary>
        private static void AddToMainScene()
        {
            var scene = EditorSceneManager.OpenScene(SceneFilePath, OpenSceneMode.Single);
            // Rechargé : l'ouverture de la scène décharge les objets en mémoire.
            var prefab = AssetDatabase.LoadAssetAtPath<PointMarker>(PrefabFilePath);
            var item = scene.GetRootGameObjects().FirstOrDefault(go => go.name == ObjectName)
                        ?? new GameObject(ObjectName);
            // Pas de « ?? » : un composant Unity absent n'est pas un vrai null C#.
            var manager = item.GetComponent<PointMarkers>();
            if (manager == null) manager = item.AddComponent<PointMarkers>();
            var fields = new SerializedObject(manager);
            fields.FindProperty("template").objectReferenceValue = prefab;
            fields.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
