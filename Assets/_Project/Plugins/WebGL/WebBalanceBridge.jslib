mergeInto(LibraryManager.library, {
  CG_NotifyReady: function (defaultsJsonPtr, activeJsonPtr) {
    try {
      var defaultsJson = UTF8ToString(defaultsJsonPtr);
      var activeJson = UTF8ToString(activeJsonPtr);
      if (typeof window !== "undefined" && typeof window.onClickergochiReady === "function") {
        window.onClickergochiReady(defaultsJson, activeJson);
      }
    } catch (e) {
      console.error("[WebBalanceBridge.jslib] CG_NotifyReady error:", e);
    }
  },

  CG_SendTelemetry: function (jsonPtr) {
    try {
      var json = UTF8ToString(jsonPtr);
      if (typeof window !== "undefined" && typeof window.onClickergochiTelemetry === "function") {
        window.onClickergochiTelemetry(json);
      }
    } catch (e) {
      console.error("[WebBalanceBridge.jslib] CG_SendTelemetry error:", e);
    }
  },

  CG_SendBalance: function (jsonPtr) {
    try {
      var json = UTF8ToString(jsonPtr);
      if (typeof window !== "undefined" && typeof window.onClickergochiBalance === "function") {
        window.onClickergochiBalance(json);
      }
    } catch (e) {
      console.error("[WebBalanceBridge.jslib] CG_SendBalance error:", e);
    }
  },

  CG_SendEvent: function (kindPtr, messagePtr) {
    try {
      var kind = UTF8ToString(kindPtr);
      var message = UTF8ToString(messagePtr);
      if (typeof window !== "undefined" && typeof window.onClickergochiEvent === "function") {
        window.onClickergochiEvent(kind, message);
      }
    } catch (e) {
      console.error("[WebBalanceBridge.jslib] CG_SendEvent error:", e);
    }
  }
});
