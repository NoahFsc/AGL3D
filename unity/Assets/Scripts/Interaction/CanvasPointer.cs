using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace AGL3D
{
    /// <summary>
    /// Vrai quand le pointeur est sur le canvas, et pas sur un élément de la page. Dans
    /// l'Éditeur, suit le focus de la fenêtre Game.
    /// </summary>
    public static class CanvasPointer
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int AGL3D_PointerInside();

        public static bool IsInside => AGL3D_PointerInside() != 0;
#else
        public static bool IsInside => Application.isFocused;
#endif
    }
}
