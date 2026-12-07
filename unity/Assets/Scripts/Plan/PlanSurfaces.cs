using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AGL3D
{
    /// <summary>
    /// Lames de parquet et carreaux des sols construits, générés à l'exécution à l'échelle des
    /// sols de la démo (mêmes calepinages que les générateurs de l'Éditeur). Toute la surface
    /// tient en un maillage, un sous-maillage par teinte.
    /// </summary>
    public static class PlanSurfaces
    {
        /// <summary>Épaisseur des lames et des carreaux, posés sur y = 0.</summary>
        public const float Thickness = 0.006f;

        /// <summary>
        /// Pose de lames ou de carreaux sur un rectangle, en coordonnées (u, v) : les rangées, de
        /// largeur <see cref="Row"/>, se suivent en v ; dans chaque rangée, les pièces se suivent
        /// en u, coupées au bord.
        /// </summary>
        private struct Layout
        {
            public float U0, U1, V0, V1;
            public float Row;
            /// <summary>Retrait de chaque bord d'une pièce : la moitié du joint.</summary>
            public float Joint;
            /// <summary>Longueurs successives des pièces, reprises en boucle.</summary>
            public float[] Lengths;
            /// <summary>Fin de la première pièce de la rangée r, qui commence en u.</summary>
            public System.Func<float, int, float> First;
            /// <summary>La rangée r reprend les longueurs à partir de la pièce r × Offset.</summary>
            public int Offset;
            /// <summary>Teinte de la pièce i de la rangée r : (r × PaletteStep + i) modulo le nombre de teintes.</summary>
            public int PaletteStep;
        }

        /// <summary>
        /// Maillage du revêtement sur le rectangle [xMin, xMax] × [zMin, zMax] (repère du sol),
        /// ou null pour un revêtement uni.
        /// </summary>
        public static Mesh Floor(PlanCatalog.Pattern pattern, float xMin, float xMax, float zMin, float zMax, int palettes)
        {
            if (palettes <= 0) return null;
            Layout layout;
            bool alongZ;
            switch (pattern)
            {
                case PlanCatalog.Pattern.LivingRoomPlanks:
                {
                    // Lames de 14 cm le long de z, joints décalés, comme le salon.
                    float[] lengths = { 1.2f, 0.9f, 1.5f, 1.1f, 1.35f };
                    layout = new Layout
                    {
                        Row = 0.14f, Joint = 0.001f, Lengths = lengths, Offset = 3, PaletteStep = 7,
                        First = (u, r) =>
                        {
                            float start = lengths[r % lengths.Length] * ((r * 0.37f) % 1f);
                            return u + (start > 0.2f ? start : lengths[r * 3 % lengths.Length]);
                        },
                    };
                    alongZ = true;
                    break;
                }
                case PlanCatalog.Pattern.BedroomPlanks:
                {
                    // Lames de 12 cm le long de x, comme la chambre.
                    float[] lengths = { 1.3f, 1.0f, 1.6f, 1.15f, 1.45f };
                    layout = new Layout
                    {
                        Row = 0.12f, Joint = 0.001f, Lengths = lengths, Offset = 2, PaletteStep = 5,
                        First = (u, r) => u + 0.25f + lengths[r % lengths.Length] * ((r * 0.41f) % 1f),
                    };
                    alongZ = false;
                    break;
                }
                case PlanCatalog.Pattern.Tiles:
                {
                    // Carreaux de 30 cm en damier, joints de 2 mm, comme la cuisine.
                    const float tile = 0.3f;
                    layout = new Layout
                    {
                        Row = tile, Joint = 0.002f, Lengths = new[] { tile }, Offset = 0, PaletteStep = 1,
                        First = (u, r) => u + tile,
                    };
                    alongZ = true;
                    break;
                }
                default:
                    return null;
            }

            if (alongZ)
            {
                layout.U0 = zMin; layout.U1 = zMax; layout.V0 = xMin; layout.V1 = xMax;
            }
            else
            {
                layout.U0 = xMin; layout.U1 = xMax; layout.V0 = zMin; layout.V1 = zMax;
            }

            var boxes = new List<(Vector3 min, Vector3 max, int palette)>();
            foreach (var (u0, u1, v0, v1, palette) in Lay(layout, palettes))
            {
                boxes.Add(alongZ
                    ? (new Vector3(v0, 0f, u0), new Vector3(v1, Thickness, u1), palette)
                    : (new Vector3(u0, 0f, v0), new Vector3(u1, Thickness, v1), palette));
            }
            return Boxes(boxes, palettes);
        }

        /// <summary>Pièces du calepinage : (u0, u1, v0, v1), joints retirés, et numéro de teinte.</summary>
        private static List<(float u0, float u1, float v0, float v1, int palette)> Lay(Layout c, int palettes)
        {
            var pieces = new List<(float, float, float, float, int)>();
            int r = 0;
            for (float v = c.V0; v < c.V1 - 0.01f; v += c.Row, r++)
            {
                float v1 = Mathf.Min(v + c.Row, c.V1);
                float u = c.U0;
                int i = r * c.Offset;
                float end = c.First(u, r);
                while (u < c.U1 - 0.01f)
                {
                    end = Mathf.Min(end, c.U1);
                    pieces.Add((u + c.Joint, end - c.Joint, v + c.Joint, v1 - c.Joint, (r * c.PaletteStep + i) % palettes));
                    u = end;
                    i++;
                    end = u + c.Lengths[i % c.Lengths.Length];
                }
            }
            return pieces;
        }

        /// <summary>Maillage fait de boîtes sans face du dessous, une teinte par sous-maillage.</summary>
        private static Mesh Boxes(List<(Vector3 min, Vector3 max, int palette)> boxes, int palettes)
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
                var t = byPalette[palette];
                Face(t, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up);
                Face(t, new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(min.x, max.y, min.z), Vector3.back);
                Face(t, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.forward);
                Face(t, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.left);
                Face(t, new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.right);
            }

            var mesh = new Mesh { name = "Revetement" };
            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.subMeshCount = palettes;
            for (int i = 0; i < palettes; i++) mesh.SetTriangles(byPalette[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
