using System;
using System.Collections;
using System.IO;
using System.Linq;
using Duelverse.App;
using Duelverse.Core;
using Duelverse.Presentation;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ByocPlayModeCheck
{
    public static bool Passed { get; private set; }
    public static void Start()
    {
        Passed=false;
        new GameObject("BYOC check").AddComponent<ByocCheckRunner>();
    }
    public static void Pass()=>Passed=true;
}

public sealed class ByocCheckRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.."));
        string source=Path.Combine(root,"engine/Duelverse.Tests/Fixtures/byoc_pack");
        string userPack=Path.Combine(DuelSessionManager.UserPacksRoot,"t44_byoc");
        if(Directory.Exists(userPack))Directory.Delete(userPack,true);
        CopyDirectory(source,userPack);

        var manager=DuelSessionManager.GetOrCreate();
        manager.ReloadContentPacks();
        Require(manager.LoadedPackCount==2,"priority merge did not load both packs");
        Require(manager.CatalogCardCodes.Contains(90000025u),"25th card is absent from the merged catalog");
        var resolver=PresentationResolver.LoadDirectories(new[]{
            Path.Combine(root,"content/packs/astral_genesis/presentations"),
            Path.Combine(userPack,"presentations")});
        Require(resolver.Resolve(new PresentationEvent(PresentationEventKind.Summon,90000001,default),16)?.id=="summon_byoc",
            "higher-priority user presentation did not override the built-in binding");

        manager.SelectDeck("astral_dragon");
        manager.OpenDeckBuilder();
        yield return null;
        var builder=UnityEngine.Object.FindFirstObjectByType<DeckBuilderUi>();
        Require(builder!=null,"deck builder did not open");
        builder.SetFilters("BYOC",16,1,0);
        Require(builder.FilteredCardCount==1,"25th card cannot be found through builder filters");
        builder.SetFilters("",0,0,0);
        bool firstAdd=builder.TryAdd(90000025,DeckSection.Main,out string firstMessage);
        Require(firstAdd,"first BYOC card add failed: "+firstMessage);
        Require(builder.TryAdd(90000025,DeckSection.Main,out _),"second BYOC card add failed");
        Require(builder.TryAdd(90000025,DeckSection.Main,out _),"third BYOC card add failed");
        var builtIn=new CardPackLoader().Scan(Path.Combine(root,"content/packs")).Single();
        var sourceDeck=builtIn.Decks.Single(deck=>deck.Name=="astral_dragon");
        foreach(uint id in sourceDeck.Main)
        {
            if(builder.MainCount>=20)break;
            builder.TryAdd(id,DeckSection.Main,out _);
        }
        foreach(uint id in sourceDeck.Extra)builder.TryAdd(id,DeckSection.Extra,out _);
        Require(builder.MainCount==20,"builder fixture did not reach 20 main cards");
        Require(builder.Save(out string saveMessage),saveMessage);
        string deckId=builder.DeckId;
        string ydk=Path.Combine(DuelSessionManager.UserDecksRoot,deckId+".ydk");
        UnityEngine.Object.Destroy(builder.gameObject);
        manager.RefreshDeckChoices(deckId);
        Require(manager.AvailableDeckIds.Contains(deckId),"saved BYOC deck is absent from lobby choices");
        Require(manager.SelectDeck(deckId),"BYOC deck could not be selected");

        manager.QuickDuel();
        double deadline=Time.realtimeSinceStartup+20;
        while((SceneManager.GetActiveScene().name!="DuelArena" || manager.Adapter==null) && Time.realtimeSinceStartup<deadline)
            yield return null;
        Require(manager.Error==null,"BYOC duel failed: "+manager.Error);
        Require(manager.Adapter!=null && SceneManager.GetActiveScene().name=="DuelArena","BYOC deck did not start a native duel");
        // Opening hands are random, so a snapshot could legitimately hide the
        // 25th card in the deck. Assert on the exact main deck handed to the
        // native engine instead.
        Require(manager.LastSubmittedPlayerDeck.Contains(90000025u),
            "25th card is absent from the deck submitted to the native engine");

        manager.ReturnToLobby();
        deadline=Time.realtimeSinceStartup+10;
        while(SceneManager.GetActiveScene().name!="Lobby" && Time.realtimeSinceStartup<deadline)yield return null;
        using(var repository=new DeckRepository(DuelSessionManager.UserDatabasePath))repository.DeleteDeck(deckId);
        if(File.Exists(ydk))File.Delete(ydk);
        Directory.Delete(userPack,true);
        manager.ReloadContentPacks();
        Require(manager.LoadedPackCount==1,"runtime did not unload the external pack");
        Debug.Log("BYOC_PLAYMODE_PASSED priority card/presentation merge, builder search, save and native duel");
        ByocPlayModeCheck.Pass();
    }

    private static void CopyDirectory(string source,string destination)
    {
        Directory.CreateDirectory(destination);
        foreach(string file in Directory.GetFiles(source))File.Copy(file,Path.Combine(destination,Path.GetFileName(file)));
        foreach(string directory in Directory.GetDirectories(source))CopyDirectory(directory,Path.Combine(destination,Path.GetFileName(directory)));
    }
    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
}
