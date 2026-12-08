mergeInto(LibraryManager.library, {
  LinghuWS_DetectRuntime: function () {
    var runtime = "webgl_standard";
    if (typeof wx !== "undefined" && wx.connectSocket) runtime = "minigame_wechat";
    else if (typeof tt !== "undefined" && tt.connectSocket) runtime = "minigame_douyin";
    else if (typeof ks !== "undefined" && ks.connectSocket) runtime = "minigame_kuaishou";
    else if (typeof qq !== "undefined" && qq.connectSocket) runtime = "minigame_qq";
    else if (typeof my !== "undefined" && my.connectSocket) runtime = "minigame_alipay";
    else if (typeof qg !== "undefined" && qg.connectSocket) runtime = "minigame_quickgame";
    else if (typeof window !== "undefined" && window.Telegram && window.Telegram.WebApp) runtime = "web_telegram";
    else if (typeof window !== "undefined" && window.ytgame) runtime = "web_youtube_playables";
    else if (typeof window !== "undefined" && window.PokiSDK) runtime = "web_poki";
    var len = lengthBytesUTF8(runtime) + 1;
    var buf = _malloc(len);
    stringToUTF8(runtime, buf, len);
    return buf;
  },

  LinghuWS_Connect: function (urlPtr, goNamePtr) {
    var url = UTF8ToString(urlPtr);
    var goName = UTF8ToString(goNamePtr);
    if (window.__lhSocket) {
      try { window.__lhSocket.close(); } catch (e) {}
      window.__lhSocket = null;
    }

    var onOpen = function () { SendMessage(goName, "OnJsWebSocketOpen", ""); };
    var onMsg = function (data) {
      var text = typeof data === "string" ? data : (data && data.data ? String(data.data) : "");
      SendMessage(goName, "OnJsWebSocketMessage", text);
    };
    var onErr = function (err) { SendMessage(goName, "OnJsWebSocketError", String(err || "ws error")); };
    var onClose = function () { SendMessage(goName, "OnJsWebSocketClose", ""); };

    var sdk = (typeof wx !== "undefined" && wx.connectSocket) ? wx
      : (typeof tt !== "undefined" && tt.connectSocket) ? tt
      : (typeof ks !== "undefined" && ks.connectSocket) ? ks
      : (typeof qq !== "undefined" && qq.connectSocket) ? qq
      : (typeof my !== "undefined" && my.connectSocket) ? my
      : (typeof qg !== "undefined" && qg.connectSocket) ? qg
      : null;

    if (sdk) {
      var task = sdk.connectSocket({ url: url });
      window.__lhSocket = {
        send: function (msg) { task.send({ data: msg }); },
        close: function () { task.close({}); }
      };
      if (task.onOpen) task.onOpen(onOpen);
      if (task.onMessage) task.onMessage(onMsg);
      if (task.onError) task.onError(onErr);
      if (task.onClose) task.onClose(onClose);
      return 1;
    }

    var ws = new WebSocket(url);
    window.__lhSocket = ws;
    ws.onopen = onOpen;
    ws.onmessage = function (ev) { onMsg(ev.data); };
    ws.onerror = onErr;
    ws.onclose = onClose;
    return 1;
  },

  LinghuWS_Send: function (msgPtr) {
    var msg = UTF8ToString(msgPtr);
    if (window.__lhSocket) {
      window.__lhSocket.send(msg);
      return 1;
    }
    return 0;
  },

  LinghuWS_Close: function () {
    if (window.__lhSocket) {
      try { window.__lhSocket.close(); } catch (e) {}
      window.__lhSocket = null;
    }
  }
});
