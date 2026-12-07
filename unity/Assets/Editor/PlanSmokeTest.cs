using System.Collections.Generic;
using System.Linq;
using AGL3D.Bridge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Vérification du constructeur en mode Play : envoie des loadPlan à WebBridge comme le
    /// ferait la page, puis contrôle les clés, les colliders, les ouvertures des murs, les
    /// revêtements, les collisions de la pose et le retour à la démo. En batch :
    /// <c>-executeMethod AGL3D.EditorTools.PlanSmokeTest.Run</c> (sans -quit), code de sortie 0
    /// si tout passe.
    /// </summary>
    public static class PlanSmokeTest
    {
        private const string FirstPlan = @"{""type"":""loadPlan"",""payload"":{""demo"":false,
""pieces"":[{""key"":""sejour"",""label"":""Séjour"",""x"":0,""z"":0,""largeur"":5,""profondeur"":4,""revetementSol"":""parquet-chene"",""revetementMurs"":""vert-sauge""},
{""key"":""chambre-1"",""label"":""Chambre"",""x"":5,""z"":0,""largeur"":3.5,""profondeur"":4,""revetementSol"":""inconnu""},
{""key"":""entree"",""label"":""Entrée"",""x"":1,""z"":-2,""largeur"":3,""profondeur"":2}],
""objets"":[{""key"":""sejour.porte"",""type"":""porte"",""label"":""Porte"",""categorie"":""ouvrant"",""x"":2.5,""z"":0.08,""rotation"":0},
{""key"":""chambre-1.fenetre"",""type"":""fenetre"",""label"":""Fenêtre"",""categorie"":""ouvrant"",""x"":6.75,""z"":3.92,""rotation"":180},
{""key"":""sejour.compteur-eau"",""type"":""compteur-eau"",""label"":""Compteur d'eau"",""categorie"":""compteur"",""unite"":""m³"",""x"":0.08,""z"":2,""rotation"":90},
{""key"":""sejour.canape"",""type"":""canape"",""label"":""Canapé"",""categorie"":""mobilier"",""x"":2.5,""z"":2.5,""rotation"":180},
{""key"":""chambre-1.lit"",""type"":""lit"",""label"":""Lit"",""categorie"":""mobilier"",""x"":6.5,""z"":2,""rotation"":270}]}}";

        // Canapé déplacé, compteur et porte retirés, chambre agrandie avec murs bleu gris, plante ajoutée.
        private const string SecondPlan = @"{""type"":""loadPlan"",""payload"":{""demo"":false,
