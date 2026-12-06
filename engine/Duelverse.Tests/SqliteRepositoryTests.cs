using System;
using System.IO;
using System.Linq;
using Duelverse.Core;
using NUnit.Framework;
namespace Duelverse.Tests;
public class SqliteRepositoryTests
{
    [Test]
    public void ReadsAllOriginalCardsAndEveryEffectString()
    {
        using var repository=new SqliteRepository(Path.Combine(TestContext.CurrentContext.TestDirectory,"cards.cdb"));
        var cards=repository.ReadAllCards();
        Assert.That(cards.Select(c=>c.Id),Is.EqualTo(Enumerable.Range(90000001,24).Select(i=>(long)i)));
        Assert.That(cards.All(c=>!string.IsNullOrEmpty(c.Name)&&!string.IsNullOrEmpty(c.Description)),Is.True);
        Assert.That(cards.All(c=>c.EffectStrings.Count==16 && c.EffectStrings.All(s=>s!=null)),Is.True);
        Assert.That((cards[0].Type,cards[0].Attack,cards[0].Defense,cards[0].Race,cards[0].Attribute),Is.EqualTo((33L,2500L,2000L,8192UL,16L)));
        Assert.That((cards[12].Type,cards[13].Type,cards[22].Type),Is.EqualTo((0x2021L,0x80002L,0x100004L)));
    }
    [Test]
    public void MissingDatabaseIsNotCreated()
    {
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".cdb");
        Assert.Throws<FileNotFoundException>(()=>new SqliteRepository(path));
        Assert.That(File.Exists(path),Is.False);
    }
}
