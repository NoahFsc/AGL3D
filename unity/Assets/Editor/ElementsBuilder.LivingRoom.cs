using AGL3D.Bridge;
using UnityEditor;
using UnityEngine;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Générateurs du salon : porte d'entrée, compteurs d'eau et d'électricité, mur ouest, sol
    /// (parquet et tapis), et décor (canapé, fenêtre, coin télé, fauteuil, lampadaire, plante).
    /// </summary>
    public static partial class ElementsBuilder
    {
        [MenuItem("AGL3D/Appartement/Salon/Tout le salon", priority = 0)]
        public static void CompleteLivingRoom() => EditApartment(LivingRoom);

        private static void LivingRoom(GameObject apartment)
        {
            FrontDoor(apartment);
            WaterMeter(apartment);
            ElectricityMeter(apartment);
            WestWall(apartment);
            LivingRoomFloor(apartment);
            // Après le sol : le canapé se cale sur le tapis.
            Sofa(apartment);
            Window(apartment);
            // La table basse et le fauteuil se placent par rapport au canapé.
            LivingRoomFurniture(apartment);
        }

        [MenuItem("AGL3D/Appartement/Salon/Porte d'entrée")] public static void FrontDoor() => EditApartment(FrontDoor);
        [MenuItem("AGL3D/Appartement/Salon/Compteur d'eau")] public static void WaterMeter() => EditApartment(WaterMeter);
        [MenuItem("AGL3D/Appartement/Salon/Compteur d'électricité")] public static void ElectricityMeter() => EditApartment(ElectricityMeter);
        [MenuItem("AGL3D/Appartement/Salon/Mur ouest")] public static void WestWall() => EditApartment(WestWall);
        [MenuItem("AGL3D/Appartement/Salon/Sol")] public static void LivingRoomFloor() => EditApartment(LivingRoomFloor);
        [MenuItem("AGL3D/Appartement/Salon/Canapé")] public static void Sofa() => EditApartment(Sofa);
        [MenuItem("AGL3D/Appartement/Salon/Fenêtre")] public static void Window() => EditApartment(Window);
        [MenuItem("AGL3D/Appartement/Salon/Mobilier")] public static void LivingRoomFurniture() => EditApartment(LivingRoomFurniture);

        /* ------------------------------ Porte d'entrée ------------------------------ */

        private static void FrontDoor(GameObject apartment)
        {
            var walls = apartment.transform.Find("Murs");
            // L'ouverture de l'entrée est l'espace entre les deux morceaux du mur sud.
            var west = Limits(apartment.transform, walls.Find("Mur_Sud_Ouest"));
            var east = Limits(apartment.transform, walls.Find("Mur_Sud_Est"));
            var center = new Vector3((west.max.x + east.min.x) / 2f, 0f, west.center.z);

            // Cadre et battant du pack, réduits pour s'arrêter au sommet des murs (1,20 m).
            var root = new GameObject("PorteEntree");
            var frame = InstancePack("SM_Frame_Door_5", root.transform);
            float scale = WallHeight / LocalLimits(frame, root.transform).size.y;
            frame.localScale = Vector3.one * scale;
            CenterOn(frame, root.transform);
            var leaf = InstancePack("SM_Door_5", root.transform);
            leaf.localScale = Vector3.one * scale;
            CenterOn(leaf, root.transform);

            // Collider englobant à la racine : il sert au clic, au survol et à placer le repère.
            var limits = AddCollider(root);

            // Le cadre réduit est moins large que l'ouverture : deux morceaux de mur comblent
            // les vides de chaque côté. Ils vont dans Murs (pas dans la porte) pour ne pas
            // s'illuminer au survol de la porte.
            float halfFrame = limits.size.x / 2f;
            var wallMat = walls.Find("Mur_Sud_Ouest").GetComponent<MeshRenderer>().sharedMaterial;
            foreach (var (name, x0, x1) in new[] { ("Mur_Sud_Porte_G", west.max.x, center.x - halfFrame), ("Mur_Sud_Porte_D", center.x + halfFrame, east.min.x) })
            {
                var old = walls.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
                if (x1 - x0 < 0.005f) continue;
                var tip = Box(name, walls, new Vector3(x0, 0f, west.min.z), new Vector3(x1, west.max.y, west.max.z), wallMat);
                // Boite place dans le repère de Murs : on le recale dans celui de l'appartement.
                tip.position = apartment.transform.TransformPoint(new Vector3((x0 + x1) / 2f, west.max.y / 2f, west.center.z));
                tip.rotation = apartment.transform.rotation;
                tip.gameObject.AddComponent<BoxCollider>();
                tip.gameObject.AddComponent<CameraObstacle>();
            }
            SaveMeshes($"{ApartmentMeshesDir}/MursPorte.asset", walls);

            // Rotation de 180° : la face avant du pack (+z) regarde l'intérieur du salon.
            Element(apartment, root, "salon.porte-entree", center, Quaternion.Euler(0f, 180f, 0f));
        }

        /* ------------------------------ Compteur d'eau ------------------------------ */

        private static void WaterMeter(GameObject apartment)
        {
            // Fixé sur la face intérieure du mur ouest, à l'endroit prévu par le plan.
            var wall = Limits(apartment.transform, apartment.transform.Find("Murs/Mur_Ouest"));
            var countertop = CurrentPosition(apartment, "salon", "salon.compteur-eau");
            var position = new Vector3(wall.max.x, 0f, countertop.z);

            var copper = MakeMaterial("Compteur_Cuivre", new Color(0.78f, 0.50f, 0.32f), 0.45f);
            var brass = MakeMaterial("Compteur_Laiton", new Color(0.80f, 0.66f, 0.36f), 0.5f);
            var blue = MakeMaterial("Compteur_Bleu", new Color(0.24f, 0.42f, 0.70f), 0.3f);
            var dial = MakeMaterial("Compteur_Cadran", new Color(0.95f, 0.94f, 0.90f));
            var black = MakeMaterial("Compteur_Noir", new Color(0.12f, 0.12f, 0.13f));
            var red = MakeMaterial("Compteur_Robinet", new Color(0.78f, 0.20f, 0.18f), 0.3f);
            var collar = MakeMaterial("Compteur_Collier", new Color(0.70f, 0.70f, 0.70f), 0.4f);

            var root = new GameObject("CompteurEau");
            const float pipeRadius = 0.014f;
            const float zPipe = 0.04f;           // axe de la conduite, à 4 cm du mur
            const float yMeter = 0.75f;        // hauteur du compteur, comme sur le plan
            const float bodyRadius = 0.065f;

            // Conduite : arrivée depuis le sol, sortie qui remonte jusqu'à la coupe du mur.
            var tPipe = Group("Conduite", root.transform);
            float bodyBottom = yMeter - bodyRadius, bodyTop = yMeter + bodyRadius;
            Cylinder("Arrivee", tPipe, new Vector3(0f, 0f, zPipe), new Vector3(0f, bodyBottom - 0.02f, zPipe), pipeRadius, 6, copper);
            Cylinder("Sortie", tPipe, new Vector3(0f, bodyTop + 0.02f, zPipe), new Vector3(0f, WallHeight - 0.02f, zPipe), pipeRadius, 6, copper);
            foreach (float y in new[] { bodyBottom - 0.02f, bodyTop + 0.02f })
                Cylinder(y < yMeter ? "Ecrou_Bas" : "Ecrou_Haut", tPipe, new Vector3(0f, y - 0.018f, zPipe), new Vector3(0f, y + 0.018f, zPipe), 0.022f, 6, brass);
            // Colliers qui tiennent la conduite au mur.
            foreach (float y in new[] { 0.18f, 1.05f })
            {
                Box("Collier_" + (y < 0.5f ? "Bas" : "Haut"), tPipe, new Vector3(-0.025f, y - 0.012f, 0f), new Vector3(0.025f, y + 0.012f, 0.012f), collar);
                Box("Bride_" + (y < 0.5f ? "Bas" : "Haut"), tPipe, new Vector3(-0.02f, y - 0.01f, 0.012f), new Vector3(0.02f, y + 0.01f, zPipe + pipeRadius + 0.004f), collar);
            }

            // Robinet d'arrêt sous le compteur, levier rouge.
            var tTap = Group("Robinet", root.transform);
            const float yTap = 0.45f;
            Cylinder("Corps", tTap, new Vector3(0f, yTap - 0.03f, zPipe), new Vector3(0f, yTap + 0.03f, zPipe), 0.024f, 6, brass);
            Cylinder("Axe", tTap, new Vector3(0f, yTap, zPipe + 0.02f), new Vector3(0f, yTap, zPipe + 0.045f), 0.007f, 6, brass);
            Box("Levier", tTap, new Vector3(-0.012f, yTap - 0.008f, zPipe + 0.04f), new Vector3(0.07f, yTap + 0.008f, zPipe + 0.055f), red);

            // Compteur : corps rond en laiton, bague bleue, cadran blanc tourné vers la pièce.
            var tMeter = Group("Compteur", root.transform);
            float zFace = zPipe + 0.045f;
            Cylinder("Corps", tMeter, new Vector3(0f, yMeter, 0.012f), new Vector3(0f, yMeter, zFace), bodyRadius, 10, brass);
            Cylinder("Bague", tMeter, new Vector3(0f, yMeter, zFace - 0.004f), new Vector3(0f, yMeter, zFace + 0.014f), bodyRadius + 0.006f, 10, blue);
            Cylinder("Cadran", tMeter, new Vector3(0f, yMeter, zFace + 0.014f), new Vector3(0f, yMeter, zFace + 0.018f), bodyRadius - 0.012f, 10, dial);
            Box("Index", tMeter, new Vector3(-0.028f, yMeter + 0.012f, zFace + 0.018f), new Vector3(0.028f, yMeter + 0.03f, zFace + 0.021f), black);
            Box("Aiguille", tMeter, new Vector3(-0.003f, yMeter - 0.04f, zFace + 0.018f), new Vector3(0.003f, yMeter - 0.002f, zFace + 0.022f), red);

            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, WallHeight / 2f, 0.06f);
            collider.size = new Vector3(0.18f, WallHeight, 0.12f);

            // Mur ouest : la face du compteur regarde vers +x, l'intérieur du salon.
            Element(apartment, root, "salon.compteur-eau", position, Quaternion.Euler(0f, 90f, 0f));
        }

        /* --------------------------- Compteur d'électricité --------------------------- */

        private static void ElectricityMeter(GameObject apartment)
        {
            // Fixé sur la face intérieure du mur ouest, à l'endroit prévu par le plan.
            var wall = Limits(apartment.transform, apartment.transform.Find("Murs/Mur_Ouest"));
            var countertop = CurrentPosition(apartment, "salon", "salon.compteur-electricite");
            var position = new Vector3(wall.max.x, 0f, countertop.z);

            var plateMat = MakeMaterial("Linky_Platine", new Color(0.93f, 0.93f, 0.91f));
            var lime = MakeMaterial("Linky_Boitier", new Color(0.74f, 0.83f, 0.47f), 0.25f);
            var front = MakeMaterial("Linky_Facade", new Color(0.80f, 0.88f, 0.55f), 0.25f);
            var screen = MakeMaterial("Linky_Ecran", new Color(0.14f, 0.19f, 0.17f), 0.6f);
            var gray = MakeMaterial("Linky_CacheBornes", new Color(0.66f, 0.68f, 0.66f));
            var button = MakeMaterial("Linky_Bouton", new Color(0.30f, 0.33f, 0.31f));
            var indicator = MakeMaterial("Linky_Voyant", new Color(0.95f, 0.75f, 0.20f), 0.5f);
            var conduit = MakeMaterial("Linky_Gaine", new Color(0.55f, 0.56f, 0.58f));
            var collar = MakeMaterial("Compteur_Collier", new Color(0.70f, 0.70f, 0.70f), 0.4f);

            var root = new GameObject("CompteurElectricite");
            const float yCenter = 0.86f;

            // Platine blanche fixée au mur, qui porte le compteur.
            var tPlate = Group("Platine", root.transform);
            const float plateL = 0.24f, plateH = 0.34f, plateE = 0.015f;
            float plateBottom = yCenter - plateH / 2f - 0.03f, plateTop = plateBottom + plateH;
            Box("Platine", tPlate, new Vector3(-plateL / 2f, plateBottom, 0f), new Vector3(plateL / 2f, plateTop, plateE), plateMat);

            // Linky : boîtier vert anis, façade en léger relief, écran et boutons en haut.
            var tLinky = Group("Linky", root.transform);
            const float l = 0.15f, h = 0.2f, e = 0.065f;
            float z0 = plateE, z1 = plateE + e;
            float bottom = yCenter - h / 2f + 0.02f, top = bottom + h;
            Box("Boitier", tLinky, new Vector3(-l / 2f, bottom, z0), new Vector3(l / 2f, top, z1), lime);
            Box("Facade", tLinky, new Vector3(-l / 2f + 0.01f, bottom + 0.01f, z1), new Vector3(l / 2f - 0.01f, top - 0.01f, z1 + 0.005f), front);
            float zFace = z1 + 0.005f;
            float yScreen = top - 0.055f;
            Box("Ecran", tLinky, new Vector3(-0.045f, yScreen - 0.014f, zFace), new Vector3(0.03f, yScreen + 0.014f, zFace + 0.003f), screen);
            foreach (var (name, y) in new[] { ("Bouton_Plus", yScreen + 0.008f), ("Bouton_Moins", yScreen - 0.008f) })
                Cylinder(name, tLinky, new Vector3(0.048f, y, zFace), new Vector3(0.048f, y, zFace + 0.006f), 0.006f, 6, button);
            Box("Voyant", tLinky, new Vector3(-0.045f, yScreen - 0.035f, zFace), new Vector3(-0.037f, yScreen - 0.027f, zFace + 0.003f), indicator);

            // Cache-bornes gris sous le boîtier.
            const float coverH = 0.06f;
            Box("CacheBornes", tLinky, new Vector3(-l / 2f + 0.005f, bottom - coverH, z0), new Vector3(l / 2f - 0.005f, bottom, z1 - 0.008f), gray);

            // Gaine électrique : arrivée depuis le sol sous le compteur, départ vers le haut.
            var tConduit = Group("Gaine", root.transform);
            const float conduitRadius = 0.012f, zConduit = 0.03f;
            Cylinder("Arrivee", tConduit, new Vector3(0.035f, 0f, zConduit), new Vector3(0.035f, plateBottom, zConduit), conduitRadius, 6, conduit);
            Cylinder("Depart", tConduit, new Vector3(-0.06f, plateTop, zConduit), new Vector3(-0.06f, WallHeight - 0.02f, zConduit), conduitRadius, 6, conduit);
            foreach (var (x, y) in new[] { (0.035f, 0.2f), (-0.06f, 1.12f) })
            {
                string name = y < 0.5f ? "Bas" : "Haut";
                Box("Collier_" + name, tConduit, new Vector3(x - 0.022f, y - 0.01f, 0f), new Vector3(x + 0.022f, y + 0.01f, 0.01f), collar);
                Box("Bride_" + name, tConduit, new Vector3(x - 0.017f, y - 0.008f, 0.01f), new Vector3(x + 0.017f, y + 0.008f, zConduit + conduitRadius + 0.004f), collar);
            }

            // Collider limité à la platine et au compteur : le repère se pose juste au-dessus.
            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, (plateBottom + plateTop) / 2f, (zFace + 0.003f) / 2f);
            collider.size = new Vector3(plateL, plateH, zFace + 0.003f);

            // Mur ouest : la façade regarde vers +x, l'intérieur du salon.
            Element(apartment, root, "salon.compteur-electricite", position, Quaternion.Euler(0f, 90f, 0f));
        }

        /* -------------------------------- Mur ouest -------------------------------- */

        /// <summary>
        /// Le mur lui-même est l'élément : l'InspectableElement se pose sur Mur_Ouest, et un
        /// tableau et une prise, enfants du mur, permettent de le reconnaître. Au survol, tout le
        /// mur s'illumine ; les compteurs, devant le mur, restent cliquables à part.
        /// </summary>
        private static void WestWall(GameObject apartment)
        {
            var wallT = apartment.transform.Find("Murs/Mur_Ouest");
            var wall = Limits(apartment.transform, wallT);
            // Le décor garde sa place quand on relance le générateur.
            var existingDecor = wallT.Find("MurOuestDecor");
            var countertop = existingDecor != null
                ? apartment.transform.InverseTransformPoint(existingDecor.position)
                : CurrentPosition(apartment, "salon", "salon.mur-ouest");

            // Tableau réduit à 46 cm de haut, centré à 72 cm du sol ; prise près du sol, à 70 cm.
            var root = new GameObject("MurOuestDecor");
            Painting(root.transform, 0.46f, 0.72f);
            Socket(root.transform, -0.7f, 0.22f);
            var decor = Save(root, "MurOuest", "MurOuestDecor");

            // C'est le mur qui porte la clé.
            var old = apartment.transform.Find("Elements/salon/salon.mur-ouest");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            if (existingDecor != null) Object.DestroyImmediate(existingDecor.gameObject);
            var element = wallT.GetComponent<InspectableElement>();
            if (element == null) element = wallT.gameObject.AddComponent<InspectableElement>();
            SetKey(element, "salon.mur-ouest");

            // Décor enfant du mur : il s'illumine et se clique avec lui.
            Place(apartment, decor, wallT, "MurOuestDecor", new Vector3(wall.max.x, 0f, countertop.z), Quaternion.Euler(0f, 90f, 0f));
        }

        /* ------------------------------- Sol du salon ------------------------------- */

        /// <summary>
        /// Le sol est l'élément : un objet sans rendu porte la clé et un collider fin sur tout
        /// le salon, avec en enfants le parquet et le tapis. Ainsi, au survol, c'est le parquet
        /// qui s'illumine (le sol d'origine, caché dessous, ne se verrait pas).
        /// </summary>
        private static void LivingRoomFloor(GameObject apartment)
        {
            var t = apartment.transform;
            var room = LivingRoomRoom(t);
            var center = room.Center;
            float width = room.Width, depth = room.Depth;
            // Le tapis garde sa place quand on relance le générateur.
            var existing = t.Find("Elements/salon/salon.sol/Tapis");
            var countertop = existing != null ? t.InverseTransformPoint(existing.position) : CurrentPosition(apartment, "salon", "salon.sol");

            var wood = new[]
            {
                MakeMaterial("Parquet_Clair", new Color(0.74f, 0.57f, 0.40f)),
                MakeMaterial("Parquet_Moyen", new Color(0.69f, 0.52f, 0.36f)),
                MakeMaterial("Parquet_Fonce", new Color(0.64f, 0.47f, 0.32f)),
            };
            var border = MakeMaterial("Tapis_Bordure", new Color(0.90f, 0.85f, 0.76f));
            var field = MakeMaterial("Tapis_Champ", new Color(0.70f, 0.40f, 0.32f));
            var pattern = MakeMaterial("Tapis_Motif", new Color(0.88f, 0.70f, 0.42f));

            // Repère local : centre de l'intérieur du salon, au niveau du sol.
            var root = new GameObject("SolSalon");

            // Parquet : lames de 14 cm le long de z, joints décalés, trois teintes.
            const float thickness = 0.006f;
            float[] lengths = { 1.2f, 0.9f, 1.5f, 1.1f, 1.35f };
            Surface("Parquet", root.transform, "SolSalon", new TileLayout
            {
                u0 = -depth / 2f, u1 = depth / 2f, v0 = -width / 2f, v1 = width / 2f,
                row = 0.14f, joint = 0.001f, lengths = lengths, offset = 3, paletteStep = 7,
                // Chaque rangée commence à un endroit différent : les joints ne s'alignent pas.
                first = (u, r) =>
                {
                    float start = lengths[r % lengths.Length] * ((r * 0.37f) % 1f);
                    return u + (start > 0.2f ? start : lengths[r * 3 % lengths.Length]);
                },
            }, wood, (z0, z1, x0, x1) => (new Vector3(x0, 0f, z0), new Vector3(x1, thickness, z1)));

            // Tapis terracotta à bordure crème et losange central, avec franges aux deux bouts.
            var tRug = Group("Tapis", root.transform);
            // Le tapis est décalé de 30 cm à l'est du centre du salon : le canapé, centré sur
            // lui, laisse ainsi de la place devant la fenêtre.
            tRug.localPosition = new Vector3(0.3f, thickness, countertop.z - center.z);
            const float tl = 1.7f, tp = 1.15f;
            Box("Bordure", tRug, new Vector3(-tl / 2f, 0f, -tp / 2f), new Vector3(tl / 2f, 0.008f, tp / 2f), border);
            Box("Champ", tRug, new Vector3(-tl / 2f + 0.09f, 0.008f, -tp / 2f + 0.09f), new Vector3(tl / 2f - 0.09f, 0.011f, tp / 2f - 0.09f), field);
            Box("Losange", tRug, new Vector3(-0.2f, 0.011f, -0.2f), new Vector3(0.2f, 0.013f, 0.2f), pattern).localRotation = Quaternion.Euler(0f, 45f, 0f);
            foreach (float side in new[] { -1f, 1f })
                for (int f = 0; f < 9; f++)
                {
                    float zf = -tp / 2f + 0.08f + f * (tp - 0.16f) / 8f;
                    float xf = side * (tl / 2f + 0.03f);
                    Box($"Frange_{(side < 0 ? "G" : "D")}{f}", tRug, new Vector3(xf - 0.03f, 0f, zf - 0.012f), new Vector3(xf + 0.03f, 0.005f, zf + 0.012f), border);
                }

            // Collider fin sur tout le salon, juste au-dessus du sol d'origine.
            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, thickness / 2f, 0f);
            collider.size = new Vector3(width, thickness + 0.004f, depth);

            Element(apartment, root, "salon.sol", center, Quaternion.identity);
        }

        /* -------------------------------- Décor du salon -------------------------------- */

        /// <summary>Canapé (Furniture Mega Pack) contre le mur nord du salon, face au tapis. Décor : pas de clé.</summary>
        private static void Sofa(GameObject apartment)
        {
            var t = apartment.transform;
            float zWall = Limits(t, t.Find("Murs/Mur_Nord")).min.z;
            var rug = t.Find("Elements/salon/salon.sol/Tapis");
            float xCenter = rug != null ? t.InverseTransformPoint(rug.position).x : -2.2f;

            // Canapé bleu marine, ramené à 2,07 m pour laisser la place à la fenêtre.
            var sofa = Decor("Canape", root =>
            {
                var template = InstanceMega("Sofas/Sofa17", root);
                ScaleToWidth(template, root, 2.07f);
                AlignTo(template, root);
            });
            // Dos au mur nord : l'assise regarde vers le sud (-z de l'appartement).
            PlaceDecor(apartment, "Canape", sofa, new Vector3(xCenter, 0f, zWall - 0.02f), Quaternion.Euler(0f, 180f, 0f));
        }

        /// <summary>
        /// Coin télé face au canapé, table basse au centre du tapis, fauteuil côté fenêtre, lampadaire et
        /// plante dans les coins nord. Décor : pas de clé.
        /// </summary>
        private static void LivingRoomFurniture(GameObject apartment)
        {
            var t = apartment.transform;
            var room = LivingRoomRoom(t);
            const float slack = 0.02f;   // espace entre un meuble et la peinture du mur
            float xDoor = Limits(t, t.Find("Murs/Mur_Sud_Ouest")).max.x;

            var sofaT = t.Find("Decor/Canape");
            var sofa = sofaT != null
                ? LocalLimits(sofaT, t)
                : new Bounds(new Vector3(-1.8f, 0.35f, 2.1f), new Vector3(2.07f, 0.7f, 0.68f));

            // Meuble télé bas et écran plat, sous la coupe des murs.
            var tv = Decor("Salon/Television", root =>
            {
                var cabinet = InstanceMega("Tables/Table34", root);
                FitTo(cabinet, root, width: 1.4f, height: 0.42f, depth: 0.4f);
                float above = LocalLimits(cabinet, root).max.y;
                var screen = InstancePack("SM_Props_1", root);
                ScaleToWidth(screen, root, 1.1f);
                CenterOn(screen, root);
                var le = LocalLimits(screen, root);
                screen.localPosition += new Vector3(0f, above, 0.15f - le.center.z);
            });
            // Centré entre le mur ouest et la porte, sans toucher les compteurs du mur ouest.
            float xTv = Mathf.Max(room.xMin + 0.4f + 0.7f, (room.xMin + xDoor) / 2f);
            PlaceDecor(apartment, "Salon_Television", tv, new Vector3(xTv, 0f, room.zMin + slack), Quaternion.identity);

            // Table basse ronde (Mega Pack) au centre du tapis, ou devant le canapé s'il n'y a pas de tapis.
            var coffeeTable = Decor("Salon/TableBasse", root =>
            {
                var m = InstanceMega("Tables/Table36", root);
                FitTo(m, root, width: 0.75f, height: 0.4f, depth: 0.75f);
            });
            const float tableRadius = 0.375f;
            var rugT = t.Find("Elements/salon/salon.sol/Tapis");
            var tableCenter = rugT != null
                ? LocalLimits(rugT, t).center
                : new Vector3(sofa.center.x, 0f, sofa.min.z - 0.45f - tableRadius);
            float zTable = tableCenter.z;
            // L'origine de la table est son bord nord.
            PlaceDecor(apartment, "Salon_TableBasse", coffeeTable, new Vector3(tableCenter.x, 0f, zTable + tableRadius), Quaternion.Euler(0f, 180f, 0f));

            // Fauteuil gris (Mega Pack) côté fenêtre, tourné vers la table basse (+x).
            var armchair = Decor("Salon/Fauteuil", root =>
            {
                var m = InstanceMega("Chairs/Chair15", root);
                ScaleToWidth(m, root, 0.8f);
                AlignTo(m, root);
            });
            PlaceDecor(apartment, "Salon_Fauteuil", armchair, new Vector3(room.xMin + 0.12f, 0f, zTable), Quaternion.Euler(0f, 90f, 0f));

            // Lampadaire (Low Poly Furniture) dans le coin nord-est, à droite du canapé.
            var floorLamp = Decor("Salon/Lampadaire", root =>
            {
                var m = InstancePack("SM_lamp_21", root);
                ScaleToHeight(m, root, 1.1f);
                CenterOn(m, root);
            });
            float xLamp = Mathf.Min(sofa.max.x + 0.3f, room.xMax - 0.25f);
            PlaceDecor(apartment, "Salon_Lampadaire", floorLamp, new Vector3(xLamp, 0f, room.zMax - 0.25f), Quaternion.identity);

            // Plante en pot (Low Poly Furniture) dans le coin nord-ouest, devant la fenêtre.
            var plant = Decor("Salon/Plante", root =>
            {
                var pot = InstancePack("SM_Pots_of_plant_9", root);
                ScaleToWidth(pot, root, 0.32f);
                CenterOn(pot, root);
                float edge = LocalLimits(pot, root).max.y;
                var leaves = InstancePack("SM_Flower_3", root);
                ScaleToWidth(leaves, root, 0.5f);
                CenterOn(leaves, root);
                leaves.localPosition += new Vector3(0f, edge - 0.04f, 0f);
            });
            PlaceDecor(apartment, "Salon_Plante", plant, new Vector3(room.xMin + 0.3f, 0f, room.zMax - 0.3f), Quaternion.identity);
        }

        /// <summary>
        /// Fenêtre sur le mur nord du salon, à gauche du canapé, fermée sous la coupe du mur :
        /// cadre complet des deux côtés du mur et vitre bleutée à deux battants. Sans collider.
        /// </summary>
        private static void Window(GameObject apartment)
        {
            var t = apartment.transform;
            var wall = Limits(t, t.Find("Murs/Mur_Nord"));
            float xWest = Limits(t, t.Find("Murs/Mur_Ouest")).max.x;

            var frame = MakeMaterial("Fenetre_Cadre", new Color(0.92f, 0.92f, 0.90f));
            var pane = MakeMaterial("Fenetre_Vitre", new Color(0.66f, 0.80f, 0.90f), 0.75f);
            var sill = MakeMaterial("Fenetre_Tablette", new Color(0.86f, 0.85f, 0.82f));

            // Repère local : x le long du mur, y vers le haut, z épaisseur (0 = milieu du mur).
            var root = new GameObject("Fenetre");
            const float l = 0.66f, bottom = 0.55f, top = 1.02f, post = 0.05f;
            float d = l / 2f, e = wall.size.z / 2f;
            // La vitre traverse le mur et dépasse un peu de chaque côté : elle cache le mur.
            Box("Vitre", root.transform, new Vector3(-d, bottom, -e - 0.004f), new Vector3(d, top, e + 0.004f), pane);
            foreach (float face in new[] { -1f, 1f })
            {
                string n = face > 0 ? "Int" : "Ext";
                float z0 = face * (e + 0.004f), z1 = face * (e + 0.016f);
                var a = new Vector3(0f, 0f, Mathf.Min(z0, z1));
                var b = new Vector3(0f, 0f, Mathf.Max(z0, z1));
                Box("Montant_G_" + n, root.transform, new Vector3(-d - post, bottom - post, a.z), new Vector3(-d, top + post, b.z), frame);
                Box("Montant_D_" + n, root.transform, new Vector3(d, bottom - post, a.z), new Vector3(d + post, top + post, b.z), frame);
                Box("Traverse_Haut_" + n, root.transform, new Vector3(-d, top, a.z), new Vector3(d, top + post, b.z), frame);
                Box("Traverse_Bas_" + n, root.transform, new Vector3(-d, bottom - post, a.z), new Vector3(d, bottom, b.z), frame);
                Box("Meneau_" + n, root.transform, new Vector3(-0.015f, bottom, a.z), new Vector3(0.015f, top, b.z), frame);
            }
            // Tablette intérieure sous la fenêtre (côté salon, -z après rotation).
            Box("Tablette", root.transform, new Vector3(-d - post - 0.03f, bottom - post - 0.025f, e + 0.016f), new Vector3(d + post + 0.03f, bottom - post, e + 0.1f), sill);

            var prefab = Save(root, "Decor/Fenetre", "Fenetre");
            // Rotation de 180° : la tablette (+z local) passe côté salon.
            float x = xWest + 0.12f + d + post;
            PlaceDecor(apartment, "Fenetre", prefab, new Vector3(x, 0f, wall.center.z), Quaternion.Euler(0f, 180f, 0f));
        }
    }
}
