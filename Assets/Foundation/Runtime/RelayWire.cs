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
            public RelayClosedException(WebSocketCloseStatus? status,string reason):base("Relay closed connection")
            {
                // Preserve only the recognized protocol signal; do not surface external text.
                UnsupportedVersion=status==WebSocketCloseStatus.PolicyViolation &&
                    string.Equals(reason,"Unsupported version",StringComparison.Ordinal);
            }
        }
        internal static bool IsVersionMismatch(Exception error)
        {
            for(var current=error;current!=null;current=current.InnerException)
                if(current is RelayClosedException close && close.UnsupportedVersion)return true;
            return false;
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
