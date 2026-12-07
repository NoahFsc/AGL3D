using UnityEditor;
using UnityEngine;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Générateurs de la cuisine : carrelage au sol, crédence, évier, plan de travail et mobilier.
    /// Les meubles viennent de la cuisine modulaire du Furniture Mega Pack (meubles bleu marine
    /// à plan blanc, assortis aux murs bleu-gris). La peinture et les plinthes des murs sont
    /// posées par l'habillage (menu AGL3D > Appartement > Murs).
    ///
    /// La cuisine est alignée contre le mur est, du nord au sud : réfrigérateur, évier
    /// (cuisine.evier), puis plan de travail avec plaque et micro-ondes (cuisine.plan-de-travail),
    /// posés dos au mur est (-90°).
    /// </summary>
    public static partial class ElementsBuilder
    {
        /// <summary>Hauteur du plan de travail, en mètres.</summary>
        private const float CountertopHeight = 0.86f;
        /// <summary>Profondeur des meubles bas.</summary>
        private const float CabinetDepth = 0.56f;
        /// <summary>Espace entre un meuble et le mur peint (peinture et plinthe comprises).</summary>
        private const float KitchenWallGap = 0.025f;

        /// <summary>
        /// Découpage du mur est, du nord au sud : (début, fin) en z de chaque meuble. Les mêmes
        /// valeurs servent au placement des meubles et à la crédence.
        /// </summary>
        private struct KitchenRow
        {
            public float x;                       // dos des meubles, contre le mur est
            public float fridgeNorth, fridgeSouth;
            public float sinkNorth, sinkSouth;
            public float countertopNorth, countertopSouth;
        }

        private static KitchenRow Row(Room room)
        {
            const float fridge = 0.63f, sink = 0.79f, slack = 0.01f;
            var r = new KitchenRow { x = room.xMax - KitchenWallGap };
            r.fridgeNorth = room.zMax - KitchenWallGap;
            r.fridgeSouth = r.fridgeNorth - fridge;
            r.sinkNorth = r.fridgeSouth - slack;
            r.sinkSouth = r.sinkNorth - sink;
            r.countertopNorth = r.sinkSouth - slack;
            r.countertopSouth = room.zMin + KitchenWallGap;
            return r;
        }

        [MenuItem("AGL3D/Appartement/Cuisine/Toute la cuisine", priority = 0)]
        public static void CompleteKitchen() => EditApartment(Kitchen);

        private static void Kitchen(GameObject apartment)
        {
            KitchenFloor(apartment);
            KitchenSink(apartment);
            KitchenCountertop(apartment);
            KitchenFurniture(apartment);
            KitchenView(apartment);
        }

        [MenuItem("AGL3D/Appartement/Cuisine/Vue de la caméra")] public static void KitchenView() => EditApartment(KitchenView);
        [MenuItem("AGL3D/Appartement/Cuisine/Sol (carrelage)")] public static void KitchenFloor() => EditApartment(KitchenFloor);
        [MenuItem("AGL3D/Appartement/Cuisine/Évier")] public static void KitchenSink() => EditApartment(KitchenSink);
        [MenuItem("AGL3D/Appartement/Cuisine/Plan de travail")] public static void KitchenCountertop() => EditApartment(KitchenCountertop);
        [MenuItem("AGL3D/Appartement/Cuisine/Mobilier")] public static void KitchenFurniture() => EditApartment(KitchenFurniture);

        /// <summary>
        /// Vue de la caméra pour le bouton Cuisine : depuis l'ouest (la porte du salon), face aux
        /// meubles du mur est, avec la table au premier plan.
        /// </summary>
        private static void KitchenView(GameObject apartment)
        {
            var room = KitchenRoom(apartment.transform);
            var view = apartment.transform.Find("Vues/Vue_cuisine");
            view.position = apartment.transform.TransformPoint(new Vector3(room.xMax - 1.3f, 0.4f, (room.zMin + room.zMax) / 2f));

            var so = new SerializedObject(view.GetComponent<CameraView>());
            so.FindProperty("distance").floatValue = 4.2f;
            so.FindProperty("yaw").floatValue = 90f;
            so.FindProperty("pitch").floatValue = 55f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /* ------------------------------- Sol de la cuisine ------------------------------- */

        /// <summary>
        /// Carrelage de 30 cm en damier doux (deux tons de grès clair) sur un fond couleur joint :
        /// les carreaux, un peu plus petits que la grille, laissent voir les joints. La cuisine
        /// n'a pas d'élément « sol » : le carrelage est du décor, sans collider.
        /// Avec la crédence, petits carreaux blancs posés en quinconce sur le mur est, au-dessus
        /// de l'évier et du plan de travail, sous la coupe des murs.
        /// </summary>
        private static void KitchenFloor(GameObject apartment)
        {
            var room = KitchenRoom(apartment.transform);

            var tiles = new[]
            {
                MakeMaterial("CarrelageCuisine_Clair", new Color(0.90f, 0.88f, 0.84f), 0.35f),
                MakeMaterial("CarrelageCuisine_Fonce", new Color(0.80f, 0.77f, 0.72f), 0.35f),
            };
            var joint = MakeMaterial("CarrelageCuisine_Joint", new Color(0.62f, 0.61f, 0.58f), 0.05f);

            // Repère de la racine = repère de l'appartement.
            var root = new GameObject("SolCuisine");
            const float tile = 0.3f, thickness = 0.006f;
            Box("Joints", root.transform, new Vector3(room.xMin, 0f, room.zMin), new Vector3(room.xMax, 0.004f, room.zMax), joint);
            // Rangées le long de x, carreaux le long de z, en damier.
            Surface("Carrelage", root.transform, "Decor/Cuisine", new TileLayout
            {
                u0 = room.zMin, u1 = room.zMax, v0 = room.xMin, v1 = room.xMax,
                row = tile, joint = 0.002f, lengths = new[] { tile }, offset = 0, paletteStep = 1,
                first = (u, r) => u + tile,
            }, tiles, (z0, z1, x0, x1) => (new Vector3(x0, 0f, z0), new Vector3(x1, thickness, z1)));

            // Crédence : rangées de carreaux de 15 × 7,5 cm, décalées d'un demi-carreau une rangée sur deux.
            var row = Row(room);
            var white = new[]
            {
                MakeMaterial("Credence_Carreau", new Color(0.95f, 0.95f, 0.93f), 0.6f),
                MakeMaterial("Credence_Carreau_Nuance", new Color(0.91f, 0.92f, 0.91f), 0.6f),
            };
            var backsplashJoint = MakeMaterial("Credence_Joint", new Color(0.78f, 0.78f, 0.76f), 0.05f);
            const float paint = 0.008f, tileW = 0.15f, tileH = 0.075f, th = 0.006f;
            float xWall = room.xMax - paint;
            float bottom = CountertopHeight, top = WallHeight - 0.04f;
            Box("Credence_Joints", root.transform, new Vector3(xWall - 0.003f, bottom, row.countertopSouth), new Vector3(xWall, top, row.sinkNorth), backsplashJoint);
            Surface("Credence", root.transform, "Decor/Cuisine", new TileLayout
            {
                u0 = row.countertopSouth, u1 = row.sinkNorth, v0 = bottom, v1 = top,
                row = tileH, joint = 0.0015f, lengths = new[] { tileW }, offset = 0, paletteStep = 1,
                first = (u, r) => u - (r % 2) * tileW / 2f + tileW,
            }, white, (z0, z1, y0, y1) => (new Vector3(xWall - 0.003f - th, y0, z0), new Vector3(xWall - 0.003f, y1, z1)));

            var prefab = Save(root, "Decor/Cuisine/SolCuisine", "SolCuisine");
            PlaceDecor(apartment, "Cuisine_Sol", prefab, Vector3.zero, Quaternion.identity);
        }

        /* ------------------------------------ Évier ------------------------------------ */

        /// <summary>
        /// Meuble évier à deux portes (Mega Pack), avec le bac en inox et le robinet du modèle
        /// Sink03 encastrés dans son plan. Élément cuisine.evier, entre le réfrigérateur et le
        /// plan de travail.
        /// </summary>
        private static void KitchenSink(GameObject apartment)
        {
            var row = Row(KitchenRoom(apartment.transform));

            var root = new GameObject("Evier");
            var cabinet = InstanceMega("Kitchen/CabinetA_Sink", root.transform);
            FitTo(cabinet, root.transform, width: row.sinkNorth - row.sinkSouth, height: CountertopHeight, depth: CabinetDepth);

            // Bac et robinet : leur origine est au niveau du rebord du bac.
            var lm = LocalLimits(root.transform, root.transform);
            var bac = InstanceMega("Kitchen/Sink03", root.transform);
            bac.localScale = Vector3.one * (CountertopHeight / 2.02f);
            var lb = LocalLimits(bac, root.transform);
            bac.localPosition = new Vector3(-lb.center.x, lm.max.y + 0.002f, lm.center.z - lb.center.z + 0.02f);

            AddCollider(root);
            Element(apartment, root, "cuisine.evier",
                new Vector3(row.x, 0f, (row.sinkNorth + row.sinkSouth) / 2f), Quaternion.Euler(0f, -90f, 0f));
        }

        /* ------------------------------- Plan de travail ------------------------------- */

        /// <summary>
        /// Deux meubles bas (une porte et un tiroir, puis trois tiroirs) dans l'angle sud-est,
        /// avec la plaque de cuisson et le micro-ondes posés dessus. Élément
        /// cuisine.plan-de-travail.
        /// </summary>
        private static void KitchenCountertop(GameObject apartment)
        {
            var row = Row(KitchenRoom(apartment.transform));
            float width = row.countertopNorth - row.countertopSouth;
            float half = width / 2f;

            var root = new GameObject("PlanDeTravail");
            // x local = le long du mur, vers le nord une fois posé : le meuble à porte est côté
            // évier, celui à tiroirs dans l'angle.
            var door = BaseCabinet("CabinetA04", root.transform, half, half / 2f);
            BaseCabinet("CabinetA03", root.transform, half, -half / 2f);

            float above = LocalLimits(door, root.transform).max.y;
            float middle = CabinetDepth / 2f;

            // Plaque de cuisson sur le meuble à porte.
            var plate = InstanceMega("Kitchen/GasStove04", root.transform);
            ScaleToWidth(plate, root.transform, 0.36f);
            var lp = LocalLimits(plate, root.transform);
            plate.localPosition += new Vector3(half / 2f - lp.center.x, above - lp.min.y, middle - lp.center.z);

            // Micro-ondes sur le meuble à tiroirs, contre la crédence.
            var microwave = InstanceMega("Kitchen/MicrowaveOven04", root.transform);
            ScaleToWidth(microwave, root.transform, 0.4f);
            var lmo = LocalLimits(microwave, root.transform);
            microwave.localPosition += new Vector3(-half / 2f - lmo.center.x, above - lmo.min.y, 0.03f - lmo.min.z);

            AddCollider(root);
            Element(apartment, root, "cuisine.plan-de-travail",
                new Vector3(row.x, 0f, (row.countertopNorth + row.countertopSouth) / 2f), Quaternion.Euler(0f, -90f, 0f));
        }

        /// <summary>Meuble bas du Mega Pack, mis à la largeur voulue et centré en <paramref name="x"/>.</summary>
        private static Transform BaseCabinet(string template, Transform root, float width, float x)
        {
            var m = InstanceMega("Kitchen/" + template, root);
            FitTo(m, root, width: width - 0.004f, height: CountertopHeight, depth: CabinetDepth);
            // Ajuster a emballé le modèle dans un groupe : c'est le groupe qu'on décale.
            var group = m.parent;
            group.localPosition += new Vector3(x, 0f, 0f);
            return group;
        }

        /* ------------------------------ Mobilier de décor ------------------------------ */

        /// <summary>
        /// Réfrigérateur dans l'angle nord-est, table carrée et deux chaises au milieu de la
        /// pièce, hors du passage de la porte, avec une corbeille de fruits.
        /// </summary>
        private static void KitchenFurniture(GameObject apartment)
        {
            var room = KitchenRoom(apartment.transform);
            var row = Row(room);

            // Réfrigérateur blanc, sous la coupe des murs.
            var fridge = Decor("Cuisine/Refrigerateur", root =>
            {
                var m = InstanceMega("Kitchen/Refrigerator07", root);
                FitTo(m, root, width: row.fridgeNorth - row.fridgeSouth, height: WallHeight - 0.08f, depth: 0.6f);
            });
            PlaceDecor(apartment, "Cuisine_Refrigerateur", fridge,
                new Vector3(row.x, 0f, (row.fridgeNorth + row.fridgeSouth) / 2f), Quaternion.Euler(0f, -90f, 0f));

            // Table carrée de 75 cm et deux chaises, de part et d'autre (nord et sud).
            var table = Decor("Cuisine/Table", root =>
            {
                var t = InstanceMega("Tables/Table02", root, heading: null);
                ScaleToHeight(t, root, 0.74f);
                CenterOn(t, root);
                float above = LocalLimits(t, root).max.y;
                foreach (var (name, sign) in new[] { ("Chaise_Nord", 1f), ("Chaise_Sud", -1f) })
                {
                    // La chaise nord garde l'orientation du modèle (vers -z) : elle regarde la table.
                    var c = InstanceMega("Chairs/Chair01", root, heading: sign > 0f ? 0f : 180f);
                    c.name = name;
                    ScaleToHeight(c, root, 0.86f);
                    CenterOn(c, root);
                    c.localPosition += new Vector3(0f, 0f, sign * 0.5f);
                }
                var fruits = InstancePack("SM_Fruit_Bowl", root);
                ScaleToWidth(fruits, root, 0.26f);
                CenterOn(fruits, root);
                fruits.localPosition += new Vector3(0.08f, above, -0.05f);
            });
            // Au milieu de la pièce, entre la porte (ouest) et la cuisine (est).
            float xTable = (room.xMin + row.x - CabinetDepth) / 2f + 0.2f;
            float zTable = (room.zMin + room.zMax) / 2f;
            PlaceDecor(apartment, "Cuisine_Table", table, new Vector3(xTable, 0f, zTable), Quaternion.identity);
        }
    }
}
