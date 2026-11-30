// LG webOS TV client (SSAP over websocket). Tells which app or input the TV shows, and its power state.
// Protocol reference: https://github.com/home-assistant-libs/aiowebostv (handshake.py, endpoints.py).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SweetScreen
{
    public class LgTv
    {
        public readonly string Ip;
        public string ClientKey;
        public volatile bool Connected, WaitingForPairing;
        public volatile string AppId = "", Power = "";
        public Action Changed;              // called from a background thread
        public Action<string> KeySaved;     // called from a background thread
        public volatile string LastError = "";

        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        static readonly HashSet<string> TvIps = new HashSet<string>();
        CancellationTokenSource cts;
        volatile ClientWebSocket live;                 // set while registered, for Launch
        readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1); // websocket allows one send at a time

        static LgTv()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            // The TV uses a self-signed certificate. Accept it only for the TV's own IP.
            // ponytail: no thumbprint pinning; a device spoofing the TV on the LAN could only fake the TV's app state.
            ServicePointManager.ServerCertificateValidationCallback = (sender, cert, chain, errors) =>
            {
                if (errors == SslPolicyErrors.None) return true;
                var req = sender as HttpWebRequest;
                lock (TvIps) return req != null && TvIps.Contains(req.RequestUri.Host);
            };
        }

        public LgTv(string ip, string clientKey)
        {
            Ip = ip;
            ClientKey = clientKey;
            lock (TvIps) TvIps.Add(ip);
        }

        public void Start()
        {
            Stop();
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            Task.Run(() => Loop(ct));
        }

        // Switch the TV to an app or input, e.g. "com.webos.app.hdmi4". Returns false when not connected.
        public bool Launch(string appId)
        {
            var ws = live;
            if (ws == null || !Connected) return false;
            var msg = new Dictionary<string, object> { { "id", "launch" }, { "type", "request" }, { "uri", "ssap://system.launcher/launch" },
                { "payload", new Dictionary<string, object> { { "id", appId } } } };
            Task.Run(async () => { try { await Send(ws, msg, CancellationToken.None); } catch (Exception ex) { LastError = ex.GetBaseException().Message; } });
            return true;
        }

        public void Stop()
        {
            if (cts != null) cts.Cancel();
            cts = null;
        }

        async Task Loop(CancellationToken ct)
        {
            int[] backoff = { 1, 2, 5, 10, 30 };
            int n = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Session(ct);
                    n = 0;
                }
                catch (Exception ex)
                {
                    LastError = ex.GetBaseException().Message;
                }
                Connected = false; WaitingForPairing = false; AppId = ""; Power = "";
                Fire();
                try { await Task.Delay(backoff[Math.Min(n++, backoff.Length - 1)] * 1000, ct); } catch (OperationCanceledException) { }
            }
        }

        async Task Session(CancellationToken ct)
        {
            using (var ws = await Connect(ct))
            try
            {
                bool signed = true;
                await Send(ws, Register(signed), ct);
                while (true)
                {
                    var msg = await Receive(ws, ct);
                    if (msg == null) return;
                    string type = Str(msg, "type"), id = Str(msg, "id");
                    var payload = msg.ContainsKey("payload") ? msg["payload"] as Dictionary<string, object> : null;

                    if (id == "register_0")
                    {
                        if (type == "error" && signed)
                        {
                            // Newer firmware rejects the signed manifest: retry unsigned.
                            signed = false;
                            await Send(ws, Register(signed), ct);
                        }
                        else if (type == "error")
                        {
                            throw new Exception("TV refused pairing: " + Str(msg, "error"));
                        }
                        else if (type == "registered")
                        {
                            string key = payload != null ? Str(payload, "client-key") : "";
                            if (key != "" && key != ClientKey)
                            {
                                ClientKey = key;
                                if (KeySaved != null) KeySaved(key);
                            }
                            Connected = true; WaitingForPairing = false; LastError = "";
                            live = ws;
                            await Send(ws, Subscribe("fg", "ssap://com.webos.applicationManager/getForegroundAppInfo"), ct);
                            await Send(ws, Subscribe("pw", "ssap://com.webos.service.tvpower/power/getPowerState"), ct);
                            Fire();
                        }
                        else
                        {
                            WaitingForPairing = true; // the TV shows a prompt: accept it with the remote
                            Fire();
                        }
                        continue;
                    }
                    if (payload == null) continue;
                    if (id == "fg" && payload.ContainsKey("appId")) { AppId = Str(payload, "appId"); Fire(); }
                    if (id == "pw" && payload.ContainsKey("state")) { Power = Str(payload, "state"); Fire(); }
                }
            }
            finally { live = null; }
        }

        async Task<ClientWebSocket> Connect(CancellationToken ct)
        {
            foreach (var url in new[] { "wss://" + Ip + ":3001/", "ws://" + Ip + ":3000/" })
            {
                var ws = new ClientWebSocket();
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                try
                {
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        timeout.CancelAfter(5000);
                        await ws.ConnectAsync(new Uri(url), timeout.Token);
                    }
                    return ws;
                }
                catch (Exception ex)
                {
                    LastError = url + ": " + ex.GetBaseException().Message;
                    ws.Dispose();
                    ct.ThrowIfCancellationRequested();
                }
            }
            throw new Exception("TV not reachable. " + LastError);
        }

        async Task Send(ClientWebSocket ws, object msg, CancellationToken ct)
        {
            var bytes = Encoding.UTF8.GetBytes(Json.Serialize(msg));
            await sendLock.WaitAsync(ct);
            try { await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct); }
            finally { sendLock.Release(); }
        }

        static async Task<Dictionary<string, object>> Receive(ClientWebSocket ws, CancellationToken ct)
        {
            var buf = new byte[65536];
            using (var ms = new MemoryStream())
            {
                while (true)
                {
                    var r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                    if (r.MessageType == WebSocketMessageType.Close) return null;
                    ms.Write(buf, 0, r.Count);
                    if (r.EndOfMessage) break;
                }
                return Json.DeserializeObject(Encoding.UTF8.GetString(ms.ToArray())) as Dictionary<string, object>;
            }
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v != null ? v.ToString() : "";
        }

        void Fire() { if (Changed != null) Changed(); }

        static Dictionary<string, object> Subscribe(string id, string uri)
        {
            return new Dictionary<string, object> { { "id", id }, { "type", "subscribe" }, { "uri", uri } };
        }

        // Copied from aiowebostv handshake.py. The "signed" block must stay byte-identical for the signature to match.
        static readonly string[] Permissions = {
            "LAUNCH", "LAUNCH_WEBAPP", "APP_TO_APP", "CLOSE", "TEST_OPEN", "TEST_PROTECTED", "CONTROL_AUDIO", "CONTROL_DISPLAY",
            "CONTROL_INPUT_JOYSTICK", "CONTROL_INPUT_MEDIA_RECORDING", "CONTROL_INPUT_MEDIA_PLAYBACK", "CONTROL_INPUT_TV",
            "CONTROL_POWER", "CONTROL_TV_SCREEN", "READ_APP_STATUS", "READ_CURRENT_CHANNEL", "READ_INPUT_DEVICE_LIST",
            "READ_NETWORK_STATE", "READ_RUNNING_APPS", "READ_TV_CHANNEL_LIST", "WRITE_NOTIFICATION_TOAST", "READ_POWER_STATE",
            "READ_COUNTRY_INFO", "CONTROL_INPUT_TEXT", "CONTROL_MOUSE_AND_KEYBOARD", "READ_INSTALLED_APPS", "READ_SETTINGS" };
        static readonly string[] SignedPermissions = {
            "TEST_SECURE", "CONTROL_INPUT_TEXT", "CONTROL_MOUSE_AND_KEYBOARD", "READ_INSTALLED_APPS", "READ_LGE_SDX",
            "READ_NOTIFICATIONS", "SEARCH", "WRITE_SETTINGS", "WRITE_NOTIFICATION_ALERT", "CONTROL_POWER", "READ_CURRENT_CHANNEL",
            "READ_RUNNING_APPS", "READ_UPDATE_INFO", "UPDATE_FROM_REMOTE_APP", "READ_LGE_TV_INPUT_EVENTS", "READ_TV_CURRENT_TIME" };
        const string Signature =
            "eyJhbGdvcml0aG0iOiJSU0EtU0hBMjU2Iiwia2V5SWQiOiJ0ZXN0LXNpZ25pbmctY2VydCIsInNpZ25hdHVyZVZlcnNpb24iOjF9.hrVRgjCwXVvE2OOSpDZ58hR" +
            "+59aFNwYDyjQgKk3auukd7pcegmE2CzPCa0bJ0ZsRAcKkCTJrWo5iDzNhMBWRyaMOv5zWSrthlf7G128qvIlpMT0YNY+n/FaOHE73uLrS/g7swl3/qH/BGFG2Hu4" +
            "RlL48eb3lLKqTt2xKHdCs6Cd4RMfJPYnzgvI4BNrFUKsjkcu+WD4OO2A27Pq1n50cMchmcaXadJhGrOqH5YmHdOCj5NSHzJYrsW0HPlpuAx/ECMeIZYDh6RMqaFM" +
            "2DXzdKX9NmmyqzJ3o/0lkk/N97gfVRLW5hA29yeAwaCViZNCP8iC9aO0q9fQojoa7NQnAtw==";

        Dictionary<string, object> Register(bool signed)
        {
            var manifest = new Dictionary<string, object> { { "appVersion", "1.1" }, { "manifestVersion", 1 } };
            if (signed)
            {
                manifest["permissions"] = Permissions;
                manifest["signatures"] = new[] { new Dictionary<string, object> { { "signature", Signature }, { "signatureVersion", 1 } } };
                manifest["signed"] = new Dictionary<string, object> {
                    { "appId", "com.lge.test" },
                    { "created", "20140509" },
                    { "localizedAppNames", new Dictionary<string, object> {
                        { "", "LG Remote App" },
                        { "ko-KR", "리모컨 앱" },
                        { "zxx-XX", "ЛГ Rэмotэ AПП" } } },
                    { "localizedVendorNames", new Dictionary<string, object> { { "", "LG Electronics" } } },
                    { "permissions", SignedPermissions },
                    { "serial", "2f930e2d2cfe083771f68e4fe7bb07" },
                    { "vendorId", "com.lge" } };
            }
            else
            {
                manifest["permissions"] = Permissions.Union(SignedPermissions).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            }
            var payload = new Dictionary<string, object> { { "forcePairing", false }, { "manifest", manifest }, { "pairingType", "PROMPT" } };
            if (!string.IsNullOrEmpty(ClientKey)) payload["client-key"] = ClientKey;
            return new Dictionary<string, object> { { "type", "register" }, { "id", "register_0" }, { "payload", payload } };
        }
    }
}
