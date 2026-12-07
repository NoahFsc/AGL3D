// Messages Unity -> page : un CustomEvent `agl3d` sur le canvas, detail = { type, payload }.
mergeInto(LibraryManager.library, {
  AGL3D_Emit: function (typePtr, jsonPtr) {
    var type = UTF8ToString(typePtr);
    var json = UTF8ToString(jsonPtr);
    var payload = null;
    if (json) {
      try {
        payload = JSON.parse(json);
      } catch (e) {
        console.error('[AGL3D] payload JSON invalide pour « ' + type + ' »', e);
        return;
      }
    }
    var canvas = Module.canvas;
    if (!canvas) {
      console.warn('[AGL3D] Module.canvas indisponible, message « ' + type + ' » perdu');
      return;
    }
    canvas.dispatchEvent(new CustomEvent('agl3d', { detail: { type: type, payload: payload } }));
  },

  // Vrai quand le pointeur est sur le canvas, et pas sur un élément de la page posé dessus.
  AGL3D_PointerInside: function () {
    var canvas = Module.canvas;
    if (!canvas) return 1;
    if (!canvas.agl3dPointer) {
      var state = { inside: false };
      var enter = function () { state.inside = true; };
      var leave = function () { state.inside = false; };
      canvas.addEventListener('pointerenter', enter);
      canvas.addEventListener('pointermove', enter);
      canvas.addEventListener('pointerdown', enter);
      canvas.addEventListener('pointerleave', leave);
      window.addEventListener('blur', leave);
      canvas.agl3dPointer = state;
    }
    return canvas.agl3dPointer.inside ? 1 : 0;
  },
});
