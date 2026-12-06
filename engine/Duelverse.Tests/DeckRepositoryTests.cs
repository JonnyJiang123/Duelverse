using System;
using System.IO;
using System.Linq;
using Duelverse.Core;
using NUnit.Framework;

namespace Duelverse.Tests
{
    public class DeckRepositoryTests
    {
        [Test]
        public void SavesReloadsAndExportsAValidDeckWithoutMutatingFixture()
        {
            string root=TestContext.CurrentContext.TestDirectory;
            string database=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".db");
            string ydk=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".ydk");
            File.Copy(Path.Combine(root,"duelverse.db"),database);
            try
            {
                var pack=new CardPackLoader().Scan(Path.Combine(root,"Packs")).Single();
                using var cards=new SqliteRepository(Path.Combine(root,"cards.cdb"));
                var catalog=cards.ReadAllCards().ToDictionary(c=>(uint)c.Id);
                var source=pack.Decks.Single(d=>d.Name=="astral_dragon");
                var deck=new DuelDeckDefinition("builder_test","构筑器测试","MR5","",
                    source.Main.GroupBy(id=>id).Select(g=>new DeckCardEntry(DeckSection.Main,g.Key,g.Count()))
                        .Concat(source.Extra.GroupBy(id=>id).Select(g=>new DeckCardEntry(DeckSection.Extra,g.Key,g.Count()))));

                using(var repository=new DeckRepository(database)) repository.SaveDeck(deck,catalog);
                using(var repository=new DeckRepository(database,true))
                {
                    var loaded=repository.LoadDecks().Single(d=>d.DeckId=="builder_test");
                    Assert.That(loaded.Count(DeckSection.Main),Is.EqualTo(20));
                    Assert.That(loaded.Expanded(DeckSection.Extra),Is.EqualTo(new uint[]{90000013}));
                }
                DeckRepository.ExportYdk(deck,ydk);
                string exported=File.ReadAllText(ydk);
                Assert.That(exported,Does.Contain("#main\n90000001\n"));
                Assert.That(exported,Does.Contain("#extra\n90000013\n!side"));
            }
            finally
            {
                File.Delete(database);
                File.Delete(ydk);
            }
        }

        [Test]
        public void RejectsFourthCopyWrongSectionAndUnknownCards()
        {
            string root=TestContext.CurrentContext.TestDirectory;
            using var cards=new SqliteRepository(Path.Combine(root,"cards.cdb"));
            var catalog=cards.ReadAllCards().ToDictionary(c=>(uint)c.Id);
            var entries=new[]
            {
                new DeckCardEntry(DeckSection.Main,90000003,4),
                new DeckCardEntry(DeckSection.Main,90000013,1),
                new DeckCardEntry(DeckSection.Extra,90000001,1),
                new DeckCardEntry(DeckSection.Side,99999999,1)
            };
            var deck=new DuelDeckDefinition("invalid","无效卡组","MR5","",entries);
            var result=DeckRules.Validate(deck,catalog);
            Assert.That(result.IsValid,Is.False);
            Assert.That(result.Errors,Has.Some.Contains("3 copies"));
            Assert.That(result.Errors,Has.Some.Contains("belongs in the extra deck"));
            Assert.That(result.Errors,Has.Some.Contains("Unknown card"));
        }
    }
}
