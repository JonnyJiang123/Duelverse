using System.Collections;
using UnityEngine;
using UnityEngine.Playables;
using Unity.Cinemachine;

namespace Duelverse.Presentation.PoC
{
    public sealed class PocSequence : MonoBehaviour
    {
        public PlayableDirector director;
        public Animator monster;
        public ParticleSystem beam;
        public Camera outputCamera;
        public CinemachineCamera orbitCamera;
        public CinemachineBrain cameraBrain;
        private bool attacked, fired;
        private float shakeUntil, previousTimeScale;
        private bool hitstopRunning;
        private void Start() { director.Play(); }
        private void Update()
        {
            if (!attacked && director.time >= 1.05) { attacked = true; monster.SetTrigger("Attack"); }
            if (!fired && director.time >= 1.55)
            {
                fired = true; beam.Play(); shakeUntil = Time.unscaledTime + .22f;
                StartCoroutine(Hitstop());
            }
        }
        private void LateUpdate()
        {
            float t = Mathf.Clamp01((float)(director.time / 3));
            orbitCamera.transform.position = Vector3.Lerp(new Vector3(-3, 1.4f, -7), new Vector3(2, 2, -5), t);
            orbitCamera.transform.rotation = Quaternion.LookRotation(new Vector3(0, 2, 0) - orbitCamera.transform.position);
            cameraBrain.ManualUpdate();
            if (Time.unscaledTime < shakeUntil)
                outputCamera.transform.position += Random.insideUnitSphere * .025f;
        }
        private IEnumerator Hitstop()
        {
            previousTimeScale = Time.timeScale;
            hitstopRunning = true;
            Time.timeScale = 0;
            yield return new WaitForSecondsRealtime(.08f);
            Time.timeScale = previousTimeScale;
            hitstopRunning = false;
        }
        private void OnDisable() { if (hitstopRunning) { Time.timeScale = previousTimeScale; hitstopRunning = false; } }
    }
}
