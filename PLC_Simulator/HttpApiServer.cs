using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace PLC_Simulator
{
    public class HttpApiServer : IDisposable
    {
        private readonly ModbusDataStore _store;
        private readonly HttpListener _listener;
        private Thread _thread;
        private volatile bool _running;
        private readonly string _webRoot;

        // SSE 客户端管理 —— 用于实时推送
        private readonly ConcurrentDictionary<Guid, SseClient> _sseClients
            = new ConcurrentDictionary<Guid, SseClient>();

        private class SseClient
        {
            public HttpListenerResponse Response;
        }

        public HttpApiServer(ModbusDataStore store, int port, string webRoot)
        {
            _store = store;
            _webRoot = webRoot;
            _listener = new HttpListener();
            _listener.Prefixes.Add("http://localhost:" + port + "/");
            _listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
        }

        public void Start()
        {
            _running = true;
            _listener.Start();
            _thread = new Thread(ListenLoop) { IsBackground = true, Name = "HttpAPI" };
            _thread.Start();
            Console.WriteLine("[HTTP API] http://127.0.0.1:8080/");
        }

        public void Stop()
        {
            _running = false;
            try { _listener?.Stop(); } catch { }
        }

        /// <summary>由 PLC 主循环调用，向所有 Web 客户端实时推送数据</summary>
        public void BroadcastToSse()
        {
            if (_sseClients.IsEmpty) return;
            string json = BuildSnapshot();
            byte[] data = Encoding.UTF8.GetBytes("data:" + json + "\n\n");

            foreach (var kv in _sseClients)
            {
                try
                {
                    kv.Value.Response.OutputStream.Write(data, 0, data.Length);
                    kv.Value.Response.OutputStream.Flush();
                }
                catch
                {
                    _sseClients.TryRemove(kv.Key, out _);
                }
            }
        }

        private void ListenLoop()
        {
            while (_running)
            {
                try
                {
                    var ctx = _listener.GetContext();
                    ThreadPool.QueueUserWorkItem(_ => HandleRequest(ctx));
                }
                catch (HttpListenerException) { break; }
                catch (Exception) { }
            }
        }

        private void HandleRequest(HttpListenerContext ctx)
        {
            try
            {
                var req = ctx.Request;
                var resp = ctx.Response;
                resp.AddHeader("Access-Control-Allow-Origin", "*");
                resp.AddHeader("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
                resp.AddHeader("Access-Control-Allow-Headers", "Content-Type");

                if (req.HttpMethod == "OPTIONS")
                {
                    resp.StatusCode = 204;
                    resp.Close();
                    return;
                }

                string path = req.Url.AbsolutePath.ToLower();

                // SSE 实时流
                if (path == "/api/stream")
                {
                    HandleSse(ctx);
                    return;
                }

                if (path == "/api/snapshot")           ServeJson(resp, BuildSnapshot());
                else if (path == "/api/toggle" && req.HttpMethod == "POST")
                {
                    int coil = int.Parse(req.QueryString["coil"] ?? "0");
                    bool current = _store.ReadCoil(coil);
                    _store.WriteCoil(coil, !current);
                    ServeJson(resp, BuildSnapshot());
                }
                else if (path == "/api/reset" && req.HttpMethod == "POST")
                {
                    for (int i = 0; i < 7; i++) _store.WriteCoil(i, false);
                    ServeJson(resp, BuildSnapshot());
                }
                else ServeStatic(resp, req.Url.AbsolutePath);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[HTTP] Error: {ex.Message}");
            }
        }

        private void HandleSse(HttpListenerContext ctx)
        {
            var resp = ctx.Response;
            resp.ContentType = "text/event-stream";
            resp.Headers.Add("Cache-Control", "no-cache");
            resp.Headers.Add("Connection", "keep-alive");
            resp.SendChunked = true;

            var clientId = Guid.NewGuid();
            var client = new SseClient { Response = resp };
            _sseClients.TryAdd(clientId, client);

            // 立即推送一次当前数据
            byte[] hello = Encoding.UTF8.GetBytes("data:" + BuildSnapshot() + "\n\n");
            try
            {
                resp.OutputStream.Write(hello, 0, hello.Length);
                resp.OutputStream.Flush();
            }
            catch { _sseClients.TryRemove(clientId, out _); return; }

            // 保持连接打开，数据由 BroadcastToSse() 推送
            try
            {
                while (_running && _sseClients.ContainsKey(clientId))
                {
                    // 每 30 秒发心跳保持连接
                    byte[] ping = Encoding.UTF8.GetBytes(":\n\n");
                    resp.OutputStream.Write(ping, 0, ping.Length);
                    resp.OutputStream.Flush();
                    Thread.Sleep(30000);
                }
            }
            catch { /* 客户端断开 */ }
            finally
            {
                _sseClients.TryRemove(clientId, out _);
                try { resp.Close(); } catch { }
            }
        }

        private long _seq = 0;

        private string BuildSnapshot()
        {
            long seq = Interlocked.Increment(ref _seq);
            var sb = new StringBuilder();
            sb.Append("{");
            sb.Append("\"seq\":"); sb.Append(seq); sb.Append(",");
            sb.Append("\"coils\":[");
            for (int i = 0; i < 7; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append(_store.ReadCoil(i) ? "true" : "false");
            }
            sb.Append("],");
            sb.Append("\"inputs\":[");
            for (int i = 0; i < 7; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append(_store.ReadInputRegister(i));
            }
            sb.Append("],");
            sb.Append("\"alarms\":{");
            sb.Append("\"tempHi\":"); sb.Append(_store.ReadHoldingRegister(10)); sb.Append(",");
            sb.Append("\"tempLo\":"); sb.Append(_store.ReadHoldingRegister(11)); sb.Append(",");
            sb.Append("\"humHi\":"); sb.Append(_store.ReadHoldingRegister(12)); sb.Append(",");
            sb.Append("\"humLo\":"); sb.Append(_store.ReadHoldingRegister(13));
            sb.Append("},");
            sb.Append("\"alarmCount\":0,");
            sb.Append("\"scanMs\":100");
            sb.Append("}");
            return sb.ToString();
        }

        private void ServeJson(HttpListenerResponse resp, string json)
        {
            byte[] data = Encoding.UTF8.GetBytes(json);
            resp.ContentType = "application/json; charset=utf-8";
            resp.ContentLength64 = data.Length;
            resp.OutputStream.Write(data, 0, data.Length);
            resp.Close();
        }

        private void ServeStatic(HttpListenerResponse resp, string path)
        {
            if (path == "/" || path == "") path = "/index.html";
            string filePath = Path.Combine(_webRoot, path.TrimStart('/'));
            if (!File.Exists(filePath))
            {
                resp.StatusCode = 404;
                resp.Close();
                return;
            }
            string ext = Path.GetExtension(filePath).ToLower();
            string contentType;
            switch (ext)
            {
                case ".html": contentType = "text/html; charset=utf-8"; break;
                case ".css":  contentType = "text/css; charset=utf-8"; break;
                case ".js":   contentType = "application/javascript; charset=utf-8"; break;
                case ".json": contentType = "application/json"; break;
                case ".png":  contentType = "image/png"; break;
                case ".jpg":  contentType = "image/jpeg"; break;
                default:      contentType = "application/octet-stream"; break;
            }
            byte[] data = File.ReadAllBytes(filePath);
            resp.ContentType = contentType;
            resp.ContentLength64 = data.Length;
            resp.OutputStream.Write(data, 0, data.Length);
            resp.Close();
        }

        public void Dispose() => Stop();
    }
}
