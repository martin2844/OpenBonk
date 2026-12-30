mergeInto(LibraryManager.library, {
  OpenBonkHasTouchScreen: function () {
    return navigator.maxTouchPoints > 0 && window.matchMedia("(pointer: coarse)").matches ? 1 : 0;
  },
  OpenBonkResumePointerLock: function () {
    var canvas = Module.canvas;
    if (!canvas || !document.hasFocus() || document.visibilityState !== 'visible' ||
        document.pointerLockElement === canvas || !canvas.requestPointerLock) return;
    // Do not steal the pointer after Escape or an unrelated focus change.
    if (navigator.userActivation && !navigator.userActivation.isActive) return;
    try {
      var request = canvas.requestPointerLock();
      if (request && request.catch) request.catch(function () {
        console.info('OpenBonk: click inside the game to resume mouse control.');
      });
    } catch (error) {
      console.info('OpenBonk: click inside the game to resume mouse control.');
    }
  }
});
