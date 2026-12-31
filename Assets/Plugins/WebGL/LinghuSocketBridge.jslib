mergeInto(LibraryManager.library, {
  // The town and the full player use the same versioned, origin-local CacheStorage key.
  // Never hold a pointer into the WebAssembly heap across a Promise or memory growth.
  LinghuCityCacheBegin: function (keyPtr, source, size) {
    var id = (Module['lhCitySerial'] || 0) + 1;
    Module['lhCitySerial'] = id;
    var op = {id: id, status: 0};
    Module['lhCityOp'] = op;
    try {
      var key = UTF8ToString(keyPtr);
      var copy = source ? HEAPU8.slice(source, source + size) : null;
      window.caches.open('linghu-town-v1').then(function (cache) {
        if (copy) return cache.put(key, new Response(copy));
        return cache.match(key).then(function (hit) {
          return hit && hit.arrayBuffer();
        });
      }).then(function (data) {
        if (!copy && (!data || data.byteLength !== size)) { op.status = -1; return; }
        if (!copy) op.bytes = new Uint8Array(data);
        op.status = 1;
      }).catch(function () { op.status = -1; });
    } catch (_) { op.status = -1; }
    return id;
  },
  LinghuCityCachePoll: function (id, dest, size) {
    var op = Module['lhCityOp'];
    if (!op || op.id !== id) return -1;
    if (op.status === 0 && size > 0) return 0;
    Module['lhCityOp'] = null;
    if (op.bytes) {
      if (!dest || op.bytes.length !== size) return -1;
      HEAPU8.set(op.bytes, dest);
    }
    return op.status;
  },
  LinghuSyncCityCache: function () {
    FS.syncfs(false, function (err) {
      if (err) console.warn("City cache persistence unavailable");
    });
  },
  LinghuLogin_Begin: function (channelPtr) {
    var request = { code: null };
    Module['lhLogin'] = request;
    var channel = UTF8ToString(channelPtr);
    function finish(value) {
      if (request.code === null && Module['lhLogin'] === request) request.code = value;
    }
    try {
      var sdk = channel === 'minigame_wechat' ? wx : tt;
      sdk.login({
        success: function (res) { finish(res && typeof res.code === 'string' ? res.code : ''); },
        fail: function () { finish(''); }
      });
    } catch (_) { finish(''); }
  },

  LinghuLogin_Poll: function () {
    var request = Module['lhLogin'];
    if (!request || request.code === null) return 0;
    Module['lhLogin'] = null;
    var size = lengthBytesUTF8(request.code) + 1;
    var ptr = _malloc(size);
    stringToUTF8(request.code, ptr, size);
    return ptr;
  },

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
      var raw = (data && typeof data === "object" && "data" in data) ? data.data : data;
      var text = "";
      if (typeof raw === "string") {
        text = raw;
      } else if (raw instanceof ArrayBuffer && typeof TextDecoder !== "undefined") {
        text = new TextDecoder("utf-8").decode(raw);
      } else if (raw != null) {
        text = String(raw);
      }
      if (text) SendMessage(goName, "OnJsWebSocketMessage", text);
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
      var wrapper = {
        readyState: 0,
        send: function (msg) { if (wrapper.readyState === 1) task.send({ data: msg }); },
        close: function () { wrapper.readyState = 3; task.close({}); }
      };
      window.__lhSocket = wrapper;
      if (task.onOpen) task.onOpen(function () { wrapper.readyState = 1; onOpen(); });
      if (task.onMessage) task.onMessage(onMsg);
      if (task.onError) task.onError(onErr);
      if (task.onClose) task.onClose(function () { wrapper.readyState = 3; onClose(); });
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
    var sock = window.__lhSocket;
    if (sock && (typeof sock.readyState !== "number" || sock.readyState === 1)) {
      sock.send(msg);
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
