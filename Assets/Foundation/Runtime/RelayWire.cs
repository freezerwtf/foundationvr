using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Freezer.Foundation
{
    // A single producer queue preserves protocol order without blocking Unity's main thread.
    internal sealed class RelayWire : IDisposable
    {
        readonly ClientWebSocket socket=new ClientWebSocket();
        readonly CancellationTokenSource cancel=new CancellationTokenSource();
        readonly ConcurrentQueue<string> received=new ConcurrentQueue<string>();
        readonly ConcurrentQueue<string> pending=new ConcurrentQueue<string>();
        readonly SemaphoreSlim signal=new SemaphoreSlim(0);
        readonly UTF8Encoding utf8=new UTF8Encoding(false,true);
        int queued, incoming;
        public readonly Task Connect;
        Exception failure;
        public Exception Failure=>Volatile.Read(ref failure);
        internal sealed class RelayClosedException : IOException
        {
            public readonly bool UnsupportedVersion;
            public readonly string KnownReason;
            public RelayClosedException(WebSocketCloseStatus? status,string reason):base("Online connection closed")
            {
                // Match only documented status reasons. Do not surface untrusted wire text.
                UnsupportedVersion=status==WebSocketCloseStatus.PolicyViolation && reason=="Unsupported version";
                KnownReason=status switch {
                    WebSocketCloseStatus.PolicyViolation=>reason switch {
                        "Handshake timeout"=>"The server did not finish connecting in time. Try again.",
                        "Player profile required"=>"Your online username could not be verified. Return to the main menu and try again.",
                        "Rooms are full. Try again later."=>"The multiplayer server is full. Try again shortly.",
                        "Invalid invite"=>"That join code is not valid. Enter the six characters shown by the host.",
                        "Invite unavailable"=>"That world is not accepting joins. Check the code and ask the host to open the world.",
                        "Room full" or "Room session limit"=>"That world is full. Ask the host when a space is free.",
                        "This account is already in the room"=>"Your account is already in that world on another headset.",
                        "Invalid session" or "Session unavailable" or "Session revoked"=>"That multiplayer session is no longer available. Join again with the current code.",
                        "Rate limit" or "Too many join attempts"=>"Too many requests. Wait a minute and try again.",
                        _=>"The server declined the connection. Check for a game update and try again."
                    },
                    WebSocketCloseStatus.MessageTooBig=>"The server rejected oversized game data. Rejoin or update the game.",
                    WebSocketCloseStatus.InternalServerError=>"The server encountered a problem. Try again shortly.",
                    WebSocketCloseStatus.EndpointUnavailable=>"The server is restarting or unavailable. Try again shortly.",
                    _=>null
                };
            }
        }
        internal static bool IsVersionMismatch(Exception error)
        {
            for(var current=error;current!=null;current=current.InnerException)
                if(current is RelayClosedException close && close.UnsupportedVersion)return true;
            return false;
        }
        internal static string ExplainFailure(Exception error,string service,bool networkAvailable,bool connected=false)
        {
            if(!networkAvailable)return "No internet connection. Connect your headset to Wi-Fi and try again.";
            for(var e=error;e!=null;e=e.InnerException){
                if(e is RelayClosedException closed && !string.IsNullOrEmpty(closed.KnownReason))return closed.KnownReason;
                if(e is TimeoutException)return $"The {service} timed out. Check your Wi-Fi and try again.";
                if(e is System.Security.Authentication.AuthenticationException)
                    return $"A secure connection to the {service} could not be verified. Check your headset date and network.";
                if(e is System.Net.Sockets.SocketException socket){
                    switch(socket.SocketErrorCode){
                        case System.Net.Sockets.SocketError.HostNotFound:
                        case System.Net.Sockets.SocketError.TryAgain:
                        case System.Net.Sockets.SocketError.NoData:
                            return $"The network could not find the {service}. Check Wi-Fi and try again.";
                        case System.Net.Sockets.SocketError.NetworkUnreachable:
                        case System.Net.Sockets.SocketError.HostUnreachable:
                        case System.Net.Sockets.SocketError.NetworkDown:
                            return $"Your network has no route to the {service}. Check your Wi-Fi.";
                        case System.Net.Sockets.SocketError.ConnectionRefused:
                            return $"The {service} refused the connection. Try again shortly.";
                        case System.Net.Sockets.SocketError.TimedOut:
                            return $"The {service} timed out. Check your Wi-Fi and try again.";
                        case System.Net.Sockets.SocketError.ConnectionReset:
                        case System.Net.Sockets.SocketError.ConnectionAborted:
                            return $"The network connection to the {service} was interrupted. Try again.";
                    }
                }
                if(e is InvalidDataException)return $"The {service} returned unexpected data. Check for a game update.";
            }
            return connected?$"The connection to the {service} was interrupted. Try again.":
                $"The {service} did not answer. Check your Wi-Fi or try again shortly.";
        }
        void RememberFailure(Exception error)
        {
            if(error is RelayClosedException)Interlocked.Exchange(ref failure,error);
            else Interlocked.CompareExchange(ref failure,error,null);
        }
        public bool Idle=>Volatile.Read(ref queued)==0 && socket.State==WebSocketState.Open;
        public RelayWire(Uri address)
        {
            socket.Options.KeepAliveInterval=TimeSpan.FromSeconds(15);
            Connect=Start(address);
        }
        async Task Start(Uri address)
        {
            try{
                await socket.ConnectAsync(address,cancel.Token);
                _=ReceiveLoop();_=SendLoop();
            }catch(Exception e){if(!cancel.IsCancellationRequested)RememberFailure(e);throw;}
        }
        public bool Send(string text)
        {
            if(socket.State!=WebSocketState.Open || Encoding.UTF8.GetByteCount(text)>8_000_000)return false;
            if(Interlocked.Increment(ref queued)>32){Interlocked.Decrement(ref queued);return false;}
            pending.Enqueue(text);signal.Release();return true;
        }
        public string Read()
        {
            if(received.TryDequeue(out var value)){Interlocked.Decrement(ref incoming);return value;}
            if(Failure!=null)throw new IOException("Relay connection ended",Failure);
            return null;
        }
        async Task SendLoop()
        {
            try{
                while(!cancel.IsCancellationRequested){
                    await signal.WaitAsync(cancel.Token);
                    if(!pending.TryDequeue(out var text))continue;
                    var bytes=utf8.GetBytes(text);
                    await socket.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,cancel.Token);
                    Interlocked.Decrement(ref queued);
                }
            }catch(Exception e){if(!cancel.IsCancellationRequested)RememberFailure(e);}
        }
        async Task ReceiveLoop()
        {
            var buffer=new byte[16384];
            try{
                while(!cancel.IsCancellationRequested){
                    using(var memory=new MemoryStream()){
                        WebSocketReceiveResult result;
                        do{
                            result=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),cancel.Token);
                            if(result.MessageType==WebSocketMessageType.Close)
                                throw new RelayClosedException(result.CloseStatus,result.CloseStatusDescription);
                            if(result.MessageType!=WebSocketMessageType.Text || memory.Length+result.Count>8_000_000)throw new InvalidDataException("Invalid relay frame");
                            memory.Write(buffer,0,result.Count);
                        }while(!result.EndOfMessage);
                        if(Interlocked.Increment(ref incoming)>64)throw new InvalidDataException("Relay receive queue exceeded");
                        received.Enqueue(utf8.GetString(memory.ToArray()));
                    }
                }
            }catch(Exception e){if(!cancel.IsCancellationRequested)RememberFailure(e);}
        }
#if FOUNDATION_CREW_TEST
        internal void InterruptForTest(){socket.Abort();}
#endif
        public async void Finish()
        {
            try{
                var until=DateTime.UtcNow.AddSeconds(2);
                while(Volatile.Read(ref queued)>0 && DateTime.UtcNow<until)await Task.Delay(15);
                if(socket.State==WebSocketState.Open)await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"Leaving",CancellationToken.None);
            }catch(Exception){}finally{Dispose();}
        }
        public void Dispose(){cancel.Cancel();socket.Abort();socket.Dispose();}
    }
}
