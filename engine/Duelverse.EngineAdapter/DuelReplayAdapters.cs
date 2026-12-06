#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.Protocol;

namespace Duelverse.EngineAdapter
{
    /// <summary>Transparent adapter decorator that captures every prompt-time state and response.</summary>
    public sealed class DuelReplayRecorder : IDuelEngineAdapter
    {
        private readonly IDuelEngineAdapter inner;
        private readonly List<DuelReplayStep> steps=new List<DuelReplayStep>();
        private DuelStartConfig? start;
        private DuelReplaySnapshot? initial;
        private DuelReplaySnapshot? pendingState;
        private DuelPrompt? currentPrompt;

        public event Action<IReadOnlyList<DuelEvent>>? OnEventsProduced;
        public event Action<DuelPrompt>? OnPromptRequested;
        public int ResponseCount => steps.Count;

        public DuelReplayRecorder(IDuelEngineAdapter inner)
        {
            this.inner=inner ?? throw new ArgumentNullException(nameof(inner));
            this.inner.OnEventsProduced+=ForwardEvents;
            this.inner.OnPromptRequested+=ForwardPrompt;
        }
        public void InitializeDuel(DuelStartConfig config)
        {
            start=config ?? throw new ArgumentNullException(nameof(config));
            inner.InitializeDuel(config);
            initial=DuelReplaySnapshot.From(inner.QueryAuthoritativeSnapshot(0));
        }
        public void StepUntilAwaitingOrEnd()
        {
            inner.StepUntilAwaitingOrEnd();
            if(currentPrompt!=null)pendingState=DuelReplaySnapshot.From(inner.QueryAuthoritativeSnapshot(0));
        }
        public void SubmitResponse(DuelResponseDto response)
        {
            if(response==null)throw new ArgumentNullException(nameof(response));
            if(currentPrompt==null || pendingState==null)throw new InvalidOperationException("No recorded prompt is awaiting a response.");
            steps.Add(new DuelReplayStep(currentPrompt.MessageType,pendingState,response.ToArray()));
            inner.SubmitResponse(response);
            currentPrompt=null;pendingState=null;
        }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam)=>inner.QueryAuthoritativeSnapshot(viewerTeam);
        public DuelReplay Build(string duelId,DateTimeOffset createdAt,byte winner)
        {
            if(start==null || initial==null)throw new InvalidOperationException("Replay was not initialized.");
            return new DuelReplay(DuelReplay.CurrentSchemaVersion,duelId,createdAt.ToUniversalTime().ToString("O"),winner,
                start,initial,steps.ToArray(),DuelReplaySnapshot.From(inner.QueryAuthoritativeSnapshot(0)));
        }
        private void ForwardEvents(IReadOnlyList<DuelEvent> events)=>OnEventsProduced?.Invoke(events);
        private void ForwardPrompt(DuelPrompt prompt){currentPrompt=prompt;OnPromptRequested?.Invoke(prompt);}
        public void Dispose(){inner.OnEventsProduced-=ForwardEvents;inner.OnPromptRequested-=ForwardPrompt;inner.Dispose();}
    }

    /// <summary>Replays the exact start config and response byte stream with checkpoint verification.</summary>
    public sealed class ReplayPlaybackAdapter : IDuelEngineAdapter
    {
        private readonly DuelReplay replay;
        private readonly Func<IDuelEngineAdapter> createInner;
        private IDuelEngineAdapter? inner;
        private DuelPrompt? currentPrompt;
        private int index;

        public event Action<IReadOnlyList<DuelEvent>>? OnEventsProduced;
        public event Action<DuelPrompt>? OnPromptRequested;
        public bool IsInitialized => inner!=null;
        public bool IsComplete { get; private set; }
        public bool IsPaused { get; private set; }
        public float PlaybackSpeed { get; private set; }=1f;
        public bool FreeCameraEnabled { get; private set; }
        public int ResponseIndex => index;
        public int ResponseCount => replay.Steps.Count;
        public DuelReplaySnapshot? LastSnapshot { get; private set; }

        public ReplayPlaybackAdapter(DuelReplay replay,Func<IDuelEngineAdapter> createInner)
        {
            this.replay=replay ?? throw new ArgumentNullException(nameof(replay));
            this.createInner=createInner ?? throw new ArgumentNullException(nameof(createInner));
        }
        public void Pause()=>IsPaused=true;
        public void Resume()=>IsPaused=false;
        public void SetSpeed(float speed)
        {
            if(float.IsNaN(speed) || float.IsInfinity(speed) || speed<.25f || speed>8f)
                throw new ArgumentOutOfRangeException(nameof(speed));
            PlaybackSpeed=speed;
        }
        public bool ToggleFreeCamera()
        {
            FreeCameraEnabled=!FreeCameraEnabled;return FreeCameraEnabled;
        }
        public void InitializeDuel(DuelStartConfig config)
        {
            if(config==null)throw new ArgumentNullException(nameof(config));
            Begin();
        }
        public void Begin()
        {
            if(inner!=null)throw new InvalidOperationException("Replay already initialized.");
            inner=createInner();inner.OnEventsProduced+=ForwardEvents;inner.OnPromptRequested+=ForwardPrompt;
            inner.InitializeDuel(replay.Start);
            LastSnapshot=DuelReplaySnapshot.From(inner.QueryAuthoritativeSnapshot(0));
            if(!DuelReplaySnapshot.Equal(replay.InitialState,LastSnapshot))throw new InvalidDataException("Replay initial state does not match the recording.");
        }
        public bool AdvanceOneResponse()
        {
            if(IsComplete || IsPaused)return false;
            if(inner==null)Begin();
            if(index>=replay.Steps.Count)return CompleteReplay();
            if(currentPrompt==null)inner!.StepUntilAwaitingOrEnd();
            var step=replay.Steps[index];
            if(currentPrompt==null || currentPrompt.MessageType!=step.PromptType)
                throw new InvalidDataException("Replay prompt mismatch at response "+index+".");
            LastSnapshot=DuelReplaySnapshot.From(inner!.QueryAuthoritativeSnapshot(0));
            if(!DuelReplaySnapshot.Equal(step.BeforeState,LastSnapshot))
                throw new InvalidDataException("Replay authoritative state mismatch at response "+index+".");
            inner.SubmitResponse(DuelResponseDto.FromBytes(step.Response));
            currentPrompt=null;index++;
            if(index==replay.Steps.Count)return CompleteReplay();
            return true;
        }
        public void PlayAll()
        {
            Begin();
            while(!IsComplete)
            {
                if(IsPaused)break;
                AdvanceOneResponse();
            }
        }
        public void StepUntilAwaitingOrEnd()
        {
            if(inner==null)Begin();
            inner!.StepUntilAwaitingOrEnd();
        }
        public void SubmitResponse(DuelResponseDto response)
        {
            if(response==null)throw new ArgumentNullException(nameof(response));
            if(inner==null)Begin();
            inner!.SubmitResponse(response);currentPrompt=null;
        }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam)
        {
            if(inner==null)Begin();
            return inner!.QueryAuthoritativeSnapshot(viewerTeam);
        }
        private bool CompleteReplay()
        {
            if(IsComplete)return false;
            if(inner==null)Begin();
            inner!.StepUntilAwaitingOrEnd();
            LastSnapshot=DuelReplaySnapshot.From(inner.QueryAuthoritativeSnapshot(0));
            if(!DuelReplaySnapshot.Equal(replay.FinalState,LastSnapshot))
                throw new InvalidDataException("Replay final state does not match the recording.");
            IsComplete=true;return false;
        }
        private void ForwardEvents(IReadOnlyList<DuelEvent> events)=>OnEventsProduced?.Invoke(events);
        private void ForwardPrompt(DuelPrompt prompt){currentPrompt=prompt;OnPromptRequested?.Invoke(prompt);}
        public void Dispose()
        {
            if(inner==null)return;
            inner.OnEventsProduced-=ForwardEvents;inner.OnPromptRequested-=ForwardPrompt;inner.Dispose();inner=null;
        }
    }
}
