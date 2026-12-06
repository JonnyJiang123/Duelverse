using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.UI;

public static class ActionPanelPlayModeCheck
{
    public static void Run()
    {
        var panel = UnityEngine.Object.FindFirstObjectByType<DuelActionPanel>();
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        using (var db = new SqliteRepository(Path.Combine(pack.DirectoryPath, pack.Manifest.Database))) panel.SetCardCatalog(db.ReadAllCards());
        var fake = new Fake(); panel.Bind(fake, 0);
        fake.Raise(new EffectYesNoPrompt(0, 90000001, new LocInfoDto(0, 4, 0, 1), 0)); panel.Synchronize();
        Require(panel.GetComponentsInChildren<Text>().Any(t => t.gameObject.activeInHierarchy && t.text.Contains("星辉剑龙") && t.text.Contains("是否发动")), "Effect confirmation lacks card context");
        fake.Raise(new YesNoPrompt(0, 31)); panel.Synchronize();
        Require(panel.GetComponentsInChildren<Text>().Any(t => t.gameObject.activeInHierarchy && t.text.Contains("是否直接攻击")), "Direct attack confirmation lacks context");
        panel.Unbind(); Debug.Log("Validated contextual yes/no prompt labels in PlayMode.");
    }
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    sealed class Fake : IDuelEngineAdapter
    {
        public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced { add { } remove { } }
        public event Action<DuelPrompt> OnPromptRequested;
        public void Raise(DuelPrompt prompt) { OnPromptRequested?.Invoke(prompt); }
        public void InitializeDuel(DuelStartConfig config) { }
        public void StepUntilAwaitingOrEnd() { }
        public void SubmitResponse(DuelResponseDto response) { }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) => throw new NotSupportedException();
        public void Dispose() { }
    }
}
