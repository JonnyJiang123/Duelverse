#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter.Native;

namespace Duelverse.EngineAdapter
{
    public sealed class PackCardRepository : ICardRepository
    {
        private readonly Dictionary<uint,CardRecord> cards;
        private readonly string scripts,shared;
        public PackCardRepository(CardPack pack,string sharedScriptsDirectory)
        {
            if(pack==null)throw new ArgumentNullException(nameof(pack));
            scripts=Path.Combine(pack.DirectoryPath,pack.Manifest.ScriptsDir);
            shared=sharedScriptsDirectory ?? throw new ArgumentNullException(nameof(sharedScriptsDirectory));
            using var db=new SqliteRepository(Path.Combine(pack.DirectoryPath,pack.Manifest.Database));
            cards=db.ReadAllCards().ToDictionary(c=>checked((uint)c.Id),Convert);
        }
        private static CardRecord Convert(SqliteCard c)
        {
            ulong packed=unchecked((ulong)c.SetCode);var setcodes=new List<ushort>();
            for(int i=0;i<4;i++){ushort value=(ushort)(packed>>(16*i));if(value!=0)setcodes.Add(value);}
            uint level=unchecked((uint)c.Level);
            return new CardRecord{Code=checked((uint)c.Id),Alias=(uint)c.Alias,Type=(uint)c.Type,Level=level&0xff,
                LScale=(level>>24)&0xff,RScale=(level>>16)&0xff,Attribute=(uint)c.Attribute,Race=c.Race,
                Attack=(int)c.Attack,Defense=(int)c.Defense,SetCodes=setcodes.ToArray()};
        }
        public bool TryGetCardData(uint code,out CardRecord record)=>cards.TryGetValue(code,out record!);
        public bool TryLoadScriptBytes(string name,out byte[] bytes)
        {
            if(string.IsNullOrEmpty(name) || Path.GetFileName(name)!=name){bytes=Array.Empty<byte>();return false;}
            string path=Path.Combine(scripts,name);if(!File.Exists(path))path=Path.Combine(shared,name);
            if(!File.Exists(path)){bytes=Array.Empty<byte>();return false;}bytes=File.ReadAllBytes(path);return true;
        }
    }

    /// <summary>Combines packs in ascending priority order; reverse lookup gives the highest priority entry.</summary>
    public sealed class CompositeCardRepository : ICardRepository
    {
        private readonly IReadOnlyList<ICardRepository> repositories;
        public CompositeCardRepository(IEnumerable<ICardRepository> repositories)
        {
            this.repositories=(repositories ?? throw new ArgumentNullException(nameof(repositories))).ToArray();
            if(this.repositories.Any(repository=>repository==null))throw new ArgumentException("Card repositories cannot contain null.",nameof(repositories));
        }
        public bool TryGetCardData(uint code,out CardRecord record)
        {
            for(int i=repositories.Count-1;i>=0;i--)
                if(repositories[i].TryGetCardData(code,out record!))return true;
            record=null!;return false;
        }
        public bool TryLoadScriptBytes(string name,out byte[] bytes)
        {
            for(int i=repositories.Count-1;i>=0;i--)
                if(repositories[i].TryLoadScriptBytes(name,out bytes!))return true;
            bytes=Array.Empty<byte>();return false;
        }
    }
}
