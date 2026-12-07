using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Générateurs de la chambre : sol (parquet et tapis), murs (peinture et plinthes),
    /// placard, et mobilier de décor. Les meubles viennent surtout du pack Low Poly Furniture
    /// (IGS), complété par le Furniture Mega Pack (lit, tables de chevet).
    /// </summary>
    public static partial class ElementsBuilder
    {
        [MenuItem("AGL3D/Appartement/Chambre/Toute la chambre", priority = 0)]
        public static void CompleteBedroom() => EditApartment(Bedroom);

        private static void Bedroom(GameObject apartment)
        {
            BedroomFloor(apartment);
            BedroomWall(apartment);
            BedroomWardrobe(apartment);
            BedroomFurniture(apartment);
        }

        [MenuItem("AGL3D/Appartement/Chambre/Sol")] public static void BedroomFloor() => EditApartment(BedroomFloor);
        [MenuItem("AGL3D/Appartement/Chambre/Murs")] public static void BedroomWall() => EditApartment(BedroomWall);
        [MenuItem("AGL3D/Appartement/Chambre/Placard")] public static void BedroomWardrobe() => EditApartment(BedroomWardrobe);
        [MenuItem("AGL3D/Appartement/Chambre/Mobilier")] public static void BedroomFurniture() => EditApartment(BedroomFurniture);

        /* ------------------------------- Sol de la chambre ------------------------------- */

        /// <summary>
        /// Même principe que le sol du salon : un objet sans rendu porte la clé et un collider
        /// fin sur toute la pièce, avec le parquet et le tapis en enfants. Le parquet de la
        /// chambre est en chêne plus clair, lames posées dans l'autre sens (le long de x).
        /// </summary>
        private static void BedroomFloor(GameObject apartment)
        {
            var room = BedroomRoom(apartment.transform);
            float width = room.Width, depth = room.Depth;

            var wood = new[]
            {
                MakeMaterial("ParquetChambre_Clair", new Color(0.84f, 0.71f, 0.54f)),
                MakeMaterial("ParquetChambre_Moyen", new Color(0.80f, 0.67f, 0.50f)),
                MakeMaterial("ParquetChambre_Fonce", new Color(0.75f, 0.62f, 0.46f)),
            };
            var wool = MakeMaterial("TapisChambre_Fond", new Color(0.88f, 0.86f, 0.81f));
            var stripe = MakeMaterial("TapisChambre_Bande", new Color(0.36f, 0.45f, 0.42f));

            var root = new GameObject("SolChambre");

            // Lames de 12 cm le long de x, joints décalés d'une rangée à l'autre.
            const float thickness = 0.006f;
            float[] lengths = { 1.3f, 1.0f, 1.6f, 1.15f, 1.45f };
            Surface("Parquet", root.transform, "SolChambre", new TileLayout
            {
                u0 = -width / 2f, u1 = width / 2f, v0 = -depth / 2f, v1 = depth / 2f,
                row = 0.12f, joint = 0.001f, lengths = lengths, offset = 2, paletteStep = 5,
                first = (u, r) => u + 0.25f + lengths[r % lengths.Length] * ((r * 0.41f) % 1f),
            }, wood, (x0, x1, z0, z1) => (new Vector3(x0, 0f, z0), new Vector3(x1, thickness, z1)));

            // Tapis écru à deux bandes vertes, au pied du lit, entre le bureau et l'armoire.
            var tRug = Group("Tapis", root.transform);
            tRug.localPosition = new Vector3(-0.55f, thickness, 0f);
            const float tl = 1.1f, tp = 1.3f;
            Box("Fond", tRug, new Vector3(-tl / 2f, 0f, -tp / 2f), new Vector3(tl / 2f, 0.01f, tp / 2f), wool);
            foreach (float zb in new[] { -tp / 2f + 0.12f, tp / 2f - 0.2f })
                Box(zb < 0 ? "Bande_Sud" : "Bande_Nord", tRug, new Vector3(-tl / 2f + 0.06f, 0.01f, zb), new Vector3(tl / 2f - 0.06f, 0.013f, zb + 0.08f), stripe);

            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, thickness / 2f, 0f);
            collider.size = new Vector3(width, thickness + 0.004f, depth);

            Element(apartment, root, "chambre.sol", room.Center, Quaternion.identity);
        }

        /* ------------------------------- Murs de la chambre ------------------------------- */

        /// <summary>
        /// L'élément « mur de la chambre » est la peinture des quatre faces intérieures : des
        /// panneaux fins posés contre les murs, avec des plinthes blanches. Au survol, toute la
        /// peinture de la chambre s'illumine, sans toucher les murs partagés avec le salon et la
        /// cuisine. Le premier collider (racine) est celui du mur nord, où sont le tableau et la
        /// prise : le repère et le focus caméra s'y placent.
        /// </summary>
        private static void BedroomWall(GameObject apartment)
        {
            var room = BedroomRoom(apartment.transform);
            var existingPainting = apartment.transform.Find("Elements/chambre/chambre.mur/Decor");
            float xDecor = existingPainting != null
                ? apartment.transform.InverseTransformPoint(existingPainting.position).x
                : CurrentPosition(apartment, "chambre", "chambre.mur").x;

            var paint = MakeMaterial("MurChambre_Peinture", new Color(0.72f, 0.78f, 0.71f), 0.05f);
            // Mur d'accent derrière la tête de lit (est) : vert sapin, de la même famille que le sauge.
            var accent = MakeMaterial("MurChambre_Accent", new Color(0.29f, 0.42f, 0.38f), 0.05f);
            var baseboard = MakeMaterial("MurChambre_Plinthe", new Color(0.90f, 0.90f, 0.87f), 0.1f);

            // Repère de la racine = repère de l'appartement : les panneaux suivent les murs.
            var root = new GameObject("MurChambre");
            const float e = 0.008f;                 // épaisseur de la peinture
            const float hp = 0.07f, th = 0.012f;    // hauteur et épaisseur des plinthes
            float h = WallHeight;
            float x0 = room.xMin, x1 = room.xMax, z0 = room.zMin, z1 = room.zMax;

            // (nom, min, max, plinthe min, plinthe max) ; nord et sud couvrent les coins.
            var panels = new List<(string, Vector3, Vector3, Vector3, Vector3)>
            {
                ("Nord", new Vector3(x0, 0f, z1 - e), new Vector3(x1, h, z1), new Vector3(x0, 0f, z1 - e - th), new Vector3(x1, hp, z1 - e)),
                ("Est", new Vector3(x1 - e, 0f, z0 + e), new Vector3(x1, h, z1 - e), new Vector3(x1 - e - th, 0f, z0 + e + th), new Vector3(x1 - e, hp, z1 - e - th)),
                ("Sud", new Vector3(x0, 0f, z0), new Vector3(x1, h, z0 + e), new Vector3(x0, 0f, z0 + e), new Vector3(x1, hp, z0 + e + th)),
                ("Ouest_Sud", new Vector3(x0, 0f, z0 + e), new Vector3(x0 + e, h, room.zDoorLow), new Vector3(x0 + e, 0f, z0 + e + th), new Vector3(x0 + e + th, hp, room.zDoorLow)),
                ("Ouest_Nord", new Vector3(x0, 0f, room.zDoorHigh), new Vector3(x0 + e, h, z1 - e), new Vector3(x0 + e, 0f, room.zDoorHigh), new Vector3(x0 + e + th, hp, z1 - e - th)),
            };

            Transform north = null;
            foreach (var (name, min, max, pMin, pMax) in panels)
            {
                var panel = Box("Peinture_" + name, root.transform, min, max, name == "Est" ? accent : paint);
                Box("Plinthe_" + name, root.transform, pMin, pMax, baseboard);
                if (name == "Nord") { north = panel; continue; }
                // Les autres panneaux se cliquent aussi (collider enfant, remonté au parent).
                panel.gameObject.AddComponent<BoxCollider>();
            }

            // Collider de la racine sur la peinture du mur nord.
            var collider = root.AddComponent<BoxCollider>();
            collider.center = north.localPosition;
            collider.size = new Vector3(x1 - x0, h, e);

            // Tableau (pack Low Poly Furniture) et prise sur le mur nord, côté lit.
            var tDecor = Group("Decor", root.transform);
            tDecor.localPosition = new Vector3(xDecor, 0f, z1 - e);
            tDecor.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Painting(tDecor, 0.42f, 0.74f);
            Socket(tDecor, 0.45f, 0.22f);

            Element(apartment, root, "chambre.mur", Vector3.zero, Quaternion.identity);
        }

        /* ---------------------------------- Placard ---------------------------------- */

        /// <summary>
        /// Armoire du pack Low Poly Furniture contre le mur nord, à l'emplacement du plan.
        /// Comme la porte d'entrée, elle s'arrête sous la coupe des murs : seule la hauteur est
        /// réduite, pour garder une largeur et une profondeur d'armoire.
        /// </summary>
        private static void BedroomWardrobe(GameObject apartment)
        {
            var room = BedroomRoom(apartment.transform);
            var countertop = CurrentPosition(apartment, "chambre", "chambre.placard");

            var root = new GameObject("Placard");
            var template = InstancePack("SM_Wardrobe_9", root.transform);
            FitTo(template, root.transform, width: 1.4f, height: WallHeight - 0.05f, depth: 0.45f);
            AddCollider(root);

            // Dos au mur nord, à 1 cm de la peinture.
            Element(apartment, root, "chambre.placard", new Vector3(countertop.x, 0f, room.zMax - 0.02f), Quaternion.Euler(0f, 180f, 0f));
        }

        /* ------------------------------ Mobilier de décor ------------------------------ */

        /// <summary>
        /// Lit double tête contre le mur est, deux tables de chevet avec lampe, bureau et chaise
        /// contre la cloison de la cuisine, avec un ordinateur et une plante.
        /// </summary>
        private static void BedroomFurniture(GameObject apartment)
        {
            var room = BedroomRoom(apartment.transform);
            const float slack = 0.02f;   // espace entre un meuble et la peinture du mur

            // Lit (Furniture Mega Pack) : tête de lit en z = 0, pied vers +z.
            var bed = Decor("Chambre/Lit", root =>
            {
                var m = InstanceMega("Beds/Bed02", root);
                ScaleToWidth(m, root, 1.6f);
                AlignTo(m, root);
            });
            float zBed = room.Center.z;
            PlaceDecor(apartment, "Chambre_Lit", bed, new Vector3(room.xMax - slack, 0f, zBed), Quaternion.Euler(0f, -90f, 0f));
            const float halfBed = 0.8f;

            // Tables de chevet (Mega Pack) avec une lampe du pack Low Poly Furniture.
            var nightstand = Decor("Chambre/Chevet", root =>
            {
                var m = InstanceMega("Drawers/Drawer06", root);
                ScaleToWidth(m, root, 0.36f);
                AlignTo(m, root);
                float above = LocalLimits(m, root).max.y;
                var lamp = InstancePack("SM_lamp_5", root);
                ScaleToHeight(lamp, root, 0.4f);
                CenterOn(lamp, root);
                var ll = LocalLimits(lamp, root);
                lamp.localPosition += new Vector3(0f, above, LocalLimits(m, root).center.z - ll.center.z);
            });
            const float halfNightstand = 0.18f;
            foreach (var (name, sign) in new[] { ("Chambre_Chevet_Nord", 1f), ("Chambre_Chevet_Sud", -1f) })
            {
                float z = zBed + sign * (halfBed + 0.01f + halfNightstand);
                PlaceDecor(apartment, name, nightstand, new Vector3(room.xMax - slack, 0f, z), Quaternion.Euler(0f, -90f, 0f));
            }

            // Bureau et chaise (pack Low Poly Furniture) contre la cloison de la cuisine.
            var desk = Decor("Chambre/Bureau", root =>
            {
                var table = InstancePack("SM_Computer_desk_7", root);
                FitTo(table, root, width: 1.1f, height: 0.75f, depth: 0.55f);
                var chair = InstancePack("SM_Chair_13", root);
                chair.localRotation = Quaternion.Euler(0f, 180f, 0f);
                ScaleToHeight(chair, root, 0.88f);
                CenterOn(chair, root);
                var lc = LocalLimits(chair, root);
                // La chaise est à moitié glissée sous le bureau.
                chair.localPosition += new Vector3(0.15f, 0f, 0.42f - lc.min.z);
                // Plante en pot au bout du bureau.
                float above = LocalLimits(table, root).max.y;
                var plant = InstancePack("SM_Pots_of_plant_9", root);
                plant.localScale = Vector3.one * 0.7f;
                CenterOn(plant, root);
                plant.localPosition += new Vector3(-0.4f, above, 0.2f);
                Computer(root, new Vector3(0.1f, above, 0f));
            });
            PlaceDecor(apartment, "Chambre_Bureau", desk, new Vector3(room.xMin + 1.15f, 0f, room.zMin + slack), Quaternion.identity);
        }

        /// <summary>
        /// Ordinateur en boîtes (aucun des deux packs n'en a) : écran sur pied, clavier et
        /// souris. <paramref name="origin"/> est le milieu du bord arrière du plateau ; l'écran
        /// regarde +z. Le haut de l'écran reste sous la coupe des murs.
        /// </summary>
        private static void Computer(Transform parent, Vector3 origin)
        {
            var casing = MakeMaterial("Ordi_Boitier", new Color(0.14f, 0.14f, 0.15f), 0.3f);
            var slab = MakeMaterial("Ordi_Ecran", new Color(0.10f, 0.15f, 0.21f), 0.6f);
            var keys = MakeMaterial("Ordi_Clavier", new Color(0.84f, 0.84f, 0.82f), 0.2f);

            var o = Group("Ordinateur", parent);
            o.localPosition = origin;
            // Pied : socle plat et colonne.
            Box("Socle", o, new Vector3(-0.1f, 0f, 0.06f), new Vector3(0.1f, 0.012f, 0.2f), casing);
            Box("Colonne", o, new Vector3(-0.025f, 0.012f, 0.09f), new Vector3(0.025f, 0.16f, 0.12f), casing);
            // Écran : coque sombre et dalle légèrement en avant.
            const float bottom = 0.11f, top = 0.4f, half = 0.27f;
            Box("Coque", o, new Vector3(-half, bottom, 0.12f), new Vector3(half, top, 0.145f), casing);
            Box("Dalle", o, new Vector3(-half + 0.012f, bottom + 0.012f, 0.145f), new Vector3(half - 0.012f, top - 0.012f, 0.149f), slab);
            // Clavier et souris devant l'écran.
            Box("Clavier", o, new Vector3(-0.21f, 0f, 0.27f), new Vector3(0.21f, 0.02f, 0.4f), keys);
            Box("Souris", o, new Vector3(0.29f, 0f, 0.3f), new Vector3(0.35f, 0.022f, 0.39f), keys);
        }
    }
}
