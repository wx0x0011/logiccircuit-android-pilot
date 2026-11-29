// SPDX-License-Identifier: GPL-3.0-only
using System.Text;

namespace LogicCircuit.AndroidPilot;

internal abstract class ConsoleStream : Stream {
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset,SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}

internal sealed class ConsoleOutputStream(Action<string> append) : ConsoleStream {
    private readonly Decoder decoder = Encoding.UTF8.GetDecoder();
    private readonly char[] chars = new char[4096];
    public override bool CanRead => false;
    public override bool CanWrite => true;
    public override int Read(byte[] buffer,int offset,int count) => throw new NotSupportedException();
    public override void Write(byte[] buffer,int offset,int count) {
        lock(decoder) {
            while(count>0) {
                decoder.Convert(buffer,offset,count,chars,0,chars.Length,false,out int used,out int written,out _);
                if(written>0) append(new string(chars,0,written));
                offset+=used;count-=used;
            }
        }
    }
}

internal sealed class ConsoleInputStream(Func<string?> nextLine) : ConsoleStream {
    private byte[] line = [];
    private int position;
    public override bool CanRead => true;
    public override bool CanWrite => false;
    public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
    public override int Read(byte[] buffer,int offset,int count) {
        if(count==0) return 0;
        lock(this) {
            if(position==line.Length) {
                string? text=nextLine();
                if(text==null) return 0;
                line=Encoding.UTF8.GetBytes(text+"\n");
                position=0;
            }
            int length=Math.Min(count,line.Length-position);
            Array.Copy(line,position,buffer,offset,length);
            position+=length;
            return length;
        }
    }
}
