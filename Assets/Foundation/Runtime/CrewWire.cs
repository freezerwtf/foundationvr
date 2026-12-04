using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Freezer.Foundation
{
    // One in-flight write. Callers retry state and may discard stale motion samples.
    internal sealed class CrewWire : IDisposable
    {
        readonly TcpClient socket;
        readonly NetworkStream stream;
        readonly int maxFrame;
        readonly byte[] header=new byte[4];
        byte[] body;
        int headerBytes,bodyBytes;
        Task write;
        readonly System.Diagnostics.Stopwatch writeAge=new();
        static readonly UTF8Encoding Utf8=new(false,true);
        internal bool Idle=>write==null || write.IsCompleted;

        internal CrewWire(TcpClient socket,int maxFrame)
        {
            this.socket=socket;this.maxFrame=maxFrame;
            socket.NoDelay=true;stream=socket.GetStream();
        }

        internal bool Send(string value)
        {
            if(!Idle)return false;
            write?.GetAwaiter().GetResult();
            int size=Utf8.GetByteCount(value);
            if(size>8000000)throw new InvalidDataException("Workshop exceeds the LAN transfer limit.");
            byte[] frame=new byte[4+size];
            frame[0]=(byte)(size>>24);frame[1]=(byte)(size>>16);frame[2]=(byte)(size>>8);frame[3]=(byte)size;
            Utf8.GetBytes(value,0,value.Length,frame,4);
            writeAge.Restart();write=stream.WriteAsync(frame,0,frame.Length);
            return true;
        }

        internal string Read(ref int budget)
        {
            if(!Idle && writeAge.ElapsedMilliseconds>15000)throw new TimeoutException("Slow LAN receiver.");
            if(write!=null && write.IsFaulted)write.GetAwaiter().GetResult();
            if(socket.Client.Poll(0,SelectMode.SelectRead) && socket.Available==0)throw new EndOfStreamException();
            while(socket.Available>0 && budget>0)
            {
                bool prefix=body==null;
                var buf=prefix?header:body;
                int offset=prefix?headerBytes:bodyBytes;
                int n=stream.Read(buf,offset,Math.Min(Math.Min(socket.Available,budget),buf.Length-offset));
                if(n==0)throw new EndOfStreamException();
                budget-=n;
                if(prefix)
                {
                    headerBytes+=n;
                    if(headerBytes<4)continue;
                    int size=(header[0]<<24)|(header[1]<<16)|(header[2]<<8)|header[3];
                    ValidateLength(size,maxFrame);
                    body=new byte[size];headerBytes=0;
                }
                else
                {
                    bodyBytes+=n;
                    if(bodyBytes!=body.Length)continue;
                    string message=Utf8.GetString(body);
                    body=null;bodyBytes=0;
                    return message;
                }
            }
            return null;
        }
        internal static void ValidateLength(int size,int limit)
        {
            if(size<=0 || size>limit)throw new InvalidDataException("Invalid LAN frame length.");
        }
        public void Dispose(){socket.Close();}
        internal static bool Local(IPAddress ip)
        {
            var b=ip.GetAddressBytes();
            return b.Length==4 && (b[0]==10 || b[0]==127 || (b[0]==172&&b[1]>=16&&b[1]<=31) || (b[0]==192&&b[1]==168));
        }
    }
}