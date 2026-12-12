#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using Duelverse.Presentation;
using UnityEngine;

namespace Duelverse.App
{
    public sealed partial class PlayerPerformanceRunner
    {
        private IEnumerator ProbeAddressables()
        {
            var factory = UnityEngine.Object.FindFirstObjectByType<MonsterVisualFactory>();
            if (factory == null) throw new InvalidOperationException("Monster factory missing for Addressables probe.");
            GameObject loaded = null;
            factory.CreateMonsterAsync(90000001, factory.transform, value => loaded = value);
            double deadline = Time.realtimeSinceStartupAsDouble + 20;
            while (loaded == null)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline)
                    throw new TimeoutException("Addressables monster probe timed out.");
                yield return null;
            }
            if (MonsterVisualFactory.PeakActiveAddressableHandles <= 0)
                throw new InvalidOperationException("Addressables handle peak stayed zero.");
            factory.ReleaseMonster(loaded);
            yield return null;
            if (MonsterVisualFactory.ActiveAddressableMonsterHandles != 0)
                throw new InvalidOperationException("Addressables handles leaked after release.");
        }

        private IEnumerator WarmMonsterAssets()
        {
            var factory = UnityEngine.Object.FindFirstObjectByType<MonsterVisualFactory>();
            if (factory == null) throw new InvalidOperationException("Monster factory missing for warmup.");
            uint[] ids = { 90000001, 90000002, 90000003, 90000004, 90000005, 90000009 };
            var loaded = new List<GameObject>();
            int pending = ids.Length;
            foreach (uint id in ids)
                factory.CreateMonsterAsync(id, factory.transform, value =>
                {
                    if (value != null) loaded.Add(value);
                    pending--;
                });
            double deadline = Time.realtimeSinceStartupAsDouble + 20;
            while (pending > 0)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline)
                    throw new TimeoutException("Monster shader warmup timed out.");
                yield return null;
            }
            foreach (var monster in loaded) factory.ReleaseMonster(monster);
            yield return null;
            Debug.Log("DUELVERSE_PERF_MONSTER_WARM count=" + loaded.Count);
            if (loaded.Count == 0) throw new InvalidOperationException("No Addressables monsters warmed.");
        }
    }
}
#endif
