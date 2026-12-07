using System.Collections.Generic;
using System.Linq;
using AGL3D.Bridge;
using UnityEngine;

namespace AGL3D
{
    /// <summary>
    /// Reçoit <c>loadPlan</c> et affiche le logement construit à la place de la démo
    /// (docs/constructeur.md) : par pièce un sol et un élément murs (quatre murs posés dans
    /// l'emprise, coupés par les portes et les fenêtres), avec leurs revêtements, puis les
    /// objets du catalogue. Les mises à jour se font par différence de clés pour ne pas faire
    /// clignoter la scène. Répond <c>planLoaded</c> avec les clés présentes.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlanBuilder : MonoBehaviour
    {
        /// <summary>Même hauteur que les murs coupés de la démo.</summary>
        public const float WallHeight = 1.2f;
        private const float FloorThickness = 0.05f;
        private const float CapThickness = 0.01f;

        [SerializeField] private PlanCatalog catalog;
        [Tooltip("Instance du prefab Appartement, masquée quand un logement construit est affiché.")]
        [SerializeField] private GameObject demo;
        [Tooltip("Rotation de l'accueil : elle passe de la démo au logement construit.")]
        [SerializeField] private HomeTurntable turntable;

        [Header("Matériaux")]
        [Tooltip("Sol si le catalogue n'a pas de revêtement de sol.")]
        [SerializeField] private Material floorMaterial;
        [Tooltip("Âme et faces extérieures des murs, et peinture si le catalogue n'a pas de revêtement de murs.")]
        [SerializeField] private Material wallMaterial;
        [Tooltip("Dessus des murs, pour marquer la coupe comme sur la démo.")]
        [SerializeField] private Material capMaterial;

        [Header("Vues")]
        [SerializeField] private float roomPitch = 60f;
        [SerializeField] private float overviewPitch = 52f;
        [Tooltip("Distance minimale d'une vue de pièce.")]
        [SerializeField] private float minViewDistance = 3f;

        /// <summary>Pièce construite : son plan, son intérieur et ses objets de scène.</summary>
        public class Room
        {
            public PlanRoom Data;
            public GameObject Group;
            /// <summary>Élément &lt;piece&gt;.sol, refait quand le revêtement change.</summary>
            public GameObject Floor;
            public string FloorFinish;
            /// <summary>Élément &lt;piece&gt;.murs : racine gardée, murs refaits autour des ouvertures.</summary>
            public GameObject Walls;
            public string WallsSignature;
            /// <summary>Maillages générés pour la pièce, détruits avec elle.</summary>
            public readonly List<Mesh> Meshes = new List<Mesh>();
            public float XMin => Data.x + PlanModels.WallThickness;
            public float XMax => Data.x + Data.largeur - PlanModels.WallThickness;
            public float ZMin => Data.z + PlanModels.WallThickness;
            public float ZMax => Data.z + Data.profondeur - PlanModels.WallThickness;

            /// <summary>Vrai si le point (repère du logement) est à l'intérieur des murs, bords compris.</summary>
            public bool Contains(Vector3 p, float tolerance = 0.001f)
            {
                return p.x >= XMin - tolerance && p.x <= XMax + tolerance
                    && p.z >= ZMin - tolerance && p.z <= ZMax + tolerance;
            }
        }

        private class Item
        {
            public PlanItem Data;
            public PlanCatalog.Entry Entry;
            public GameObject Instance;
        }

        /// <summary>Ouverture d'une porte ou d'une fenêtre, dans le repère du logement.</summary>
        private struct Opening
        {
            /// <summary>Vrai pour un mur le long de x (nord, sud).</summary>
            public bool AlongX;
            /// <summary>Milieu de l'objet dans l'épaisseur du mur (z ou x).</summary>
            public float Plane;
            public float Min, Max;
            public float Bottom, Top;
        }

        /// <summary>Un des quatre murs d'une pièce : étendue le long du mur et dans son épaisseur.</summary>
        private struct Side
        {
            public string Name;
            public bool AlongX;
            public float A, B;
            public float C0, C1;
            /// <summary>Vrai si la face intérieure est du côté de C1.</summary>
            public bool InnerAtC1;
        }

        public static PlanBuilder Instance { get; private set; }

        private readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>();
        private readonly Dictionary<string, Item> items = new Dictionary<string, Item>();
        private WebBridge bridge;
        private CameraOrbit orbit;
        private RoomFocus roomFocus;
        private Transform root, roomsGroup, objectsGroup;
        private CameraView overview;
        private Mesh cube;
        private string hiddenKey;

        public PlanCatalog Catalog => catalog;

        /// <summary>Vrai quand un logement construit remplace la démo.</summary>
        public bool ShowingPlan { get; private set; }

        /// <summary>Racine du logement construit : son repère est celui du plan.</summary>
        public Transform Root => root;

        public IEnumerable<Room> Rooms => rooms.Values;

        private void Awake()
        {
            Instance = this;
            if (catalog != null)
            {
                WebBridge.Catalogue = catalog.ToMessage();
                WebBridge.Revetements = catalog.FinishesMessage();
            }
            else Debug.LogWarning("[PlanBuilder] Aucun catalogue assigné.", this);
        }

        private void Start()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                orbit = cam.GetComponent<CameraOrbit>();
                roomFocus = cam.GetComponent<RoomFocus>();
            }
            bridge = WebBridge.Instance;
            if (bridge != null) bridge.LoadPlanReceived += OnLoadPlan;
        }

        private void OnDestroy()
        {
            if (bridge != null) bridge.LoadPlanReceived -= OnLoadPlan;
            if (Instance == this) Instance = null;
        }

        private void OnLoadPlan(LoadPlanPayload payload)
        {
            Load(payload);
        }

        /// <summary>Affiche la démo, ou construit et met à jour le logement, puis envoie planLoaded.</summary>
        public void Load(LoadPlanPayload payload)
        {
            if (payload == null || payload.demo)
            {
                ShowDemo();
            }
            else
            {
                bool firstShow = !ShowingPlan;
                ShowPlan();
                SyncRooms(payload.pieces ?? System.Array.Empty<PlanRoom>());
                SyncObjects(payload.objets ?? System.Array.Empty<PlanItem>());
                SyncWalls();
                UpdateViews();
                if (turntable != null) turntable.SetModel(root);
                Physics.SyncTransforms();
                if (firstShow && roomFocus != null) roomFocus.Focus("overview");
            }
            WebBridge.EmitPlanLoaded(Keys());
        }

        /// <summary>Clés des éléments présents, y compris l'objet masqué pendant son déplacement.</summary>
        public string[] Keys()
        {
            var keys = InspectableElement.All.Select(e => e.Key).ToList();
            if (!string.IsNullOrEmpty(hiddenKey) && items.ContainsKey(hiddenKey) && !keys.Contains(hiddenKey))
                keys.Add(hiddenKey);
            return keys.ToArray();
        }

        /* ------------------------------- Démo ou logement ------------------------------- */

        private void ShowDemo()
        {
            if (!ShowingPlan) return;
            ShowingPlan = false;
            // Démo réaffichée d'abord : la rotation mesure son centre sur ses rendus actifs.
            if (demo != null) demo.SetActive(true);
            if (turntable != null && demo != null) turntable.SetModel(demo.transform);
            if (root != null)
            {
                // Désactivé tout de suite : ses éléments et ses vues quittent les registres avant planLoaded.
                root.gameObject.SetActive(false);
                Destroy(root.gameObject);
            }
            root = null;
            overview = null;
            foreach (var room in rooms.Values)
            {
                foreach (var mesh in room.Meshes) Destroy(mesh);
            }
            rooms.Clear();
            items.Clear();
            hiddenKey = null;
            if (orbit != null) orbit.RefreshScene(0f);
            if (roomFocus != null) roomFocus.Focus("overview");
        }

        private void ShowPlan()
        {
            if (demo != null && demo.activeSelf) demo.SetActive(false);
            ShowingPlan = true;
            if (root != null) return;
            root = new GameObject("Logement").transform;
            roomsGroup = new GameObject("Pieces").transform;
            roomsGroup.SetParent(root, false);
            objectsGroup = new GameObject("Objets").transform;
            objectsGroup.SetParent(root, false);
        }

        /* ------------------------------------ Pièces ------------------------------------ */

        /// <summary>
        /// Reconstruit une pièce seulement si son emprise a changé, son sol seulement si son
        /// revêtement a changé. Les murs suivent dans <see cref="SyncWalls"/>.
        /// </summary>
        private void SyncRooms(PlanRoom[] roomData)
        {
            var seen = new HashSet<string>();
            foreach (var data in roomData)
            {
                if (data == null || string.IsNullOrEmpty(data.key) || !seen.Add(data.key)) continue;
                float smallest = 2f * PlanModels.WallThickness + 0.1f;
                if (data.largeur < smallest || data.profondeur < smallest)
                {
                    Debug.LogWarning($"[PlanBuilder] Pièce \"{data.key}\" trop petite, ignorée.", this);
                    seen.Remove(data.key);
                    continue;
                }
                if (rooms.TryGetValue(data.key, out var room) && !SameFootprint(room.Data, data))
                {
                    RemoveRoom(room);
                    room = null;
                }
                if (room == null)
                {
                    room = BuildRoom(data);
                    rooms[data.key] = room;
                }
                room.Data = data;
                var finish = FloorFinish(data);
                string finishId = finish != null ? finish.id : string.Empty;
                if (room.Floor == null || room.FloorFinish != finishId)
                {
                    BuildFloor(room, finish);
                    room.FloorFinish = finishId;
                }
            }

            foreach (var key in rooms.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                RemoveRoom(rooms[key]);
                rooms.Remove(key);
            }
        }

        private static bool SameFootprint(PlanRoom a, PlanRoom b)
        {
            return Mathf.Approximately(a.x, b.x) && Mathf.Approximately(a.z, b.z)
                && Mathf.Approximately(a.largeur, b.largeur) && Mathf.Approximately(a.profondeur, b.profondeur);
        }

        private void RemoveRoom(Room room)
        {
            Remove(room.Group);
            foreach (var mesh in room.Meshes) Destroy(mesh);
            room.Meshes.Clear();
        }

        private PlanCatalog.Finish FloorFinish(PlanRoom data) =>
            catalog != null ? catalog.FindFinish(PlanCatalog.FloorTarget, data.revetementSol) : null;

        private PlanCatalog.Finish WallsFinish(PlanRoom data) =>
            catalog != null ? catalog.FindFinish(PlanCatalog.WallsTarget, data.revetementMurs) : null;

        /// <summary>Groupe de la pièce, racine de l'élément murs (vide) et vue de caméra.</summary>
        private Room BuildRoom(PlanRoom data)
        {
            var room = new Room { Data = data };
            var group = new GameObject(data.key);
            group.transform.SetParent(roomsGroup, false);
            room.Group = group;

            float t = PlanModels.WallThickness;
            float x0 = data.x, x1 = data.x + data.largeur;
            float z0 = data.z, z1 = data.z + data.profondeur;

            // Les quatre murs forment un élément. Son collider, un déclencheur que les rayons
            // ignorent, couvre le mur nord : l'étiquette et le cadrage s'y posent. Les clics
            // touchent les morceaux de mur, dont l'élément est le parent.
            var walls = new GameObject($"{data.key}.murs");
            walls.SetActive(false);
            walls.transform.SetParent(group.transform, false);
            var trigger = walls.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3((x0 + x1) / 2f, (WallHeight - FloorThickness) / 2f, z1 - t / 2f);
            trigger.size = new Vector3(x1 - x0, WallHeight + FloorThickness, t);
            walls.AddComponent<InspectableElement>().SetKey($"{data.key}.murs");
            walls.SetActive(true);
            room.Walls = walls;

            var view = new GameObject("Vue");
            view.transform.SetParent(group.transform, false);
            view.transform.localPosition = new Vector3((x0 + x1) / 2f, 0f, (z0 + z1) / 2f);
            float radius = 0.5f * Mathf.Sqrt(data.largeur * data.largeur + data.profondeur * data.profondeur);
            float viewDistance = Mathf.Max(minViewDistance, FitDistance(radius) * 0.9f);
            view.AddComponent<CameraView>().Configure(data.key, viewDistance, 0f, roomPitch);
            return room;
        }

        /// <summary>
        /// Élément &lt;piece&gt;.sol sous l'intérieur : dalle du matériau de base, puis lames ou
        /// carreaux en un seul maillage. Un collider couvre le tout.
        /// </summary>
        private void BuildFloor(Room room, PlanCatalog.Finish finish)
        {
            if (room.Floor != null) Remove(room.Floor);
            var data = room.Data;
            float w = room.XMax - room.XMin, d = room.ZMax - room.ZMin;

            var floor = new GameObject($"{data.key}.sol");
            floor.SetActive(false);
            floor.transform.SetParent(room.Group.transform, false);
            floor.transform.localPosition = new Vector3((room.XMin + room.XMax) / 2f, 0f, (room.ZMin + room.ZMax) / 2f);

            var baseMaterial = finish != null ? finish.baseMaterial : floorMaterial;
            Box("Dalle", floor.transform, new Vector3(0f, -FloorThickness / 2f, 0f),
                new Vector3(w, FloorThickness, d), baseMaterial);
            float top = 0f;
            bool patterned = finish != null && finish.pattern != PlanCatalog.Pattern.Plain;
            if (patterned && finish.parts != null && finish.parts.Length > 0)
            {
                var mesh = PlanSurfaces.Floor(finish.pattern, -w / 2f, w / 2f, -d / 2f, d / 2f, finish.parts.Length);
                if (mesh != null)
                {
                    room.Meshes.Add(mesh);
                    var surface = new GameObject("Revetement", typeof(MeshFilter), typeof(MeshRenderer));
                    surface.transform.SetParent(floor.transform, false);
                    surface.GetComponent<MeshFilter>().sharedMesh = mesh;
                    surface.GetComponent<MeshRenderer>().sharedMaterials = finish.parts;
                    top = PlanSurfaces.Thickness;
                }
            }

            var collider = floor.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, (top - FloorThickness) / 2f, 0f);
            collider.size = new Vector3(w, top + FloorThickness, d);
            floor.AddComponent<InspectableElement>().SetKey($"{data.key}.sol");
            floor.SetActive(true);
            room.Floor = floor;
        }

        /* ------------------------------------- Murs ------------------------------------- */

        /// <summary>
        /// Refait les murs des pièces dont l'emprise, le revêtement ou les ouvertures ont changé.
        /// Une porte ou une fenêtre coupe tout mur parallèle dont le milieu est à moins de
        /// <see cref="OpeningReach"/> d'elle : le sien et celui de la pièce voisine, dos à dos.
        /// </summary>
        private void SyncWalls()
        {
            var openings = new List<Opening>();
            foreach (var item in items.Values)
            {
                if (item.Entry == null || !item.Entry.wallMounted || !item.Entry.throughWall) continue;
                var box = PlanModels.OpeningFootprint(item.Entry, item.Data.x, item.Data.z, item.Data.rotation);
                bool alongX = Mathf.Approximately(Mathf.Repeat(item.Data.rotation, 180f), 0f);
                openings.Add(new Opening
                {
                    AlongX = alongX,
                    Plane = alongX ? box.center.z : box.center.x,
                    Min = alongX ? box.min.x : box.min.z,
                    Max = alongX ? box.max.x : box.max.z,
                    Bottom = box.min.y,
                    Top = box.max.y,
                });
            }

            foreach (var room in rooms.Values)
            {
                var finish = WallsFinish(room.Data);
                var sides = Sides(room.Data);
                var cuts = sides.Select(side => openings
                    .Where(o => o.AlongX == side.AlongX && Mathf.Abs(o.Plane - (side.C0 + side.C1) / 2f) <= OpeningReach
                        && o.Max > side.A && o.Min < side.B)
                    .OrderBy(o => o.Min).ToList()).ToList();

                var signature = new System.Text.StringBuilder(finish != null ? finish.id : string.Empty);
                foreach (var list in cuts)
                {
                    signature.Append('|');
                    foreach (var o in list) signature.Append($"{o.Min:F3},{o.Max:F3},{o.Bottom:F3},{o.Top:F3};");
                }
                if (room.WallsSignature == signature.ToString()) continue;
                room.WallsSignature = signature.ToString();

                foreach (Transform child in room.Walls.transform.Cast<Transform>().ToList())
                {
                    if (child.name.StartsWith("mur-")) Remove(child.gameObject);
                }
                var paint = finish != null ? finish.baseMaterial : wallMaterial;
                for (int i = 0; i < sides.Length; i++) BuildSide(room.Walls.transform, sides[i], cuts[i], paint);
                if (room.Walls.TryGetComponent(out ElementHighlight highlight)) highlight.RefreshTargets();
            }
        }

        /// <summary>Distance maximale entre une ouverture et le milieu d'un mur qu'elle coupe.</summary>
        private const float OpeningReach = 0.25f;

        /// <summary>Murs dans l'emprise : nord et sud sur toute la largeur, est et ouest entre les deux.</summary>
        private static Side[] Sides(PlanRoom data)
        {
            float t = PlanModels.WallThickness;
            float x0 = data.x, x1 = data.x + data.largeur;
            float z0 = data.z, z1 = data.z + data.profondeur;
            return new[]
            {
                new Side { Name = "mur-nord", AlongX = true, A = x0, B = x1, C0 = z1 - t, C1 = z1, InnerAtC1 = false },
                new Side { Name = "mur-sud", AlongX = true, A = x0, B = x1, C0 = z0, C1 = z0 + t, InnerAtC1 = true },
                new Side { Name = "mur-est", AlongX = false, A = z0 + t, B = z1 - t,
                    C0 = x1 - t, C1 = x1, InnerAtC1 = false },
                new Side { Name = "mur-ouest", AlongX = false, A = z0 + t, B = z1 - t,
                    C0 = x0, C1 = x0 + t, InnerAtC1 = true },
            };
        }

        /// <summary>
        /// Un mur en morceaux autour de ses ouvertures : pleins entre elles, seuil sous une porte,
        /// allège sous une fenêtre et linteau au-dessus si elle s'arrête sous le haut du mur.
        /// </summary>
        private void BuildSide(Transform parent, Side side, List<Opening> cuts, Material paint)
        {
            var group = new GameObject(side.Name).transform;
            group.SetParent(parent, false);
            const float minGap = 0.02f;
            float cursor = side.A;
            foreach (var o in cuts)
            {
                float lo = Mathf.Max(o.Min, cursor), hi = Mathf.Min(o.Max, side.B);
                if (hi <= lo) continue;
                if (lo > cursor) Segment(group, side, cursor, lo, -FloorThickness, WallHeight, true, paint);
                Segment(group, side, lo, hi, -FloorThickness, Mathf.Max(o.Bottom, 0f), false, paint);
                if (o.Top < WallHeight - minGap) Segment(group, side, lo, hi, o.Top, WallHeight, true, paint);
                cursor = hi;
            }
            if (cursor < side.B) Segment(group, side, cursor, side.B, -FloorThickness, WallHeight, true, paint);
        }

        /// <summary>
        /// Morceau de mur entre u0 et u1 le long du mur, de y0 à y1 : âme du matériau des murs,
        /// peinture du revêtement sur la face intérieure, chapeau sombre s'il atteint le haut.
        /// </summary>
        private void Segment(Transform parent, Side side, float u0, float u1, float y0, float y1,
            bool cap, Material paint)
        {
            if (u1 - u0 < 0.005f || y1 - y0 < 0.005f) return;
            const float skin = 0.004f;
            float capHeight = cap ? CapThickness : 0f;
            float c0 = side.C0, c1 = side.C1;
            float innerC0 = side.InnerAtC1 ? c1 - skin : c0;
            float innerC1 = side.InnerAtC1 ? c1 : c0 + skin;
            float coreC0 = side.InnerAtC1 ? c0 : c0 + skin;
            float coreC1 = side.InnerAtC1 ? c1 - skin : c1;

            Vector3 Point(float u, float y, float c) => side.AlongX ? new Vector3(u, y, c) : new Vector3(c, y, u);

            var min = Point(u0, y0, c0);
            var max = Point(u1, y1, c1);
            var chunk = new GameObject("Morceau");
            chunk.transform.SetParent(parent, false);
            chunk.transform.localPosition = (Vector3.Min(min, max) + Vector3.Max(min, max)) / 2f;
            var center = chunk.transform.localPosition;

            void Part(string name, float a0, float a1, float b0, float b1, float h0, float h1, Material material)
            {
                var p0 = Point(a0, h0, b0);
                var p1 = Point(a1, h1, b1);
                var lo = Vector3.Min(p0, p1);
                var hi = Vector3.Max(p0, p1);
                Box(name, chunk.transform, (lo + hi) / 2f - center, hi - lo, material);
            }

            Part("Ame", u0, u1, coreC0, coreC1, y0, y1 - capHeight, wallMaterial);
            Part("Peinture", u0, u1, innerC0, innerC1, y0, y1 - capHeight, paint);
            if (cap) Part("Chapeau", u0, u1, c0, c1, y1 - capHeight, y1, capMaterial);

            var collider = chunk.AddComponent<BoxCollider>();
            collider.size = Vector3.Max(min, max) - Vector3.Min(min, max);
            chunk.AddComponent<CameraObstacle>();
        }

        private void Box(string name, Transform parent, Vector3 center, Vector3 size, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            go.GetComponent<MeshFilter>().sharedMesh = Cube();
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>Maillage du cube intégré à Unity, récupéré une fois.</summary>
        private Mesh Cube()
        {
            if (cube != null) return cube;
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = primitive.GetComponent<MeshFilter>().sharedMesh;
            primitive.SetActive(false);
            Destroy(primitive);
            return cube;
        }

        /* ------------------------------------ Objets ------------------------------------ */

        /// <summary>Déplace les objets connus, crée les nouveaux, remplace ceux qui changent de type.</summary>
        private void SyncObjects(PlanItem[] itemData)
        {
            var seen = new HashSet<string>();
            foreach (var data in itemData)
            {
                if (data == null || string.IsNullOrEmpty(data.key) || !seen.Add(data.key)) continue;
                var entry = catalog != null ? catalog.Find(data.type) : null;
                if (entry == null)
                {
                    Debug.LogWarning($"[PlanBuilder] Type inconnu \"{data.type}\" pour \"{data.key}\".", this);
                    seen.Remove(data.key);
                    continue;
                }

                if (items.TryGetValue(data.key, out var item) && item.Data.type != data.type)
                {
                    Remove(item.Instance);
                    item = null;
                }
                if (item == null)
                {
                    item = new Item { Instance = PlanModels.CreateElement(entry, objectsGroup, data.key) };
                    item.Instance.name = data.key;
                    items[data.key] = item;
                }
                item.Data = data;
                item.Entry = entry;
                Place(item.Instance.transform, data.x, data.z, data.rotation);
                if (data.key == hiddenKey) item.Instance.SetActive(false);
            }

            foreach (var key in items.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                Remove(items[key].Instance);
                items.Remove(key);
            }
        }

        private static void Place(Transform t, float x, float z, float rotation)
        {
            t.localPosition = new Vector3(x, 0f, z);
            t.localRotation = Quaternion.Euler(0f, rotation, 0f);
        }

        /// <summary>Plan d'un objet posé, ou null.</summary>
        public PlanItem ObjectData(string key)
        {
            return !string.IsNullOrEmpty(key) && items.TryGetValue(key, out var item) ? item.Data : null;
        }

        /// <summary>
        /// Masque l'objet déplacé (null pour aucun). Avec <paramref name="moveTo"/>, l'objet
        /// réapparaît tout de suite à sa nouvelle place, avant que la page ne renvoie le plan.
        /// </summary>
        public void SetHidden(string key, (float x, float z, float rotation)? moveTo = null)
        {
            if (!string.IsNullOrEmpty(hiddenKey) && items.TryGetValue(hiddenKey, out var previous)
                && previous.Instance != null)
            {
                if (moveTo.HasValue)
                    Place(previous.Instance.transform, moveTo.Value.x, moveTo.Value.z, moveTo.Value.rotation);
                previous.Instance.SetActive(true);
            }
            hiddenKey = key;
            if (!string.IsNullOrEmpty(key) && items.TryGetValue(key, out var item) && item.Instance != null)
                item.Instance.SetActive(false);
        }

        /// <summary>Retrait de chaque côté des boîtes comparées : deux objets peuvent se toucher.</summary>
        private const float CollisionMargin = 0.02f;

        /// <summary>
        /// Vrai si un objet du type <paramref name="entry"/>, posé ainsi, recoupe un objet déjà
        /// posé (sauf <paramref name="ignoredKey"/>, l'objet déplacé). Boîtes réduites de 2 cm de
        /// chaque côté ; murs et sols ne comptent pas. Deux objets muraux sur le même mur se
        /// heurtent dès qu'ils se recouvrent le long du mur (fenêtre et compteur).
        /// </summary>
        public bool Overlaps(PlanCatalog.Entry entry, float x, float z, float rotation, string ignoredKey)
        {
            var box = Shrink(PlanModels.Footprint(entry, x, z, rotation));
            var wallBox = Shrink(PlanModels.Footprint(entry, x, z, rotation, true));
            foreach (var pair in items)
            {
                var other = pair.Value.Entry;
                if (pair.Key == ignoredKey || other == null) continue;
                var data = pair.Value.Data;
                // Deux objets muraux se comparent le long du mur, quelle que soit leur profondeur.
                bool alongWall = entry.wallMounted && other.wallMounted;
                var otherBox = Shrink(PlanModels.Footprint(other, data.x, data.z, data.rotation, alongWall));
                if ((alongWall ? wallBox : box).Intersects(otherBox)) return true;
            }
            return false;
        }

        private static Bounds Shrink(Bounds b)
        {
            var size = b.size - Vector3.one * (2f * CollisionMargin);
            return new Bounds(b.center, Vector3.Max(size, Vector3.zero));
        }

        /// <summary>Pièce dont l'intérieur contient le point (repère du logement), ou null.</summary>
        public Room RoomAt(Vector3 local)
        {
            foreach (var room in rooms.Values)
            {
                if (room.Contains(local)) return room;
            }
            return null;
        }

        /// <summary>Désactive tout de suite (registres à jour) puis détruit.</summary>
        private static void Remove(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            Destroy(go);
        }

        /* ------------------------------------- Vues ------------------------------------- */

        /// <summary>Vue d'ensemble sur toutes les pièces, et recul maximal de la caméra en conséquence.</summary>
        private void UpdateViews()
        {
            if (overview == null)
            {
                var go = new GameObject("Vue_Ensemble");
                go.transform.SetParent(root, false);
                overview = go.AddComponent<CameraView>();
            }

            float distance = minViewDistance * 2f;
            var panArea = new Bounds(root.position, Vector3.one * 2f);
            if (rooms.Count > 0)
            {
                float xMin = float.MaxValue, xMax = float.MinValue, zMin = float.MaxValue, zMax = float.MinValue;
                foreach (var room in rooms.Values)
                {
                    xMin = Mathf.Min(xMin, room.Data.x);
                    xMax = Mathf.Max(xMax, room.Data.x + room.Data.largeur);
                    zMin = Mathf.Min(zMin, room.Data.z);
                    zMax = Mathf.Max(zMax, room.Data.z + room.Data.profondeur);
                }
                overview.transform.localPosition = new Vector3((xMin + xMax) / 2f, 0f, (zMin + zMax) / 2f);
                float radius = 0.5f * Mathf.Sqrt((xMax - xMin) * (xMax - xMin) + (zMax - zMin) * (zMax - zMin));
                distance = Mathf.Max(distance, FitDistance(radius) * 0.85f);
                panArea = new Bounds(root.TransformPoint(new Vector3((xMin + xMax) / 2f, 0f, (zMin + zMax) / 2f)),
                    new Vector3(xMax - xMin, 0f, zMax - zMin));
            }
            else
            {
                overview.transform.localPosition = Vector3.zero;
            }
            overview.Configure("overview", distance, 0f, overviewPitch);
            if (orbit != null) orbit.RefreshScene(distance * 1.5f, panArea);
        }

        /// <summary>Distance à laquelle une sphère de ce rayon tient dans le champ de la caméra.</summary>
        private static float FitDistance(float radius)
        {
            var cam = Camera.main;
            float halfVertical = (cam != null ? cam.fieldOfView : 50f) * 0.5f * Mathf.Deg2Rad;
            float aspect = cam != null ? cam.aspect : 16f / 9f;
            float halfHorizontal = Mathf.Atan(Mathf.Tan(halfVertical) * aspect);
            float half = Mathf.Min(halfVertical, halfHorizontal);
            return radius / Mathf.Sin(half);
        }
    }
}
