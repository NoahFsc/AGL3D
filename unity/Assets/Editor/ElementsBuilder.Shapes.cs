using System.Collections.Generic;
using UnityEditor;
using EditorMeshUtility = UnityEditor.ProBuilder.EditorMeshUtility;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.Rendering;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Formes communes aux générateurs : boîtes et cylindres ProBuilder (et l'enregistrement de
    /// leurs maillages), surfaces de lames ou de carreaux (parquets, carrelage, crédence), modèles
    /// des packs de l'Asset Store, matériaux.
    /// </summary>
    public static partial class ElementsBuilder
    {
        /* ------------------------------ Modèles des packs ------------------------------ */

        private const string PackDir = "Assets/LowPolyFurniturePackFree/Mesh";
        private const string MegaPackDir = "Assets/Furniture Mega Pack/Prefabs";

        /// <summary>Instance d'un modèle du pack Low Poly Furniture (prefab imbriqué), sans collider.</summary>
        private static Transform InstancePack(string name, Transform parent) =>
            InstancePrefab($"{PackDir}/{name}.prefab", "Low Poly Furniture Pack Free", parent);

        /// <summary>
        /// Instance d'un modèle du Furniture Mega Pack (ex. « Kitchen/Sink03 »), sans collider. Les
        /// modèles du pack regardent vers -z : par défaut, ils sont tournés de 180° pour suivre la
        /// convention des prefabs (dos en z = 0, façade vers +z). <paramref name="heading"/> donne une
        /// autre rotation, ou null pour garder celle du modèle.
        /// </summary>
        private static Transform InstanceMega(string template, Transform parent, float? heading = 180f)
        {
            var instance = InstancePrefab($"{MegaPackDir}/{template}.prefab", "Furniture Mega Pack - Free", parent);
            if (heading.HasValue) instance.localRotation = Quaternion.Euler(0f, heading.Value, 0f);
            return instance;
        }

        /// <summary>Instance d'un prefab d'un pack de l'Asset Store (prefab imbriqué), sans collider.</summary>
        private static Transform InstancePrefab(string path, string pack, Transform parent)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (source == null)
                throw new System.IO.FileNotFoundException($"Modèle « {path} » introuvable : importez le pack {pack} (voir le README).");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
            foreach (var c in instance.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            return instance.transform;
        }

        /* ------------------------------ Boîtes et cylindres ------------------------------ */

        /// <summary>Boîte entre deux coins, dans le repère de <paramref name="parent"/>.</summary>
        private static Transform Box(string name, Transform parent, Vector3 min, Vector3 max, Material material)
        {
            var pb = ShapeGenerator.GenerateCube(PivotLocation.Center, max - min);
            pb.gameObject.name = name;
            pb.transform.SetParent(parent, false);
            pb.transform.localPosition = (min + max) / 2f;
            pb.GetComponent<MeshRenderer>().sharedMaterial = material;
            var box = pb.transform;
            FinishMesh(pb);
            return box;
        }

        /// <summary>
        /// Cylindre à faces plates (effet low poly) entre deux points, dans le repère de
        /// <paramref name="parent"/>. <paramref name="sides"/> est arrondi au nombre pair.
        /// </summary>
        private static void Cylinder(string name, Transform parent, Vector3 start, Vector3 end, float radius, int sides, Material material)
        {
            var axis = end - start;
            var pb = ShapeGenerator.GenerateCylinder(PivotLocation.Center, sides, radius, axis.magnitude, 0, -1);
            pb.gameObject.name = name;
            pb.transform.SetParent(parent, false);
            pb.transform.localPosition = (start + end) / 2f;
            pb.transform.localRotation = Quaternion.FromToRotation(Vector3.up, axis.normalized);
            pb.GetComponent<MeshRenderer>().sharedMaterial = material;
            FinishMesh(pb);
        }

        /// <summary>Maillages des boîtes et cylindres construits, en attente d'enregistrement (SaveMeshes).</summary>
        private static readonly List<MeshFilter> pendingMeshes = new List<MeshFilter>();

        /// <summary>
        /// Construit le maillage, retire les colliders (celui de la racine suffit) et vérifie les
        /// normales. Le composant ProBuilderMesh est retiré : le maillage devient un maillage Unity
        /// ordinaire, enregistré en .asset avec le prefab.
        /// </summary>
        private static void FinishMesh(ProBuilderMesh pb)
        {
            pb.ToMesh();
            pb.Refresh();
            foreach (var c in pb.GetComponents<Collider>()) Object.DestroyImmediate(c);
            var mf = pb.GetComponent<MeshFilter>();
            foreach (var n in mf.sharedMesh.normals)
            {
                if (float.IsNaN(n.x) || float.IsNaN(n.y) || float.IsNaN(n.z) || n.sqrMagnitude < 0.5f)
                    throw new System.InvalidOperationException($"Normales invalides sur « {pb.name} » : forme trop petite, agrandissez-la ou utilisez une boîte.");
            }
            // Fusion des sommets confondus.
            EditorMeshUtility.Optimize(pb);
            pb.preserveMeshAssetOnDestroy = true;
            Object.DestroyImmediate(pb);
            pendingMeshes.Add(mf);
        }

        /// <summary>
        /// Enregistre dans <paramref name="path"/> (.asset) les maillages en attente des objets
        /// sous <paramref name="root"/>. Chaque maillage porte le chemin de son objet : quand on
        /// relance un générateur, les maillages existants sont mis à jour en place (mêmes
        /// identifiants, le prefab ne change que si la forme change) et ceux qui ne servent plus
        /// sont retirés.
        /// </summary>
        private static void SaveMeshes(string path, Transform root)
        {
            var added = pendingMeshes.FindAll(mf => mf != null && mf.transform.IsChildOf(root));
            pendingMeshes.RemoveAll(mf => mf == null || mf.transform.IsChildOf(root));
            var container = AssetDatabase.LoadMainAssetAtPath(path);
            if (added.Count == 0 && container == null) return;

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            if (container == null)
            {
                // Objet principal vide : les maillages sont des sous-objets, nommés par leur chemin.
                container = new Mesh { name = System.IO.Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(container, path);
            }
            var existingByName = new Dictionary<string, Mesh>();
            foreach (var o in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
                if (o is Mesh m) existingByName[m.name] = m;

            var names = new HashSet<string>();
            foreach (var mf in added)
            {
                var name = RelativePath(mf.transform, root);
                for (int i = 2; !names.Add(name); i++) name = $"{RelativePath(mf.transform, root)} ({i})";
                var mesh = mf.sharedMesh;
                mesh.name = name;
                if (existingByName.TryGetValue(name, out var old))
                {
                    EditorUtility.CopySerialized(mesh, old);
                    old.name = name;
                    Object.DestroyImmediate(mesh);
                    mf.sharedMesh = old;
                    existingByName.Remove(name);
                }
                else AssetDatabase.AddObjectToAsset(mesh, container);
            }
            foreach (var remaining in existingByName.Values)
            {
                AssetDatabase.RemoveObjectFromAsset(remaining);
                Object.DestroyImmediate(remaining);
            }
            EditorUtility.SetDirty(container);
        }

        private static string RelativePath(Transform item, Transform root)
        {
            var path = item.name;
            for (var t = item.parent; t != null && t != root; t = t.parent) path = t.name + "/" + path;
            return path;
        }

        /* ------------------------------ Lames et carreaux ------------------------------ */

        /// <summary>
        /// Pose de lames ou de carreaux sur un rectangle, en coordonnées (u, v) : les rangées, de
        /// largeur <see cref="row"/>, se suivent en v de v0 à v1 ; dans chaque rangée, les pièces
        /// se suivent en u de u0 à u1, coupées au bord.
        /// </summary>
        private struct TileLayout
        {
            public float u0, u1, v0, v1;
            /// <summary>Largeur d'une rangée.</summary>
            public float row;
            /// <summary>Retrait de chaque bord d'une pièce : la moitié du joint.</summary>
            public float joint;
            /// <summary>Longueurs successives des pièces, reprises en boucle.</summary>
            public float[] lengths;
            /// <summary>Fin de la première pièce de la rangée r, qui commence en u (décale les joints d'une rangée à l'autre).</summary>
            public System.Func<float, int, float> first;
            /// <summary>La rangée r reprend les longueurs à partir de la pièce r × decalage.</summary>
            public int offset;
            /// <summary>Teinte de la pièce i de la rangée r : (r × paletteStep + i) modulo le nombre de teintes.</summary>
            public int paletteStep;
        }

        /// <summary>Pièces du calepinage : (u0, u1, v0, v1), joints retirés, et numéro de teinte.</summary>
        private static List<(float u0, float u1, float v0, float v1, int palette)> LayTiles(TileLayout c, int palettes)
        {
            var rooms = new List<(float, float, float, float, int)>();
            int r = 0;
            for (float v = c.v0; v < c.v1 - 0.01f; v += c.row, r++)
            {
                float v1 = Mathf.Min(v + c.row, c.v1);
                float u = c.u0;
                int i = r * c.offset;
                float end = c.first(u, r);
                while (u < c.u1 - 0.01f)
                {
                    end = Mathf.Min(end, c.u1);
                    rooms.Add((u + c.joint, end - c.joint, v + c.joint, v1 - c.joint, (r * c.paletteStep + i) % palettes));
                    u = end;
                    i++;
                    end = u + c.lengths[i % c.lengths.Length];
                }
            }
            return rooms;
        }

        /// <summary>
        /// Surface de lames ou de carreaux en un seul objet, enregistrée dans
        /// Assets/Elements/dossier/nom.asset, une teinte par matériau. <paramref name="box"/> place
        /// chaque pièce (u0, u1, v0, v1) en volume : coins min et max dans le repère du parent.
        /// </summary>
        private static void Surface(string name, Transform parent, string folder, TileLayout c, Material[] palettes,
            System.Func<float, float, float, float, (Vector3, Vector3)> box)
        {
            var boxes = new List<(Vector3, Vector3, int)>();
            foreach (var (u0, u1, v0, v1, palette) in LayTiles(c, palettes.Length))
            {
                var (min, max) = box(u0, u1, v0, v1);
                boxes.Add((min, max, palette));
            }
            var surface = new GameObject(name);
            surface.transform.SetParent(parent, false);
            surface.AddComponent<MeshFilter>().sharedMesh = Planks(folder, name, boxes, palettes.Length);
            surface.AddComponent<MeshRenderer>().sharedMaterials = palettes;
        }

        /// <summary>
        /// Maillage unique fait de boîtes (sans face du dessous), une teinte par sous-maillage,
        /// enregistré dans Assets/Elements/dossier/nom.asset. Sert aux surfaces faites de
        /// nombreuses pièces, comme le parquet, pour ne pas multiplier les objets.
        /// </summary>
        private static Mesh Planks(string folder, string name, List<(Vector3 min, Vector3 max, int palette)> boxes, int palettes)
        {
            var vertices = new List<Vector3>();
            var byPalette = new List<int>[palettes];
            for (int i = 0; i < palettes; i++) byPalette[i] = new List<int>();

            void Face(List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) { (b, d) = (d, b); }
                int s0 = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                triangles.Add(s0); triangles.Add(s0 + 1); triangles.Add(s0 + 2);
                triangles.Add(s0); triangles.Add(s0 + 2); triangles.Add(s0 + 3);
            }

            foreach (var (min, max, palette) in boxes)
            {
                var triangles = byPalette[palette];
                Face(triangles, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up);
                Face(triangles, new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(min.x, max.y, min.z), Vector3.back);
                Face(triangles, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.forward);
                Face(triangles, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.left);
                Face(triangles, new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.right);
            }

            System.IO.Directory.CreateDirectory($"{Dir}/{folder}");
            var path = $"{Dir}/{folder}/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = name };
                AssetDatabase.CreateAsset(mesh, path);
            }
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.subMeshCount = palettes;
            for (int i = 0; i < palettes; i++) mesh.SetTriangles(byPalette[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /* ---------------------------------- Matériaux ---------------------------------- */

        private static Material MakeMaterial(string name, Color color, float smoothed = 0.15f)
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
            m.SetFloat("_Smoothness", smoothed);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
