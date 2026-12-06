#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Duelverse.EngineAdapter.Native;
using Duelverse.Core;
using Duelverse.Protocol;

namespace Duelverse.EngineAdapter
{
    public sealed class DuelStartConfig
    {
        public ulong[] Seeds { get; }
        public uint[] Main0 { get; } public uint[] Main1 { get; }
        public uint[] Extra0 { get; } public uint[] Extra1 { get; }
        public ulong Flags { get; }
        public DuelStartConfig(ulong[] seeds,uint[] main0,uint[] main1,uint[]? extra0=null,uint[]? extra1=null,ulong flags=OcgNative.DUEL_MODE_MR5)
        { Seeds=(ulong[])seeds.Clone();Main0=(uint[])main0.Clone();Main1=(uint[])main1.Clone();Extra0=(uint[])(extra0?.Clone()??Array.Empty<uint>());Extra1=(uint[])(extra1?.Clone()??Array.Empty<uint>());Flags=flags; }
    }
    public sealed class DuelResponseDto
    {
        internal byte[] Bytes { get; }
        private DuelResponseDto(byte[] bytes) { Bytes=bytes; }
        public byte[] ToArray()=>(byte[])Bytes.Clone();
        public static DuelResponseDto FromBytes(byte[] bytes)
            =>new DuelResponseDto((byte[])(bytes ?? throw new ArgumentNullException(nameof(bytes))).Clone());
        public static DuelResponseDto Integer(int value)=>new DuelResponseDto(ResponseEncoder.Integer(value));
        public static DuelResponseDto Command(ushort operation,ushort index=0)=>new DuelResponseDto(ResponseEncoder.Command(operation,index));
        public static DuelResponseDto SelectCards(params uint[] indices)=>new DuelResponseDto(ResponseEncoder.SelectCards(indices));
        public static DuelResponseDto SelectUnselect(uint index)=>new DuelResponseDto(ResponseEncoder.SelectUnselect(index));
        public static DuelResponseDto Places(params PlaceSelection[] places)=>new DuelResponseDto(ResponseEncoder.Places(places));
    }
    public interface IDuelEngineAdapter : IDisposable
    {
        event Action<IReadOnlyList<DuelEvent>>? OnEventsProduced;
        event Action<DuelPrompt>? OnPromptRequested;
        void InitializeDuel(DuelStartConfig config);
        void StepUntilAwaitingOrEnd();
        void SubmitResponse(DuelResponseDto response);
        AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam);
    }
    // Access is serialized by the caller; callback handlers must not reenter this adapter.
    public sealed class LocalOcgCoreAdapter : IDuelEngineAdapter
    {
        private readonly OcgDuelHandle handle;
        private readonly Action<string>? warning;
        private bool initialized,awaiting,ended,disposed,unsupported;
        private int turn; private byte turnPlayer; private ushort phase;
        private AuthoritativeDuelState? state;
        public event Action<IReadOnlyList<DuelEvent>>? OnEventsProduced;
        public event Action<DuelPrompt>? OnPromptRequested;
        public RawOcgFrame? LastPromptFrame { get; private set; }
        public LocalOcgCoreAdapter(ICardRepository repository,Action<string>? warning=null,Action<OcgLogType,string>? log=null)
        { handle=new OcgDuelHandle(repository,log);this.warning=warning; }
        public void InitializeDuel(DuelStartConfig config)
        {
            if(disposed)throw new ObjectDisposedException(nameof(LocalOcgCoreAdapter));
            if(initialized)throw new InvalidOperationException("Duel already initialized.");
            if(config==null)throw new ArgumentNullException(nameof(config));
            handle.CreateAndStart(config.Seeds,config.Main0,config.Main1,config.Flags,config.Extra0,config.Extra1);initialized=true; RefreshState();
        }
        public void StepUntilAwaitingOrEnd()
        {
            EnsureReady();if(awaiting)throw new InvalidOperationException("A prompt is awaiting a response.");if(ended)return;
            LastPromptFrame=null;
            for(int i=0;i<10000;i++)
            {
                var (status,bytes)=handle.StepProcess();var events=new List<DuelEvent>();DuelPrompt? prompt=null;byte? unknown=null;
                foreach(var frame in OcgMessageFramer.ParseFrames(bytes,t=>{bool known=OcgEventDecoder.IsKnown(t)||OcgPromptDecoder.IsKnown(t);if(!known)unknown=t;return known;},warning))
                {
                    if(OcgEventDecoder.IsKnown(frame.MessageType))events.Add(OcgEventDecoder.Decode(frame));
                    else if(prompt==null){prompt=OcgPromptDecoder.Decode(frame);LastPromptFrame=frame;}
                    else throw new InvalidOperationException("Multiple prompts in one batch.");
                }
                foreach(var e in events) { if(e is TurnEvent t) { turn++; turnPlayer=t.Player; } else if(e is PhaseEvent p) phase=p.Phase; }
                RefreshState();
                if(events.Count>0)OnEventsProduced?.Invoke(events.AsReadOnly());
                if(status==OcgDuelStatus.End){ended=true;return;}
                if(status==OcgDuelStatus.Awaiting)
                {
                    if(prompt==null){prompt=new UnsupportedPrompt(unknown ?? 0);unsupported=true;}
                    awaiting=true;OnPromptRequested?.Invoke(prompt);return;
                }
                if(prompt!=null)throw new InvalidOperationException("Unexpected prompt without awaiting status.");
            }
            throw new InvalidOperationException("Duel process exceeded the step limit.");
        }
        public void SubmitResponse(DuelResponseDto response)
        {
            EnsureReady();if(response==null)throw new ArgumentNullException(nameof(response));if(!awaiting)throw new InvalidOperationException("No prompt is awaiting a response.");
            if(unsupported)throw new InvalidOperationException("Cannot respond to an unsupported prompt.");
            handle.SetResponse(response.Bytes);awaiting=false;LastPromptFrame=null;
        }
        private void RefreshState() => state=NativeStateQuery.Read(handle.QueryPointer(),turn,turnPlayer,phase);
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) { EnsureReady(); return state!.ForViewer(viewerTeam); }
        private void EnsureReady(){if(disposed)throw new ObjectDisposedException(nameof(LocalOcgCoreAdapter));if(!initialized)throw new InvalidOperationException("Duel not initialized.");}
        public void Dispose(){if(disposed)return;handle.Dispose();disposed=true;}
    }
}
