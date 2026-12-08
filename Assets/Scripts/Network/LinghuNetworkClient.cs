using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Linghu.Network
{
    /// <summary>
    /// Cross-platform HTTPS + WSS/WS client. Zero raw TCP socket usage:
    /// uses UnityWebRequest + ClientWebSocket on PC/Mobile/Console and LinghuSocketBridge.jslib on WebGL/MiniGames.
    /// </summary>
    public sealed class LinghuNetworkClient : MonoBehaviour
    {
        public string PlatformBaseUrl = "http://127.0.0.1:19480";
        public string AuthToken { get; set; } = "";
        public bool IsBattleConnected { get; private set; }

        public event Action<BattleSnapshotDto> OnBattleSnapshot;
        public event Action<string> OnStatusLog;

        private readonly ConcurrentQueue<string> _incomingMessages = new ConcurrentQueue<string>();
        private ClientWebSocket _ws;
        private CancellationTokenSource _wsCts;
        private int _cmdSeq;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int LinghuWS_Connect(string url, string goName);
        [DllImport("__Internal")] private static extern int LinghuWS_Send(string msg);
        [DllImport("__Internal")] private static extern void LinghuWS_Close();
#endif

        public IEnumerator GetJson<T>(string path, Action<bool, T, string> cb)
        {
            using var req = UnityWebRequest.Get(PlatformBaseUrl.TrimEnd('/') + path);
            if (!string.IsNullOrEmpty(AuthToken))
                req.SetRequestHeader("Authorization", "Bearer " + AuthToken);
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                cb?.Invoke(false, default, req.error);
                yield break;
            }
            try
            {
                cb?.Invoke(true, JsonUtility.FromJson<T>(req.downloadHandler.text), "");
            }
            catch (Exception ex)
            {
                cb?.Invoke(false, default, ex.Message);
            }
        }

        public IEnumerator PostJson<TReq, TResp>(string path, TReq payload, Action<bool, TResp, string> cb)
        {
            string json = JsonUtility.ToJson(payload);
            byte[] raw = Encoding.UTF8.GetBytes(json);
            using var req = new UnityWebRequest(PlatformBaseUrl.TrimEnd('/') + path, UnityWebRequest.kHttpVerbPOST);
            req.uploadHandler = new UploadHandlerRaw(raw);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            if (!string.IsNullOrEmpty(AuthToken))
                req.SetRequestHeader("Authorization", "Bearer " + AuthToken);
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                cb?.Invoke(false, default, $"{req.responseCode}: {req.downloadHandler.text}");
                yield break;
            }
            try
            {
                cb?.Invoke(true, JsonUtility.FromJson<TResp>(req.downloadHandler.text), "");
            }
            catch (Exception ex)
            {
                cb?.Invoke(false, default, ex.Message);
            }
        }

        public void ConnectBattle(string wsUrl, string roomId, string ticket)
        {
            DisconnectBattle();
            string fullUrl = $"{wsUrl}?room_id={UnityWebRequest.EscapeURL(roomId)}&ticket={UnityWebRequest.EscapeURL(ticket)}";
#if UNITY_WEBGL && !UNITY_EDITOR
            LinghuWS_Connect(fullUrl, gameObject.name);
#else
            _wsCts = new CancellationTokenSource();
            _ = ConnectNativeAsync(fullUrl, _wsCts.Token);
#endif
        }

        public void SendBattleCommand(string cmd, string dir = "", string emoteId = "")
        {
            if (!IsBattleConnected) return;
            _cmdSeq++;
            string json = JsonUtility.ToJson(new BattleCmdDto { cmd = cmd, dir = dir, seq = _cmdSeq, emote_id = emoteId });
#if UNITY_WEBGL && !UNITY_EDITOR
            LinghuWS_Send(json);
#else
            if (_ws != null && _ws.State == WebSocketState.Open)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                _ = _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
            }
#endif
        }

        public void DisconnectBattle()
        {
            IsBattleConnected = false;
#if UNITY_WEBGL && !UNITY_EDITOR
            LinghuWS_Close();
#else
            try
            {
                _wsCts?.Cancel();
                _ws?.Dispose();
            }
            catch { }
            _ws = null;
            _wsCts = null;
#endif
        }

        private async Task ConnectNativeAsync(string url, CancellationToken ct)
        {
            try
            {
                _ws = new ClientWebSocket();
                await _ws.ConnectAsync(new Uri(url), ct);
                IsBattleConnected = true;
                _incomingMessages.Enqueue("{\"type\":\"_connected\"}");
                var buf = new byte[64 * 1024];
                while (!ct.IsCancellationRequested && _ws.State == WebSocketState.Open)
                {
                    var ms = new System.IO.MemoryStream();
                    WebSocketReceiveResult res;
                    do
                    {
                        res = await _ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                        if (res.MessageType == WebSocketMessageType.Close)
                        {
                            IsBattleConnected = false;
                            return;
                        }
                        ms.Write(buf, 0, res.Count);
                    } while (!res.EndOfMessage);
                    _incomingMessages.Enqueue(Encoding.UTF8.GetString(ms.ToArray()));
                }
            }
            catch (Exception ex)
            {
                IsBattleConnected = false;
                _incomingMessages.Enqueue("{\"type\":\"_error\",\"phase\":\"" + ex.Message.Replace("\"", "'") + "\"}");
            }
        }

        // JS WebSocket callbacks (WebGL / WeChat / Douyin / Kuaishou / Poki / YouTube Playables)
        public void OnJsWebSocketOpen(string _)
        {
            IsBattleConnected = true;
            OnStatusLog?.Invoke("WSS 实时战斗连接已建立");
        }

        public void OnJsWebSocketMessage(string text) => _incomingMessages.Enqueue(text);
        public void OnJsWebSocketError(string err) => OnStatusLog?.Invoke("WSS 连接异常: " + err);
        public void OnJsWebSocketClose(string _) => IsBattleConnected = false;

        private void Update()
        {
            while (_incomingMessages.TryDequeue(out string msg))
            {
                if (msg.Contains("\"_connected\""))
                {
                    OnStatusLog?.Invoke("实时战斗服连接成功");
                    continue;
                }
                if (msg.Contains("\"_error\""))
                {
                    OnStatusLog?.Invoke("实时战斗连接断开，可一键重连");
                    continue;
                }
                try
                {
                    var snap = JsonUtility.FromJson<BattleSnapshotDto>(msg);
                    OnBattleSnapshot?.Invoke(snap);
                }
                catch { }
            }
        }

        private void OnDestroy() => DisconnectBattle();
    }
}