""pieces"":[{""key"":""sejour"",""label"":""Salon"",""x"":0,""z"":0,""largeur"":5,""profondeur"":4,""revetementSol"":""parquet-chene"",""revetementMurs"":""vert-sauge""},
{""key"":""chambre-1"",""label"":""Chambre"",""x"":5,""z"":0,""largeur"":4,""profondeur"":4,""revetementMurs"":""bleu-gris""},
{""key"":""entree"",""label"":""Entrée"",""x"":1,""z"":-2,""largeur"":3,""profondeur"":2,""revetementSol"":""carrelage""}],
""objets"":[{""key"":""chambre-1.fenetre"",""type"":""fenetre"",""label"":""Fenêtre"",""categorie"":""ouvrant"",""x"":6.75,""z"":3.92,""rotation"":180},
{""key"":""sejour.canape"",""type"":""canape"",""label"":""Canapé"",""categorie"":""mobilier"",""x"":3,""z"":2,""rotation"":90},
{""key"":""sejour.plante"",""type"":""plante"",""label"":""Plante"",""categorie"":""mobilier"",""x"":0.5,""z"":3.5,""rotation"":0},
{""key"":""chambre-1.lit"",""type"":""lit"",""label"":""Lit"",""categorie"":""mobilier"",""x"":6.5,""z"":2,""rotation"":270}]}}";

        private const string Demo = @"{""type"":""loadPlan"",""payload"":{""demo"":true}}";

        private static int frame;
        private static readonly List<string> Failures = new List<string>();
        private static GameObject sofa, livingFloor;

        private const string RunningKey = "AGL3D.PlanSmokeTest";

        [MenuItem("AGL3D/Constructeur/Vérifier en mode Play")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(MainSceneBuilder.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(RunningKey, true);
            Hook();
            EditorApplication.EnterPlaymode();
        }

        /// <summary>Le passage en mode Play peut recharger le code : on se réabonne après.</summary>
        [InitializeOnLoadMethod]
        private static void Hook()
        {
            if (!SessionState.GetBool(RunningKey, false)) return;
            frame = 0;
            Failures.Clear();
            EditorApplication.update -= Step;
            EditorApplication.update += Step;
        }

        private static void Step()
        {
            if (!EditorApplication.isPlaying) return;
            frame++;
            var bridge = WebBridge.Instance;
            switch (frame)
            {
                case 10:
                    Check(bridge != null, "WebBridge présent");
                    Check(WebBridge.Catalogue.Length >= 18, $"catalogue de {WebBridge.Catalogue.Length} objets");
                    Check(WebBridge.Revetements.Length == 8, $"{WebBridge.Revetements.Length} revêtements");
                    bridge.Receive(FirstPlan);
                    break;
                case 12:
                {
                    Expect("sejour.sol", "sejour.murs", "chambre-1.sol", "chambre-1.murs", "entree.murs",
                        "sejour.porte", "chambre-1.fenetre", "sejour.compteur-eau", "sejour.canape", "chambre-1.lit");
                    Check(InspectableElement.Find("sejour.mur-nord") == null, "plus de clé par mur");
                    Check(InspectableElement.Find("salon.sol") == null, "démo masquée");
                    Check(CameraView.Find("sejour") != null && CameraView.Find("overview") != null, "vues sejour et overview");
                    var meter = InspectableElement.Find("sejour.compteur-eau");
                    Check(meter != null && meter.GetComponent<PlanObject>().IsMeter, "compteur reconnu");
                    Check(RayElement(new Vector3(1f, 5f, 1f), Vector3.down, 10f) == "sejour.sol", "rayon vers le sol");
                    Check(RayElement(new Vector3(1f, 0.6f, 2f), Vector3.forward, 3f) == "sejour.murs", "un clic sur le mur nord touche sejour.murs");
                    Check(RayElement(new Vector3(4f, 0.6f, 2f), Vector3.right, 3f) == "sejour.murs", "un clic sur le mur est touche sejour.murs");
                    var walls = InspectableElement.Find("sejour.murs");
                    var trigger = walls != null ? walls.GetComponent<Collider>() : null;
                    Check(trigger != null && trigger.isTrigger && Mathf.Abs(trigger.bounds.center.z - 3.96f) < 0.01f, "déclencheur des murs sur le mur nord");

                    // Revêtements : parquet et vert sauge au séjour, défauts à la chambre (id inconnu).
                    Check(Materials("sejour.sol").Any(m => m.StartsWith("Parquet_")), "parquet chêne au séjour");
                    Check(Materials("sejour.murs").Contains("MurChambre_Peinture"), "murs vert sauge au séjour");
                    Check(Materials("chambre-1.sol").SequenceEqual(new[] { "Plan_Sol" }), "sol uni par défaut (id inconnu)");
                    Check(Materials("chambre-1.murs").Contains("Plan_Mur") && !Materials("chambre-1.murs").Contains("MurChambre_Peinture"), "murs blancs par défaut");

                    // Ouvertures : la porte coupe le mur sud du séjour et le mur nord de l'entrée.
                    Check(!WallHit(new Vector3(2.5f, 0.6f, 0.6f), Vector3.back, 1.2f), "porte : séjour et entrée ouverts");
                    Check(WallHit(new Vector3(1.5f, 0.6f, 0.6f), Vector3.back, 1.2f), "mur plein à côté de la porte");
                    Check(!WallHit(new Vector3(6.75f, 0.8f, 3.5f), Vector3.forward, 1f), "fenêtre : mur ouvert à 0,8 m");
                    Check(WallHit(new Vector3(6.75f, 0.2f, 3.5f), Vector3.forward, 1f), "fenêtre : allège sous la fenêtre");

                    sofa = InspectableElement.Find("sejour.canape")?.gameObject;
                    livingFloor = InspectableElement.Find("sejour.sol")?.gameObject;
                    LogKeys();

                    // Collisions : une fenêtre sur le compteur est refusée, plus loin elle passe.
                    var tool = Object.FindAnyObjectByType<PlacementTool>();
                    bridge.Receive(@"{""type"":""startPlacing"",""payload"":{""type"":""fenetre"",""key"":""""}}");
                    Check(tool != null && !tool.EvaluateAt(new Vector3(0.3f, 0f, 2f)), "fenêtre sur le compteur refusée");
                    Check(tool != null && tool.EvaluateAt(new Vector3(0.3f, 0f, 0.9f)), "fenêtre à côté du compteur acceptée");
                    Check(tool != null && !tool.EvaluateAt(new Vector3(-3f, 0f, -3f)), "hors des pièces refusé");
                    bridge.Receive(@"{""type"":""stopPlacing"",""payload"":{}}");
                    bridge.Receive(SecondPlan);
                    break;
                }
                case 14:
                {
                    Expect("sejour.plante", "chambre-1.murs", "sejour.canape");
                    Check(InspectableElement.Find("sejour.compteur-eau") == null, "compteur retiré");
                    var moved = InspectableElement.Find("sejour.canape");
                    Check(moved != null && moved.gameObject == sofa, "canapé déplacé sans être recréé");
                    Check(moved != null && Vector3.Distance(moved.transform.position, new Vector3(3f, 0f, 2f)) < 0.01f, "canapé à sa nouvelle place");
                    Check(InspectableElement.Find("sejour.sol")?.gameObject == livingFloor, "sol du séjour gardé");
                    Check(WallHit(new Vector3(2.5f, 0.6f, 0.6f), Vector3.back, 1.2f), "porte retirée : murs refermés");
                    Check(WallHit(new Vector3(8.5f, 0.6f, 2f), Vector3.right, 1f), "mur est de la chambre agrandie");
                    Check(!WallHit(new Vector3(8.2f, 0.6f, 2f), Vector3.right, 0.5f), "ancien mur est retiré");
                    Check(Materials("chambre-1.murs").Contains("MurCuisine_Peinture"), "murs bleu gris à la chambre");
                    Check(Materials("entree.sol").Contains("CarrelageCuisine_Clair"), "carrelage à l'entrée");
                    LogKeys();
                    bridge.Receive(@"{""type"":""startPlacing"",""payload"":{""type"":""lit"",""key"":""chambre-1.lit""}}");
                    break;
                }
                case 16:
                    Check(PlacementTool.IsPlacing, "pose lancée");
                    Check(InspectableElement.Find("chambre-1.lit") == null, "lit masqué pendant le déplacement");
                    var tool2 = Object.FindAnyObjectByType<PlacementTool>();
                    Check(tool2.EvaluateAt(new Vector3(6.5f, 0f, 2f)), "le lit déplacé ne se heurte pas à lui-même");
                    bridge.Receive(@"{""type"":""stopPlacing"",""payload"":{}}");
                    break;
                case 18:
                    Check(!PlacementTool.IsPlacing, "pose annulée");
                    Check(InspectableElement.Find("chambre-1.lit") != null, "lit réaffiché");
                    bridge.Receive(Demo);
                    break;
                case 20:
                    Check(InspectableElement.Find("salon.sol") != null, "démo réaffichée");
                    Check(InspectableElement.Find("sejour.sol") == null, "logement retiré");
                    LogKeys();
                    Finish();
                    break;
            }
        }

        /// <summary>Clé de l'élément touché en premier par le rayon (déclencheurs ignorés), ou null.</summary>
        private static string RayElement(Vector3 origin, Vector3 direction, float distance)
        {
            if (!Physics.Raycast(origin, direction, out var hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return null;
            return hit.collider.GetComponentInParent<InspectableElement>()?.Key;
        }

        /// <summary>Vrai si le rayon touche un morceau de mur (CameraObstacle).</summary>
        private static bool WallHit(Vector3 origin, Vector3 direction, float distance)
        {
            return Physics.RaycastAll(origin, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(h => h.collider.GetComponent<CameraObstacle>() != null);
        }

        /// <summary>Noms des matériaux des rendus actifs de l'élément.</summary>
        private static string[] Materials(string key)
        {
            var element = InspectableElement.Find(key);
            if (element == null) return new string[0];
            return element.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials)
                .Where(m => m != null).Select(m => m.name).Distinct().ToArray();
        }

        private static void Expect(params string[] keys)
        {
            foreach (var key in keys) Check(InspectableElement.Find(key) != null, $"clé {key}");
        }

        private static void Check(bool ok, string what)
        {
            if (!ok) Failures.Add(what);
            Debug.Log($"[PlanSmokeTest] {(ok ? "OK" : "ÉCHEC")} {what}");
        }

        private static void LogKeys()
        {
            Debug.Log("[PlanSmokeTest] Clés : " + string.Join(", ", InspectableElement.All.Select(e => e.Key)));
        }

        private static void Finish()
        {
            EditorApplication.update -= Step;
            SessionState.EraseBool(RunningKey);
            Debug.Log(Failures.Count == 0 ? "[PlanSmokeTest] Tout passe." : $"[PlanSmokeTest] {Failures.Count} échec(s) : {string.Join(" ; ", Failures)}");
            int code = Failures.Count == 0 ? 0 : 1;
            EditorApplication.ExitPlaymode();
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
