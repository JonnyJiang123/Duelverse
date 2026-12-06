using System;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using NUnit.Framework;

namespace Duelverse.Tests;
public class CardPackLoaderTests
{
    private string root;
    [SetUp] public void SetUp()
    {
        root=Path.Combine(Path.GetTempPath(),"duelverse-pack-"+Guid.NewGuid().ToString("N"));
        CopyDirectory(Path.Combine(TestContext.CurrentContext.TestDirectory,"Packs","astral_genesis"),Path.Combine(root,"astral_genesis"));
    }
    [TearDown] public void TearDown() { if(Directory.Exists(root)) Directory.Delete(root,true); }
    private static void CopyDirectory(string source,string destination)
    {
        Directory.CreateDirectory(destination);
        foreach(var file in Directory.GetFiles(source)) File.Copy(file,Path.Combine(destination,Path.GetFileName(file)));
        foreach(var dir in Directory.GetDirectories(source)) CopyDirectory(dir,Path.Combine(destination,Path.GetFileName(dir)));
    }
    [Test] public void ScansOriginalPackAndBothCompleteDemoDecks()
    {
        var pack=new CardPackLoader().Scan(root).Single();
        Assert.That(pack.Manifest.PackId,Is.EqualTo("astral_genesis"));
        Assert.That(pack.Decks.Select(d=>d.Name),Is.EqualTo(new[]{"astral_dragon","shadow_mage"}));
        Assert.That(pack.Decks.Select(d=>d.Main.Count),Is.EqualTo(new[]{20,20}));
        Assert.That(pack.Decks[0].Extra,Is.EqualTo(new uint[]{90000013}));
        Assert.That(pack.Decks[1].Extra,Is.Empty);
        Assert.That(pack.Decks.SelectMany(d=>d.Side),Is.Empty);
    }
    [TestCase("unknown")] [TestCase("too_many")] [TestCase("wrong_section")]
    public void RejectsInvalidDecks(string kind)
    {
        string path=Path.Combine(root,"astral_genesis","decks","astral_dragon.ydk");
        string deck=File.ReadAllText(path);
        if(kind=="unknown")deck=deck.Replace("90000001","99999999");
        if(kind=="too_many")deck=deck.Replace("90000004\n","90000003\n");
        if(kind=="wrong_section")deck=deck.Replace("90000013","90000007");
        File.WriteAllText(path,deck);
        Assert.Throws<InvalidDataException>(()=>new CardPackLoader().Scan(root));
    }
    [Test] public void RejectsPackPathTraversal()
    {
        string path=Path.Combine(root,"astral_genesis","pack.json");
        File.WriteAllText(path,File.ReadAllText(path).Replace("cards.cdb","../cards.cdb"));
        Assert.Throws<InvalidDataException>(()=>new CardPackLoader().Scan(root));
    }
    [Test] public void MergesUserPackByPriorityAndFindsTwentyFifthCard()
    {
        string userRoot=Path.Combine(root,"user_packs");
        CopyDirectory(Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures","byoc_pack"),Path.Combine(userRoot,"byoc_test"));
        var packs=new CardPackLoader().ScanRoots(root,userRoot);
        Assert.That(packs.Select(pack=>pack.Manifest.PackId),Is.EqualTo(new[]{"astral_genesis","byoc_test"}));
        var merged=new System.Collections.Generic.Dictionary<uint,SqliteCard>();
        foreach(var pack in packs)
            using(var database=new SqliteRepository(Path.Combine(pack.DirectoryPath,pack.Manifest.Database)))
                foreach(var card in database.ReadAllCards())merged[checked((uint)card.Id)]=card;
        Assert.That(merged.Count,Is.EqualTo(25));
        Assert.That(merged[90000025].Name,Is.EqualTo("BYOC 第 25 张测试卡"));
        var repository=new CompositeCardRepository(packs.Select(pack=>
            new PackCardRepository(pack,Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures","ignis"))));
        Assert.That(repository.TryGetCardData(90000025,out var record),Is.True);
        Assert.That(record.Attack,Is.EqualTo(1400));
    }
}
