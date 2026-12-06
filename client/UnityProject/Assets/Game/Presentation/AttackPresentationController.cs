using System;
using UnityEngine;

namespace Duelverse.Presentation
{
    public enum AttackPresentationState { Idle, ChargeHoldLoop, CommittingImpact, AbortedDissipate, Completed }

    /// <summary>Resolves attack presentation branches without changing duel rules.</summary>
    public sealed class AttackPresentationController : MonoBehaviour
    {
        private PresentationDirector director;
        private PresentationContext context;
        private PresentationTemplate impactTemplate;
        private PresentationTemplate abortTemplate;
        private Animator animator;
        private float holdTime;

        public AttackPresentationState State { get; private set; } = AttackPresentationState.Idle;
        public uint NegatingCardCode { get; private set; }
        public event Action<AttackPresentationState> StateChanged;

        public void Begin(PresentationDirector presentationDirector, PresentationContext attackContext,
            PresentationTemplate chargeTemplate, PresentationTemplate impact, PresentationTemplate aborted)
        {
            if (presentationDirector == null || attackContext == null || chargeTemplate == null)
                throw new ArgumentNullException(presentationDirector == null ? nameof(presentationDirector) : "Attack presentation dependencies");
            // Re-beginning must never stack duplicate Completed handlers on the shared director.
            if (director != null) director.Completed -= OnDirectorCompleted;
            director = presentationDirector;
            context = attackContext;
            impactTemplate = impact;
            abortTemplate = aborted;
            animator = context.Actor == null ? null : context.Actor.GetComponentInChildren<Animator>();
            holdTime = 0;
            Transition(AttackPresentationState.ChargeHoldLoop);
            director.Completed += OnDirectorCompleted;
            director.Play(chargeTemplate, context);
        }

        public void CommitImpact()
        {
            if (State != AttackPresentationState.ChargeHoldLoop) return;
            if (animator != null) animator.SetBool("IsHoldingCharge", false);
            Transition(AttackPresentationState.CommittingImpact);
            if (impactTemplate != null) director.Play(impactTemplate, context);
            else Transition(AttackPresentationState.Completed);
        }

        public void Abort(uint causeCardCode, PresentationTemplate aborted)
        {
            if (State != AttackPresentationState.ChargeHoldLoop) return;
            NegatingCardCode = causeCardCode;
            if (animator != null)
            {
                animator.SetBool("IsHoldingCharge", false);
                animator.SetTrigger("Destroy");
            }
            Transition(AttackPresentationState.AbortedDissipate);
            var template = aborted ?? abortTemplate;
            if (template != null) director.Play(template, context);
            else Transition(AttackPresentationState.Completed);
        }

        public void SkipToCompleted()
        {
            if (director != null) director.Stop();
            if (animator != null) animator.SetBool("IsHoldingCharge", false);
            Transition(AttackPresentationState.Completed);
        }

        public void ResetController()
        {
            if (director != null) director.Completed -= OnDirectorCompleted;
            if (director != null) director.Stop();
            if (animator != null) animator.SetBool("IsHoldingCharge", false);
            NegatingCardCode = 0;
            holdTime = 0;
            Transition(AttackPresentationState.Idle);
        }

        private void Update()
        {
            if (State != AttackPresentationState.ChargeHoldLoop) return;
            holdTime += Time.unscaledDeltaTime;
            if (animator != null && animator.runtimeAnimatorController != null)
                animator.speed = (.82f + Mathf.Sin(holdTime * 4.2f) * .12f) * (director == null ? 1 : director.PlaybackScale);
        }

        private void OnDisable()
        {
            if (director != null) director.Completed -= OnDirectorCompleted;
            if (director != null) director.Stop();
            if (animator != null)
            {
                animator.speed = 1;
                animator.SetBool("IsHoldingCharge", false);
            }
        }

        private void Transition(AttackPresentationState next)
        {
            if (State == next) return;
            State = next;
            if (animator != null && next != AttackPresentationState.ChargeHoldLoop) animator.speed = 1;
            StateChanged?.Invoke(next);
        }

        private void OnDirectorCompleted()
        {
            if (State == AttackPresentationState.CommittingImpact || State == AttackPresentationState.AbortedDissipate)
                Transition(AttackPresentationState.Completed);
        }
    }
}
