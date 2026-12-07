using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Habillage des murs de la maquette, pour qu'ils ne soient plus tout blancs :
    /// - chapeaux anthracite sur la coupe des murs, comme une maquette d'architecte ;
    /// - façade en enduit gris chaud sur les faces extérieures (la fenêtre reste dégagée) ;
    /// - une couleur par pièce : le salon prend la teinte de Mur.mat, la cuisine reçoit des
    ///   panneaux peints ; plinthes blanches dans le salon et la cuisine (la chambre a les
    ///   siennes, dans l'élément chambre.mur).
    /// Tout est rangé dans le groupe Habillage de l'appartement, sans collider : les murs, leurs
    /// colliders et les éléments ne changent pas. Relancer le générateur refait le groupe.
    /// </summary>
    public static partial class ElementsBuilder
    {
        private const string WallMatPath = "Assets/Apartment/Materials/Mur.mat";

        [MenuItem("AGL3D/Appartement/Murs/Habillage (chapeaux, façade, couleurs)")]
        public static void WallFinishes() => EditApartment(WallFinishes);

        private static void WallFinishes(GameObject apartment)
        {
            var t = apartment.transform;

            var walls = new List<Bounds>();
            foreach (Transform m in t.Find("Murs"))
                if (m.GetComponent<Collider>() != null) walls.Add(Limits(t, m));

            var old = t.Find("Habillage");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var finish = Group("Habillage", t);

            var cap = MakeMaterial("Mur_Chapeau", new Color(0.23f, 0.24f, 0.26f), 0.1f);
            var front = MakeMaterial("Mur_Facade", new Color(0.76f, 0.72f, 0.66f), 0.05f);
            var kitchen = MakeMaterial("MurCuisine_Peinture", new Color(0.77f, 0.83f, 0.86f), 0.05f);
            var baseboard = MakeMaterial("MurChambre_Plinthe", new Color(0.90f, 0.90f, 0.87f), 0.1f);

            // Le salon garde le matériau des murs, passé d'un blanc froid à un greige chaud.
            var wallMat = AssetDatabase.LoadAssetAtPath<Material>(WallMatPath);
            var greige = new Color(0.91f, 0.87f, 0.81f);
            wallMat.SetColor("_BaseColor", greige);
            wallMat.SetColor("_Color", greige);
            EditorUtility.SetDirty(wallMat);

            const float e = 0.008f;                 // épaisseur des peintures
            // Façade plus fine : le cadre extérieur de la fenêtre (à 4 mm du mur) reste en relief.
            const float frontDepth = 0.004f;
            const float hp = 0.07f, th = 0.012f;    // plinthes
            float h = WallHeight;

            // Chapeaux : une plaque sombre sur le dessus de chaque mur, qui déborde de
            // l'épaisseur d'un panneau pour couvrir aussi la tranche des peintures et de la façade.
            var capsGroup = Group("Chapeaux", finish);
            int n = 0;
            foreach (var b in walls)
                Box($"Chapeau_{n++}", capsGroup, new Vector3(b.min.x - e, b.max.y, b.min.z - e), new Vector3(b.max.x + e, b.max.y + 0.006f, b.max.z + e), cap);

            // Façade : panneaux sur les faces extérieures, prolongés aux angles du bâtiment.
            var ext = walls[0];
            foreach (var b in walls) ext.Encapsulate(b);
            var panes = new List<Bounds>();
            foreach (var r in t.GetComponentsInChildren<Renderer>())
                if (r.name == "Vitre") panes.Add(new Bounds(t.InverseTransformPoint(r.bounds.center), r.bounds.size));
            var frontGroup = Group("Facade", finish);
            foreach (var side in Sides(ext, outer: true))
                foreach (var (a0, a1) in Segments(walls, side))
                {
                    float d0 = a0, d1 = a1;
                    if (side.alongX && Mathf.Abs(a0 - ext.min.x) < 0.01f) d0 -= frontDepth;
                    if (side.alongX && Mathf.Abs(a1 - ext.max.x) < 0.01f) d1 += frontDepth;
                    foreach (var (x0, x1, y0, y1) in CutHole(d0, d1, h, side, panes))
                        Panel($"Facade_{side.name}", frontGroup, side, x0, x1, y0, y1, 0f, frontDepth, front);
                }

            // Pièces : intérieur = sol réduit de la demi-épaisseur des murs.
            float halfWall = Limits(t, t.Find("Murs/Mur_Nord")).size.z / 2f;
            foreach (var (room, floor, paint) in new[] { ("Salon", "Sol_Salon", (Material)null), ("Cuisine", "Sol_Cuisine", kitchen) })
            {
                var s = Limits(t, t.Find("Sols/" + floor));
                var inner = new Bounds(s.center, new Vector3(s.size.x - 2f * halfWall, h, s.size.z - 2f * halfWall));
                var roomGroup = Group(room, finish);
                float offset = paint != null ? e : 0f;
                foreach (var side in Sides(inner, outer: false))
                    foreach (var (a0, a1) in Segments(walls, side))
                    {
                        // Les côtés le long de x couvrent les angles ; ceux le long de z s'arrêtent avant.
                        bool angle0 = Mathf.Abs(a0 - (side.alongX ? inner.min.x : inner.min.z)) < 0.01f;
                        bool angle1 = Mathf.Abs(a1 - (side.alongX ? inner.max.x : inner.max.z)) < 0.01f;
                        float r0 = !side.alongX && angle0 ? offset : 0f, r1 = !side.alongX && angle1 ? offset : 0f;
                        if (paint != null)
                            Panel($"Peinture_{side.name}", roomGroup, side, a0 + r0, a1 - r1, 0f, h, 0f, e, paint);
                        float p0 = !side.alongX && angle0 ? offset + th : 0f, p1 = !side.alongX && angle1 ? offset + th : 0f;
                        Panel($"Plinthe_{side.name}", roomGroup, side, a0 + p0, a1 - p1, 0f, hp, offset, th, baseboard);
                    }
            }

            SaveMeshes($"{ApartmentMeshesDir}/Habillage.asset", finish);
        }

        /// <summary>
        /// Un côté d'un rectangle : la ligne (z pour un côté le long de x, x sinon) et le sens
        /// vers lequel la face visible regarde (+1 ou -1 sur l'axe perpendiculaire).
        /// </summary>
        private struct Side
        {
            public string name;
            public bool alongX;       // le côté court le long de x (nord, sud)
            public float line;
            public float direction;
            public float start, end;
        }

        /// <summary>
        /// Côtés d'un rectangle. Extérieur : faces qui regardent dehors. Intérieur : faces qui
        /// regardent dans la pièce.
        /// </summary>
        private static IEnumerable<Side> Sides(Bounds r, bool outer)
        {
            float s = outer ? 1f : -1f;
            yield return new Side { name = "Nord", alongX = true, line = r.max.z, direction = s, start = r.min.x, end = r.max.x };
            yield return new Side { name = "Sud", alongX = true, line = r.min.z, direction = -s, start = r.min.x, end = r.max.x };
            yield return new Side { name = "Est", alongX = false, line = r.max.x, direction = s, start = r.min.z, end = r.max.z };
            yield return new Side { name = "Ouest", alongX = false, line = r.min.x, direction = -s, start = r.min.z, end = r.max.z };
        }

        /// <summary>
        /// Portions du côté couvertes par un mur dont la face est sur la ligne du côté. Les
        /// ouvertures (portes) sont les trous entre ces portions.
        /// </summary>
        private static List<(float, float)> Segments(List<Bounds> walls, Side side)
        {
            var segments = new List<(float, float)>();
            foreach (var b in walls)
            {
                // Face du mur qui regarde dans le sens du côté.
                float face = side.alongX ? (side.direction > 0 ? b.max.z : b.min.z) : (side.direction > 0 ? b.max.x : b.min.x);
                if (Mathf.Abs(face - side.line) > 0.01f) continue;
                float a0 = Mathf.Max(side.alongX ? b.min.x : b.min.z, side.start);
                float a1 = Mathf.Min(side.alongX ? b.max.x : b.max.z, side.end);
                if (a1 - a0 > 0.005f) segments.Add((a0, a1));
            }
            // Fusion des portions qui se touchent (ex. mur sud et ses morceaux autour de la porte).
            segments.Sort((p, q) => p.Item1.CompareTo(q.Item1));
            var merged = new List<(float, float)>();
            foreach (var sg in segments)
            {
                if (merged.Count > 0 && sg.Item1 <= merged[merged.Count - 1].Item2 + 0.002f)
                    merged[merged.Count - 1] = (merged[merged.Count - 1].Item1, Mathf.Max(merged[merged.Count - 1].Item2, sg.Item2));
                else merged.Add(sg);
            }
            return merged;
        }

        /// <summary>Découpe un panneau de façade autour des vitres qui traversent ce côté.</summary>
        private static List<(float, float, float, float)> CutHole(float a0, float a1, float h, Side side, List<Bounds> panes)
        {
            var rooms = new List<(float, float, float, float)>();
            float start = a0;
            foreach (var v in panes)
            {
                float lineV = side.alongX ? v.center.z : v.center.x;
                if (Mathf.Abs(lineV - side.line) > 0.2f) continue;
                float v0 = side.alongX ? v.min.x : v.min.z, v1 = side.alongX ? v.max.x : v.max.z;
                if (v1 <= start || v0 >= a1) continue;
                rooms.Add((start, v0, 0f, h));
                rooms.Add((v0, v1, 0f, v.min.y));
                rooms.Add((v0, v1, v.max.y, h));
                start = v1;
            }
            rooms.Add((start, a1, 0f, h));
            rooms.RemoveAll(m => m.Item2 - m.Item1 < 0.005f || m.Item4 - m.Item3 < 0.005f);
            return rooms;
        }

        /// <summary>
        /// Plaque posée contre un côté, de a0 à a1 le long du côté, de y0 à y1, entre
        /// <paramref name="offset"/> et decalage + epaisseur devant la face.
        /// </summary>
        private static void Panel(string name, Transform parent, Side side, float a0, float a1, float y0, float y1, float offset, float thickness, Material material)
        {
            if (a1 - a0 < 0.005f) return;
            float p0 = side.line + side.direction * offset, p1 = side.line + side.direction * (offset + thickness);
            float lo = Mathf.Min(p0, p1), hi = Mathf.Max(p0, p1);
            var min = side.alongX ? new Vector3(a0, y0, lo) : new Vector3(lo, y0, a0);
            var max = side.alongX ? new Vector3(a1, y1, hi) : new Vector3(hi, y1, a1);
            Box(name, parent, min, max, material);
        }
    }
}
