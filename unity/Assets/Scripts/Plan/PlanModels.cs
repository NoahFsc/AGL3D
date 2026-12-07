using System.Collections.Generic;
using AGL3D.Bridge;
using UnityEngine;

namespace AGL3D
{
    /// <summary>
    /// Instances des prefabs du catalogue, sous une racine placée au point d'ancrage : centre de
    /// l'emprise pour un objet libre, face du mur pour un objet mural.
    /// </summary>
    public static class PlanModels
    {
        public const float WallThickness = 0.08f;

        /// <summary>Profondeur maximale d'une porte ou d'une fenêtre, centrée dans le mur.</summary>
        private const float ThroughWallDepth = WallThickness + 0.02f;

        /// <summary>
        /// Boîte occupée par un objet posé, dans le repère du logement. <paramref name="wallDepth"/>
        /// l'étend dans l'épaisseur du mur, pour comparer deux objets muraux.
        /// </summary>
        public static Bounds Footprint(PlanCatalog.Entry entry, float x, float z, float rotation,
            bool wallDepth = false)
        {
            var limits = LimitsOf(entry);
            return Place(limits, x, z, rotation, wallDepth);
        }

        /// <summary>Trou à découper dans le mur : le cadre, sans l'appui de fenêtre.</summary>
        public static Bounds OpeningFootprint(PlanCatalog.Entry entry, float x, float z, float rotation)
        {
            LimitsOf(entry);
            return Place(OpeningCache[entry], x, z, rotation, false);
        }

        private static Bounds Place(Bounds limits, float x, float z, float rotation, bool wallDepth)
        {
            if (wallDepth)
            {
                // Du milieu du mur jusqu'à 10 cm devant lui au moins : une fenêtre (dans le mur)
                // et un compteur (devant) se recoupent s'ils se recouvrent le long du mur.
                float back = Mathf.Min(limits.min.z, -WallThickness / 2f);
                float front = Mathf.Max(limits.max.z, 0.1f);
                limits.SetMinMax(new Vector3(limits.min.x, limits.min.y, back),
                    new Vector3(limits.max.x, limits.max.y, front));
            }
            var turn = Quaternion.Euler(0f, rotation, 0f);
            var anchor = new Vector3(x, 0f, z);
            var result = new Bounds(anchor + turn * limits.center, Vector3.zero);
            for (int i = 0; i < 8; i++) result.Encapsulate(anchor + turn * Corner(limits, i));
            return result;
        }

        /// <summary>Limites de chaque modèle, mesurées une fois par type.</summary>
        private static readonly Dictionary<PlanCatalog.Entry, Bounds> BoundsCache =
            new Dictionary<PlanCatalog.Entry, Bounds>();

        /// <summary>Cadre des portes et fenêtres, sans leur appui.</summary>
        private static readonly Dictionary<PlanCatalog.Entry, Bounds> OpeningCache =
            new Dictionary<PlanCatalog.Entry, Bounds>();

        /// <summary>Partie d'une fenêtre qui déborde du mur côté pièce, hors de la découpe.</summary>
        private const string SillName = "Tablette";

        /// <summary>Parent inactif : les composants du modèle sont retirés avant tout OnEnable.</summary>
        private static Transform staging;

        public static GameObject CreateElement(PlanCatalog.Entry entry, Transform parent, string key)
        {
            var root = Build(entry, key, out var limits);
            var collider = root.AddComponent<BoxCollider>();
            collider.center = limits.center;
            collider.size = limits.size;
            root.AddComponent<InspectableElement>().SetKey(key);
            root.AddComponent<PlanObject>().Initialize(entry);
            root.transform.SetParent(parent, false);
            return root;
        }

        /// <summary>Aperçu sans collider ni clé, pour la pose.</summary>
        public static GameObject CreateGhost(PlanCatalog.Entry entry, Transform parent)
        {
            var root = Build(entry, "Apercu", out _);
            foreach (var rend in root.GetComponentsInChildren<Renderer>(true))
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            root.transform.SetParent(parent, false);
            return root;
        }

