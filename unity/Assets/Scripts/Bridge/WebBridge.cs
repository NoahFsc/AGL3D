using System;
using System.Collections;
using System.Linq;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace AGL3D.Bridge
{
    /// <summary>
    /// Reçoit les messages de la page et les redistribue en événements C#, puis envoie ceux de
    /// Unity. Posé sur le GameObject "WebBridge", que la page appelle avec SendMessage.
    /// </summary>
    [DisallowMultipleComponent]
    public class WebBridge : MonoBehaviour
    {
        public const string GameObjectName = "WebBridge";

        public static WebBridge Instance { get; private set; }

        public event Action<InitPayload> InitReceived;
        public event Action<SetPointsPayload> SetPointsReceived;
        public event Action<FocusRoomPayload> FocusRoomReceived;
        public event Action<FocusElementPayload> FocusElementReceived;
        public event Action<SelectPayload> SelectReceived;
        public event Action<RabbitControlPayload> RabbitControlReceived;
        public event Action<LoadPlanPayload> LoadPlanReceived;
        public event Action<StartPlacingPayload> StartPlacingReceived;
        public event Action<StopPlacingPayload> StopPlacingReceived;

        /// <summary>Catalogue des objets à poser, envoyé dans ready. Fourni par le constructeur.</summary>
        public static CatalogueItem[] Catalogue { get; set; } = Array.Empty<CatalogueItem>();

        /// <summary>Revêtements des pièces construites, envoyés dans ready. Fournis par le constructeur.</summary>
        public static RevetementItem[] Revetements { get; set; } = Array.Empty<RevetementItem>();

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void AGL3D_Emit(string type, string json);
#endif

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("[WebBridge] Plusieurs WebBridge dans la scène, celui-ci est désactivé.", this);
                enabled = false;
                return;
            }
            Instance = this;

            if (gameObject.name != GameObjectName)
            {
                Debug.LogWarning($"[WebBridge] GameObject renommé en \"{GameObjectName}\" (requis par SendMessage).", this);
                gameObject.name = GameObjectName;
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            // Le clavier reste aux champs de la page.
            WebGLInput.captureAllKeyboardInput = false;
#endif
        }

        private IEnumerator Start()
        {
            // Une image d'attente : tous les scripts se sont abonnés avant que la page réponde.
            yield return null;
            Emit("ready", new ReadyPayload
            {
                keys = InspectableElement.All.Select(e => e.Key).ToArray(),
                catalogue = Catalogue ?? Array.Empty<CatalogueItem>(),
                revetements = Revetements ?? Array.Empty<RevetementItem>(),
            });
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Appelé par Vue via SendMessage. Reçoit <c>{ "type": "...", "payload": { ... } }</c>.</summary>
        public void Receive(string json)
        {
            MessageHeader header;
            try
            {
                header = JsonUtility.FromJson<MessageHeader>(json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[WebBridge] JSON invalide : {json}\n{e}");
                return;
            }

            switch (header?.type)
            {
                case "init": Dispatch(json, InitReceived); break;
                case "setPoints": Dispatch(json, SetPointsReceived); break;
                case "focusRoom": Dispatch(json, FocusRoomReceived); break;
                case "focusElement": Dispatch(json, FocusElementReceived); break;
                case "select": Dispatch(json, SelectReceived); break;
                case "controleLapin": Dispatch(json, RabbitControlReceived); break;
                case "loadPlan": Dispatch(json, LoadPlanReceived); break;
                case "startPlacing": Dispatch(json, StartPlacingReceived); break;
                case "stopPlacing": Dispatch(json, StopPlacingReceived); break;
                default:
                    Debug.LogWarning($"[WebBridge] Type de message inconnu : \"{header?.type}\"");
                    break;
            }
        }

        private static void Dispatch<T>(string json, Action<T> handler)
        {
            var message = JsonUtility.FromJson<Message<T>>(json);
            if (handler == null)
            {
                Debug.LogWarning($"[WebBridge] Aucun abonné pour \"{message.type}\".");
                return;
            }
            handler(message.payload);
        }

        /* ----------------------------- Unity -> Vue ----------------------------- */

        /// <summary>Envoie un message à la page (simple log dans l'Éditeur).</summary>
        public static void Emit(string type, object payload)
        {
            var json = payload != null ? JsonUtility.ToJson(payload) : string.Empty;
#if UNITY_WEBGL && !UNITY_EDITOR
            AGL3D_Emit(type, json);
#else
            Debug.Log($"[WebBridge] Emit {type} {json}");
#endif
        }

        /// <summary>Envoie pointSelected avec la position du clic, normalisée et origine en haut à gauche.</summary>
        public static void EmitPointSelected(string key, Vector2 screenPosition)
        {
            Emit("pointSelected", new PointSelectedPayload
            {
                key = key,
                x = Mathf.Clamp01(screenPosition.x / Screen.width),
                y = Mathf.Clamp01(1f - screenPosition.y / Screen.height),
            });
        }

        /// <summary>Clic dans le vide : demande à la page de fermer la fiche.</summary>
        public static void EmitDeselected()
        {
            Emit("deselected", new DeselectedPayload());
        }

        public static void EmitRoomChanged(string room)
        {
            Emit("roomChanged", new RoomChangedPayload { room = room });
        }

        /// <summary>Après un loadPlan : clés des éléments présents.</summary>
        public static void EmitPlanLoaded(string[] keys)
        {
            Emit("planLoaded", new PlanLoadedPayload { keys = keys });
        }
    }
}
