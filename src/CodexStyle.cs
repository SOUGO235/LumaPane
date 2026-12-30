using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace LumaPane
{
    // A one-way wallpaper stream with small acknowledgements. The browser
    // endpoints belong to the one signed process we just created. No socket,
    // command interpreter, external script, page dump or debugger event log.
    internal sealed class CodexStyle : IDisposable
    {
        private readonly CodexPipe child;
        private readonly bool antigravity;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 100000 };
        private readonly DataContractJsonSerializer replies = new DataContractJsonSerializer(typeof(Reply));
        private readonly byte[] incoming = new byte[8192];
        private readonly MemoryStream response = new MemoryStream(8192);
        private int at, size, serial;
        private string session, handler;
        private readonly string world = "LumaPane-" + Guid.NewGuid().ToString("N");
        private readonly Timer deadline;
        private int expired;
        private char[] b64;
        private byte[] envelope;
        private string lastOptions;
        internal int Pid { get { return child.Pid; } }
        internal bool Alive { get { return expired == 0 && child.Alive; } }

        // Unknown JSON fields are skipped, including titles, URLs, console
        // information, descriptions and error details. Never enable Runtime,
        // Network, Log, DOM or Page events. Only read direct reply IDs.
        [DataContract] private sealed class Reply
        {
            [DataMember(Name="id")] public int Id { get; set; }
            [DataMember(Name="result")] public Result Body { get; set; }
        }
        [DataContract] private sealed class Result
        {
            [DataMember(Name="targetInfos")] public Page[] Pages { get; set; }
            [DataMember(Name="sessionId")] public string Session { get; set; }
            [DataMember(Name="executionContextId")] public int Context { get; set; }
            [DataMember(Name="result")] public Receipt Receipt { get; set; }
        }
        [DataContract] private sealed class Page
        {
            [DataMember(Name="targetId")] public string Target { get; set; }
            [DataMember(Name="type")] public string Type { get; set; }
        }
        [DataContract] private sealed class Receipt
        {
            [DataMember(Name="type")] public string Kind { get; set; }
            [DataMember(Name="objectId")] public string Handle { get; set; }
            [DataMember(Name="value")] public int? Code { get; set; }
        }
        private static string Asset(string suffix)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LumaPane." + suffix))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                return reader.ReadToEnd();
        }
        internal CodexStyle(CodexPipe owned, string app="codex")
        {
            if (owned == null) throw new ArgumentNullException("owned");
            if (app != "codex" && app != "antigravity") throw new ArgumentException("Unsupported desktop client.");
            antigravity = app == "antigravity";
            child = owned;
            deadline = new Timer(o => {
                if (Interlocked.Exchange(ref expired, 1) == 0) child.Dispose();
            }, null, Timeout.Infinite, Timeout.Infinite);
        }

        private Result Receive()
        {
            for (int unsolicited = 0; unsolicited < 128; unsolicited++)
            {
                response.SetLength(0);
                while (true)
                {
                    if (at == size)
                    {
                        at = 0;
                        size = child.Input.Read(incoming, 0, incoming.Length);
                        if (size == 0) throw new EndOfStreamException();
                    }
                    int end = Array.IndexOf(incoming, (byte)0, at, size-at);
                    int count = end < 0 ? size-at : end-at;
                    if (response.Length + count > 512 * 1024) throw new InvalidDataException();
                    response.Write(incoming, at, count);
                    at += count;
                    if (end >= 0) { at++; break; }
                }
                byte[] raw = response.GetBuffer();
                if (response.Length < 6 || raw[0]!='{' || raw[1]!='"' || raw[2]!='i' ||
                    raw[3]!='d' || raw[4]!='"' || raw[5]!=':') continue;
                response.Position=0;
                var reply = (Reply)replies.ReadObject(response);
                if (reply == null || reply.Id != serial) throw new InvalidDataException();
                return reply.Body ?? new Result();
            }
            throw new InvalidDataException();
        }
        private Result Exchange(byte[] packet, int length)
        {
            if (expired != 0) throw new TimeoutException();
            deadline.Change(serial == 1 ? 15000 : 4500, Timeout.Infinite);
            try
            {
                child.Output.Write(packet, 0, length);
                child.Output.Flush();
                return Receive();
            }
            finally { deadline.Change(Timeout.Infinite, Timeout.Infinite); }
        }
        private Result Send(string method, object parameters, bool page)
        {
            int id = ++serial;
            object request = page
                ? (object)new { id, method, @params = parameters, sessionId = session }
                : new { id, method, @params = parameters };
            byte[] message = Encoding.UTF8.GetBytes(json.Serialize(request) + "\0");
            return Exchange(message, message.Length);
        }

        internal bool Attach(Func<bool> cancel, int timeout)
        {
            var clock = Stopwatch.StartNew();
            string program = Asset("CodexLayer.js").Replace("__LUMAPANE_IS_ANTIGRAVITY__", antigravity ? "true" : "false");
            string skin = Asset(antigravity ? "AntigravityLayer.css" : "CodexLayer.css");
            while (!cancel() && Alive && clock.ElapsedMilliseconds < timeout)
            {
                var targets = Send("Target.getTargets", new { filter = new[] { new { type = "page" } } }, false);
                if (targets.Pages != null)
                foreach (var t in targets.Pages)
                {
                    Guid target;
                    if (cancel()) return false;
                    if (t.Type != "page" || !Guid.TryParseExact(t.Target,"N",out target)) continue;
                    session = Send("Target.attachToTarget",new { targetId=t.Target, flatten=true },false).Session;
                    if (String.IsNullOrEmpty(session)) continue;
                    var ctx = Send("Page.createIsolatedWorld",new { frameId=t.Target, worldName=world },true);
                    if (ctx.Context > 0)
                    {
                        // The constant bootstrap checks the exact local app origin
                        // in the isolated world before constructing any decoration.
                        var boot = Send("Runtime.evaluate",new {
                            contextId=ctx.Context, expression=program, returnByValue=false, silent=true,
                            generatePreview=false, allowUnsafeEvalBlockedByCSP=false, timeout=1500
                        },true).Receipt;
                        if (boot != null && boot.Kind=="function" && !String.IsNullOrEmpty(boot.Handle))
                        {
                            handler = boot.Handle;
                            if ((!antigravity || child.OwnsUiPort(Call(5,0))) && Call(1,skin)==1) return true;
                        }
                    }
                    Detach();
                }
                Thread.Sleep(220);
            }
            return false;
        }

        private const string Function = "function(op,v){return this(op,v)}";
        private static int Code(Result reply)
        {
            return reply.Receipt == null || reply.Receipt.Kind!="number" ? 0 : reply.Receipt.Code ?? 0;
        }
        private int Call(int kind, object data)
        {
            return Code(Send("Runtime.callFunctionOn", new {
                objectId=handler, functionDeclaration=Function, silent=true, returnByValue=true,
                awaitPromise=true, arguments=new object[] { new { value=kind }, new { value=data } }
            },true));
        }
        internal bool Configure(SurfaceLook look)
        {
            string key = look.Key;
            if (lastOptions == key) return true;
            if (Call(2,look.Values)!=1) return false;
            lastOptions = key;
            return true;
        }
        internal int Renew() { return Call(4, 0); }
        internal int LayoutState() { return Call(6, 0); }
        internal bool Hide()
        {
            ReleasePacket(ref b64,ref envelope);
            return handler == null || Call(0, 0)==1;
        }

        // One 3 MiB JPEG can grow these two buffers to ~12 MiB. A static
        // canvas, a hidden page or a failed write has no reason to retain them.
        internal static void ReleasePacket(ref char[] chars, ref byte[] message)
        {
            if (chars!=null) Array.Clear(chars,0,chars.Length);
            if (message!=null) Array.Clear(message,0,message.Length);
            chars=null;
            message=null;
        }

        // Reuse the packet buffers for video. Frame data is a separate argument
        // to one constant function. It is never evaluated as Javascript.
        private string prefix, suffix;
        internal bool Present(ArraySegment<byte> bytes, bool keepBuffers = true)
        {
            bool sent = false;
            try
            {
                sent = WriteFrame(bytes);
                return sent;
            }
            finally { if (!sent || !keepBuffers) ReleasePacket(ref b64,ref envelope); }
        }

        private bool WriteFrame(ArraySegment<byte> bytes)
        {
            byte[] picture=bytes.Array;
            if (handler == null || picture == null || bytes.Offset!=0 || bytes.Count < 3 || bytes.Count > PageJpeg.MaxBytes ||
                picture[0]!=255 || picture[1]!=216 || picture[2]!=255) throw new InvalidDataException();
            if (prefix == null)
            {
                prefix = ",\"method\":\"Runtime.callFunctionOn\",\"sessionId\":" + json.Serialize(session) +
                    ",\"params\":{\"objectId\":" + json.Serialize(handler) +
                    ",\"functionDeclaration\":" + json.Serialize(Function) +
                    ",\"silent\":true,\"returnByValue\":true,\"awaitPromise\":true," +
                    "\"arguments\":[{\"value\":3},{\"value\":\"";
                suffix = "\"}]}}\0";
            }
            int chars = (bytes.Count + 2) / 3 * 4;
            if (b64==null || b64.Length < chars)
            {
                int capacity = (chars + 65535) & ~65535;
                b64 = new char[capacity];
                envelope = new byte[capacity + prefix.Length + suffix.Length + 64];
            }
            int number=++serial;
            string head = "{\"id\":" + number.ToString(CultureInfo.InvariantCulture);
            int pos = Encoding.ASCII.GetBytes(head,0,head.Length,envelope,0);
            pos += Encoding.ASCII.GetBytes(prefix,0,prefix.Length,envelope,pos);
            Convert.ToBase64CharArray(picture,0,bytes.Count,b64,0);
            pos += Encoding.ASCII.GetBytes(b64,0,chars,envelope,pos);
            pos += Encoding.ASCII.GetBytes(suffix,0,suffix.Length,envelope,pos);
            return Code(Exchange(envelope,pos))==2;
        }

        internal void Detach()
        {
            try
            {
                if (session == null || !Alive) return;
                if (handler != null)
                {
                    Hide();
                    Send("Runtime.releaseObject",new { objectId=handler },true);
                }
                Send("Target.detachFromTarget",new { sessionId=session },false);
            }
            finally
            {
                ReleasePacket(ref b64,ref envelope);
                session = handler = prefix = suffix = lastOptions = null;
            }
        }
        public void Dispose()
        {
            try { Detach(); }
            catch (Exception) { /* The decoration also expires without a heartbeat. */ }
            deadline.Dispose();
            response.Dispose();
            if (Interlocked.Exchange(ref expired,1)==0) child.Dispose();
        }
    }

    internal sealed class SurfaceLook
    {
        internal readonly object[] Values;
        internal readonly string Key;
        internal SurfaceLook(Profile p)
        {
            Values = new object[] { Limit(p.Shade,100), Limit(p.Area,100), Limit(p.Sidebar,100),
                Limit(p.Bubble,100), Limit(p.Blur,16),
                p.Fit=="stretch" ? "fill" : p.Fit=="contain" ? "contain" : "cover",
                Limit(p.Composer, 100), Limit(p.Topbar, 100), Limit(p.ToolsOpacity, 100),
                Limit(p.Footer, 100), Appearance.Color(p.TextColor),
                Limit(p.LeftFade,100), Limit(p.BottomFade,100), p.ContrastEnabled };
            Key = String.Join("|", Values);
        }
        private static int Limit(int v,int max) { return Math.Min(max, Math.Max(0,v)); }
    }
}
