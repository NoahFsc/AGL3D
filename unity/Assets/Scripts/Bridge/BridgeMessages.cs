using System;

namespace AGL3D.Bridge
{
    // Messages du contrat Vue <-> Unity (docs/contrat-messages.md), miroir de web/src/types/bridge.ts.
    // Champs publics aux noms du JSON, pour JsonUtility.

    /// <summary>Enveloppe lue en premier pour connaître le type du message.</summary>
    [Serializable]
    internal class MessageHeader
    {
        public string type;
    }

    /// <summary>Enveloppe typée : <c>{ "type": "...", "payload": { ... } }</c>.</summary>
    [Serializable]
    internal class Message<T>
    {
        public string type;
        public T payload;
    }

    /* ----------------------------- Vue -> Unity ----------------------------- */

    [Serializable]
    public class InitPayload
    {
        public string dossierId;
        /// <summary>"accueil" | "entree" | "sortie" | "comparer" | "construction"</summary>
        public string mode;
    }

    /// <summary>Repère affiché sur un élément noté.</summary>
    [Serializable]
    public class PointData
    {
        public string key;
        public string label;
        /// <summary>"bon" | "usage" | "mauvais", ou vide si l'élément n'est pas noté.</summary>
        public string etat;
        /// <summary>En mode Comparer, l'élément passe progressivement au rouge.</summary>
        public bool degrade;
        /// <summary>Vrai : pas d'étiquette (porte intérieure). Le passage au rouge reste.</summary>
        public bool sansEtiquette;
    }

    [Serializable]
    public class SetPointsPayload
    {
        public PointData[] points;
    }

    [Serializable]
    public class FocusRoomPayload
    {
        /// <summary>Clé de pièce ("salon"…) ou "overview".</summary>
        public string room;
    }

    [Serializable]
    public class FocusElementPayload
    {
        public string key;
    }

    [Serializable]
    public class SelectPayload
    {
        /// <summary>Clé d'élément, ou vide/null pour désélectionner.</summary>
        public string key;
    }

    [Serializable]
    public class RabbitControlPayload
    {
        /// <summary>Vrai : le lapin se pilote au clavier et la caméra le suit.</summary>
        public bool actif;
    }

    /// <summary>Pièce du plan d'un logement construit (docs/constructeur.md), en mètres.</summary>
    [Serializable]
    public class PlanRoom
    {
        public string key;
        public string label;
        /// <summary>Coin sud-ouest de l'emprise : x vers l'est, z vers le nord.</summary>
        public float x;
        public float z;
        /// <summary>Le long de x.</summary>
        public float largeur;
        /// <summary>Le long de z.</summary>
        public float profondeur;
        /// <summary>Id d'un revêtement de sol ; vide ou inconnu : revêtement par défaut.</summary>
        public string revetementSol;
        /// <summary>Id d'un revêtement de murs (faces intérieures) ; vide ou inconnu : défaut.</summary>
        public string revetementMurs;
    }

    /// <summary>Objet du catalogue posé dans le plan.</summary>
    [Serializable]
    public class PlanItem
    {
        /// <summary>"&lt;pieceKey&gt;.&lt;suffixe&gt;".</summary>
        public string key;
        /// <summary>Id du catalogue, ex. "lit".</summary>
        public string type;
        public string label;
        public string categorie;
        public string unite;
        /// <summary>Point d'ancrage : centre de l'emprise au sol, ou point du mur pour un objet mural.</summary>
        public float x;
        public float z;
        /// <summary>Degrés autour de y : 0, 90, 180 ou 270.</summary>
        public float rotation;
    }

    [Serializable]
    public class LoadPlanPayload
    {
        /// <summary>Vrai : affiche l'appartement de démo et ignore le reste.</summary>
        public bool demo;
        public PlanRoom[] pieces;
        public PlanItem[] objets;
    }

    [Serializable]
    public class StartPlacingPayload
    {
        /// <summary>Id du catalogue de l'objet à poser.</summary>
        public string type;
        /// <summary>Vide pour un nouvel objet, sinon clé de l'objet déplacé.</summary>
        public string key;
    }

    /// <summary>Annule la pose en cours. Reçu comme <c>{}</c>.</summary>
    [Serializable]
    public class StopPlacingPayload
    {
    }

    /* ----------------------------- Unity -> Vue ----------------------------- */

    /// <summary>Entrée du catalogue des objets à poser, envoyée dans ready.</summary>
    [Serializable]
    public class CatalogueItem
    {
        public string id;
        public string label;
        public string categorie;
        /// <summary>Vide sauf pour les compteurs.</summary>
        public string unite;
        /// <summary>Vrai : l'objet se pose dos à un mur.</summary>
        public bool mural;
        /// <summary>
        /// Emprise au sol sans rotation, relative au point d'ancrage, en mètres : x le long du
        /// mur, z vers l'intérieur de la pièce (dos de l'objet mural en z = 0).
        /// </summary>
        public float xMin;
        public float xMax;
        public float zMin;
        public float zMax;
    }

    /// <summary>Revêtement de sol ou de murs proposé pour une pièce, envoyé dans ready.</summary>
    [Serializable]
    public class FinishItem
    {
        public string id;
        public string label;
        /// <summary>"sol" | "murs"</summary>
        public string cible;
    }

    [Serializable]
    public class ReadyPayload
    {
        public string[] keys;
        public CatalogueItem[] catalogue;
        public FinishItem[] revetements;
    }

    /// <summary>Clés des éléments présents après un loadPlan.</summary>
    [Serializable]
    public class PlanLoadedPayload
    {
        public string[] keys;
    }

    /// <summary>Objet posé par un clic pendant la pose.</summary>
    [Serializable]
    public class PlacedPayload
    {
        /// <summary>Celle de startPlacing : vide pour un nouvel objet.</summary>
        public string key;
        public string type;
        /// <summary>Pièce qui contient le point d'ancrage.</summary>
        public string room;
        public float x;
        public float z;
        public float rotation;
    }

    /// <summary>Échap pendant la pose. Sérialisé en <c>{}</c>.</summary>
    [Serializable]
    public class PlacingCancelledPayload
    {
    }

    [Serializable]
    public class PointSelectedPayload
    {
        public string key;
        /// <summary>Position normalisée [0..1] dans le canvas, origine en haut à gauche.</summary>
        public float x;
        public float y;
    }

    /// <summary>Clic dans le vide : la page ferme la fiche. Sérialisé en <c>{}</c>.</summary>
    [Serializable]
    public class DeselectedPayload
    {
    }

    [Serializable]
    public class RoomChangedPayload
    {
        public string room;
    }
}
