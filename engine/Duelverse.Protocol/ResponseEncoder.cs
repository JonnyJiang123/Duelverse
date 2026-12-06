using System;
using System.IO;
namespace Duelverse.Protocol
{
    public readonly struct PlaceSelection
    {
        public byte Controller { get; } public byte Location { get; } public byte Sequence { get; }
        public PlaceSelection(byte controller,byte location,byte sequence) { Controller=controller; Location=location; Sequence=sequence; }
    }
    public static class ResponseEncoder
    {
        public static byte[] Integer(int value)
        { using var stream=new MemoryStream();using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))writer.Write(value);return stream.ToArray(); }
        public static byte[] Command(ushort operation,ushort index=0)=>Integer((index<<16)|operation);
        public static byte[] YesNo(bool yes)=>Integer(yes?1:0);
        public static byte[] Cancel()=>Integer(-1);
        public static byte[] SelectCards(params uint[] indices)
        {
            if(indices==null)throw new ArgumentNullException(nameof(indices));
            using var stream=new MemoryStream();using(var w=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))
            {w.Write(0);w.Write((uint)indices.Length);foreach(var index in indices)w.Write(index);}
            return stream.ToArray();
        }
        public static byte[] SelectUnselect(uint index)
        { using var stream=new MemoryStream();using(var w=new BinaryWriter(stream,System.Text.Encoding.UTF8,true)){w.Write(1);w.Write(index);}return stream.ToArray(); }
        public static byte[] Place(byte controller,byte location,byte sequence) => Places(new PlaceSelection(controller,location,sequence));
        public static byte[] Places(params PlaceSelection[] places)
        {
            if(places==null)throw new ArgumentNullException(nameof(places));
            if(places.Length==0)throw new ArgumentException("At least one place is required.",nameof(places));
            var result=new byte[checked(places.Length*3)];var seen=new System.Collections.Generic.HashSet<int>();
            for(int i=0;i<places.Length;i++)
            {
                var p=places[i];
                if(p.Controller>1 || (p.Location!=4 && p.Location!=8) || (p.Location==4 && p.Sequence>6) || (p.Location==8 && p.Sequence>7))throw new ArgumentException("Invalid board location.",nameof(places));
                if(!seen.Add((p.Controller<<16)|(p.Location<<8)|p.Sequence))throw new ArgumentException("Duplicate board location.",nameof(places));
                result[i*3]=p.Controller;result[i*3+1]=p.Location;result[i*3+2]=p.Sequence;
            }
            return result;
        }
    }
}