        /// <summary>Limites du modèle posé, repère de sa racine : x le long du mur, z vers la pièce.</summary>
        public static Bounds LimitsOf(PlanCatalog.Entry entry)
        {
            if (BoundsCache.TryGetValue(entry, out var limits)) return limits;
            var probe = Build(entry, "Mesure", out limits);
            Object.Destroy(probe);
            return limits;
        }

        private static GameObject Build(PlanCatalog.Entry entry, string name, out Bounds limits)
        {
            if (staging == null)
            {
                var holder = new GameObject("PlanModels_Preparation");
                holder.SetActive(false);
                holder.hideFlags = HideFlags.HideInHierarchy;
                Object.DontDestroyOnLoad(holder);
                staging = holder.transform;
            }

            var root = new GameObject(name);
            root.transform.SetParent(staging, false);
            var model = Object.Instantiate(entry.prefab, root.transform, false);
            model.name = "Modele";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            Strip(model);

            var raw = LocalLimits(model.transform, root.transform);
            var frame = LocalLimits(model.transform, root.transform, SillName);
            // Porte et fenêtre taillées pour les murs de la démo : cadre ramené à l'épaisseur des
            // murs construits, en dépassant d'un centimètre de chaque côté.
            if (entry.wallMounted && entry.throughWall && frame.size.z > ThroughWallDepth)
            {
                model.transform.localScale = new Vector3(1f, 1f, ThroughWallDepth / frame.size.z);
                raw = LocalLimits(model.transform, root.transform);
                frame = LocalLimits(model.transform, root.transform, SillName);
            }
            model.transform.localPosition = Offset(entry, entry.throughWall ? frame : raw);
            limits = new Bounds(raw.center + model.transform.localPosition, raw.size);
            BoundsCache[entry] = limits;
            OpeningCache[entry] = new Bounds(frame.center + model.transform.localPosition, frame.size);
            return root;
        }

        /// <summary>
        /// Décalage du modèle vers le point d'ancrage. Libre : centre de l'emprise au sol.
        /// Mural : dos contre le mur (z = 0), ou centré dans l'épaisseur du mur pour une porte.
        /// </summary>
        private static Vector3 Offset(PlanCatalog.Entry entry, Bounds raw)
        {
            if (!entry.wallMounted) return new Vector3(-raw.center.x, 0f, -raw.center.z);
            if (entry.throughWall) return new Vector3(0f, 0f, -WallThickness / 2f - raw.center.z);
            return new Vector3(0f, 0f, -raw.min.z);
        }

        /// <summary>Retire les composants de démo du modèle, dans l'ordre imposé par RequireComponent.</summary>
        private static void Strip(GameObject model)
        {
            foreach (var c in model.GetComponentsInChildren<ElementHighlight>(true)) Object.DestroyImmediate(c);
            foreach (var c in model.GetComponentsInChildren<InspectableElement>(true)) Object.DestroyImmediate(c);
            foreach (var c in model.GetComponentsInChildren<CameraObstacle>(true)) Object.DestroyImmediate(c);
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Label") t.gameObject.SetActive(false);
            }
        }

        /// <summary>Limites des maillages de <paramref name="item"/>, repère de <paramref name="frame"/>.</summary>
        private static Bounds LocalLimits(Transform item, Transform frame, string skip = null)
        {
            bool first = true;
            var limits = new Bounds();
            foreach (var mf in item.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.gameObject.activeSelf) continue;
                if (skip != null && mf.name == skip) continue;
                var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = Corner(b, i);
                    var p = frame.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (first) { limits = new Bounds(p, Vector3.zero); first = false; }
                    else limits.Encapsulate(p);
                }
            }
            if (first) limits = new Bounds(new Vector3(0f, 0.5f, 0f), Vector3.one * 0.3f);
            return limits;
        }

        /// <summary>Coin <paramref name="i"/> (0 à 7) de la boîte.</summary>
        private static Vector3 Corner(Bounds b, int i) => new Vector3(
            (i & 1) == 0 ? b.min.x : b.max.x,
            (i & 2) == 0 ? b.min.y : b.max.y,
            (i & 4) == 0 ? b.min.z : b.max.z);
    }
}
