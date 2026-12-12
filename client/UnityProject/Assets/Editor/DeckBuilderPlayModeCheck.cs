using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.App;
using Duelverse.Core;
using Duelverse.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class DeckBuilderPlayModeCheck
{
    public static bool Passed { get; private set; }
    public static void Start()
    {
        Passed=false;
        new GameObject("Deck builder check").AddComponent<DeckBuilderCheckRunner>();
    }
    public static void Pass(){Passed=true;}
    public static void Fail(string message)
    {
        Debug.LogError("DECK_BUILDER_CHECK_FAILED "+message);
        EditorApplication.Exit(1);
    }
}

public sealed class DeckBuilderCheckRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        var manager=DuelSessionManager.GetOrCreate();
        manager.ReloadContentPacks();
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.."));
        string packPath=Path.Combine(root,"content/packs/astral_genesis");
        var pack=new CardPackLoader().Scan(Path.Combine(root,"content/packs")).Single();
        List<SqliteCard> cards;
        IReadOnlyDictionary<uint,int> tiers;
        using(var database=new SqliteRepository(Path.Combine(packPath,"cards.cdb"))) cards=database.ReadAllCards().ToList();
        using(var repository=new DeckRepository(Path.Combine(packPath,"duelverse.db"),true)) tiers=repository.LoadCardTiers();
        var builder=new GameObject("Builder check UI").AddComponent<DeckBuilderUi>();
        builder.Bind(cards,tiers,DuelSessionManager.UserDatabasePath,DuelSessionManager.UserDecksRoot,null,null,null);
        Canvas.ForceUpdateCanvases();
        var catalog=UiGeometryCheck.Find(builder.transform,"Catalog");
        var mainPanel=UiGeometryCheck.Find(builder.transform,"Main");
        var extraPanel=UiGeometryCheck.Find(builder.transform,"Extra");
        var sidePanel=UiGeometryCheck.Find(builder.transform,"Side");
        UiGeometryCheck.RequireNoOverlap(catalog,mainPanel,"catalog/main");
        UiGeometryCheck.RequireNoOverlap(mainPanel,extraPanel,"main/extra");
        UiGeometryCheck.RequireNoOverlap(extraPanel,sidePanel,"extra/side");
        UiGeometryCheck.RequireNoOverlap(catalog,sidePanel,"catalog/side");
        UiGeometryCheck.RequireAllTextsVisible(builder.transform,"deck builder text");
        var search=UiGeometryCheck.Find(catalog,"Input");
        var attribute=UiGeometryCheck.Find(catalog,"属性：全部");
        var kind=UiGeometryCheck.Find(catalog,"类型：怪兽");
        var tier=UiGeometryCheck.Find(catalog,"3D：全部");
        UiGeometryCheck.RequireHorizontalGap(search,attribute,16,"search/attribute");
        UiGeometryCheck.RequireHorizontalGap(attribute,kind,16,"attribute/kind");
        UiGeometryCheck.RequireHorizontalGap(kind,tier,16,"kind/tier");
        builder.SetFilters("星辉",16,1,1);
        Require(builder.FilteredCardCount==1,"combined name/attribute/monster/tier filter did not isolate the Tier 1 light card");
        builder.SetFilters("",0,0,0);

        var sourceDeck=pack.Decks.Single(deck=>deck.Name=="astral_dragon");
        Require(builder.TryAdd(90000003,DeckSection.Main,out _),"first copy rejected");
        Require(builder.TryAdd(90000003,DeckSection.Main,out _),"second copy rejected");
        Require(builder.TryAdd(90000003,DeckSection.Main,out _),"third copy rejected");
        Require(!builder.TryAdd(90000003,DeckSection.Main,out string limit),"fourth copy was accepted");
        Require(limit.Contains("3"),"fourth-copy error was not explicit");
        Require(builder.TryRemove(90000003,DeckSection.Main,out _),"copy-limit fixture could not remove the third copy");
        Require(builder.TryRemove(90000003,DeckSection.Main,out _),"copy-limit fixture could not remove the second copy");
        Require(builder.TryRemove(90000003,DeckSection.Main,out _),"copy-limit fixture could not remove the first copy");
        foreach(uint id in sourceDeck.Main)
            Require(builder.TryAdd(id,DeckSection.Main,out string addMessage),addMessage);
        foreach(uint id in sourceDeck.Extra)
            Require(builder.TryAdd(id,DeckSection.Extra,out string addMessage),addMessage);
        Canvas.ForceUpdateCanvases();
        var mainViewport=UiGeometryCheck.Find(mainPanel,"Viewport");
        var clearButton=UiGeometryCheck.Find(mainPanel,"清空");
        Require(clearButton!=null,"deck builder clear button missing");
        var viewportRect=UiGeometryCheck.WorldRect(mainViewport);
        var clearRect=UiGeometryCheck.WorldRect(clearButton);
        float scale=((RectTransform)mainPanel).GetComponentInParent<Canvas>().scaleFactor;
        Require((viewportRect.yMin-clearRect.yMax)/scale>=20f,"deck viewport/clear gap below 20px");
        UiGeometryCheck.RequireFirstItemAtTop(mainViewport.GetComponent<UnityEngine.UI.ScrollRect>(),20,"main deck rows");
        builder.SetFilters("",0,2,0);
        Require(builder.FilteredCardCount>0,"spell filter returned no cards");
        builder.SetFilters("",0,3,0);
        Require(builder.FilteredCardCount>0,"trap filter returned no cards");

        Require(builder.Save(out string saveMessage),saveMessage);
        string deckId=builder.DeckId;
        string ydk=Path.Combine(DuelSessionManager.UserDecksRoot,deckId+".ydk");
        Require(File.Exists(ydk),"YDK export was not created");
        using(var repository=new DeckRepository(DuelSessionManager.UserDatabasePath,true))
        {
            var saved=repository.LoadDecks().SingleOrDefault(deck=>deck.DeckId==deckId);
            Require(saved!=null,"saved deck was not reloaded from duelverse.db");
            Require(saved.Count(DeckSection.Main)==20,"saved main deck count is not 20");
            Require(saved.Expanded(DeckSection.Extra).Count()==1,"saved extra deck was not persisted");
        }
        Destroy(builder.gameObject);
        yield return null;

        manager.RefreshDeckChoices(deckId);
        Require(manager.AvailableDeckIds.Contains(deckId),"new deck did not appear in lobby choices");
        Require(manager.SelectDeck(deckId),"new deck could not be selected in lobby");
        Require(manager.SelectedDeckId==deckId,"lobby selection did not persist");
        manager.QuickDuel();
        double deadline=Time.realtimeSinceStartup+20;
        while((SceneManager.GetActiveScene().name!="DuelArena" || manager.Adapter==null || manager.CurrentPrompt==null) && Time.realtimeSinceStartup<deadline)
            yield return null;
        Require(manager.Error==null,"duel failed: "+manager.Error);
        Require(SceneManager.GetActiveScene().name=="DuelArena" && manager.Adapter!=null && manager.CurrentPrompt!=null,"selected custom deck did not start a playable duel");
        manager.ReturnToLobby();
        deadline=Time.realtimeSinceStartup+10;
        while((SceneManager.GetActiveScene().name!="Lobby" || manager.Adapter!=null) && Time.realtimeSinceStartup<deadline) yield return null;
        Require(SceneManager.GetActiveScene().name=="Lobby" && manager.Adapter==null,"could not return to lobby after custom deck duel");

        using(var repository=new DeckRepository(DuelSessionManager.UserDatabasePath)) repository.DeleteDeck(deckId);
        File.Delete(ydk);
        Debug.Log("DECK_BUILDER_PLAYMODE_PASSED filters, 3-copy limit, DB save, YDK export, lobby selection and duel start");
        DeckBuilderPlayModeCheck.Pass();
    }

    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
}
