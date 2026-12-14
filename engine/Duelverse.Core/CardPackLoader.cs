#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Duelverse.Core
{
    [DataContract]
    public sealed class CardPackManifest
    {
        [DataMember(Name="schemaVersion")] public int SchemaVersion { get; private set; }
        [DataMember(Name="packId")] public string PackId { get; private set; } = "";
        [DataMember(Name="displayName")] public string DisplayName { get; private set; } = "";
        [DataMember(Name="version")] public string Version { get; private set; } = "";
        [DataMember(Name="priority")] public int Priority { get; private set; }
        [DataMember(Name="database")] public string Database { get; private set; } = "";
        [DataMember(Name="scriptsDir")] public string ScriptsDir { get; private set; } = "";
        [DataMember(Name="presentationsDir")] public string PresentationsDir { get; private set; } = "";
        [DataMember(Name="decksDir")] public string DecksDir { get; private set; } = "";
    }
    public sealed class CardDeck
    {
        public string Name { get; }
        public IReadOnlyList<uint> Main { get; }
        public IReadOnlyList<uint> Extra { get; }
        public IReadOnlyList<uint> Side { get; }
        internal CardDeck(string name,List<uint> main,List<uint> extra,List<uint> side)
        { Name=name;Main=main.AsReadOnly();Extra=extra.AsReadOnly();Side=side.AsReadOnly(); }
    }
    public sealed class CardPack
    {
        public string DirectoryPath { get; }
        public CardPackManifest Manifest { get; }
        public IReadOnlyList<CardDeck> Decks { get; }
        internal CardPack(string directory,CardPackManifest manifest,List<CardDeck> decks)
        { DirectoryPath=directory;Manifest=manifest;Decks=decks.AsReadOnly(); }
    }
    // Loads self-contained local packs. BYOC priority merging belongs to T-4.4.
    public sealed class CardPackLoader
    {
        public IReadOnlyList<CardPack> ScanRoots(params string[] roots)
        {
            if(roots==null)throw new ArgumentNullException(nameof(roots));
            var packs=new List<CardPack>();var packIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(string root in roots.Where(path=>!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)))
                foreach(var pack in Scan(root))
                {
                    if(!packIds.Add(pack.Manifest.PackId))
                        throw new InvalidDataException("Duplicate card pack id: "+pack.Manifest.PackId);
                    packs.Add(pack);
                }
            return packs.OrderBy(pack=>pack.Manifest.Priority).ThenBy(pack=>pack.Manifest.PackId,StringComparer.Ordinal).ToArray();
        }
        public IReadOnlyList<CardPack> Scan(string root)
        {
            if(!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
            var packs=new List<CardPack>();
            foreach(string directory in Directory.GetDirectories(root).OrderBy(p=>p,StringComparer.Ordinal))
            {
                if(!File.Exists(Path.Combine(directory,"pack.json"))) continue;
                packs.Add(Load(directory));
            }
            return packs.AsReadOnly();
        }
        public CardPack Load(string directory)
        {
            if(!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
            string path=Path.Combine(directory,"pack.json");
            if(!File.Exists(path)) throw new FileNotFoundException("Pack manifest is missing.",path);
            CardPackManifest m;
            using(var stream=File.OpenRead(path))
                m=(CardPackManifest?)new DataContractJsonSerializer(typeof(CardPackManifest)).ReadObject(stream)
                    ?? throw new InvalidDataException("Empty pack manifest: "+path);
            if(m.SchemaVersion!=1 || string.IsNullOrWhiteSpace(m.PackId) || string.IsNullOrWhiteSpace(m.DisplayName) || string.IsNullOrWhiteSpace(m.Version))
                throw new InvalidDataException("Invalid pack manifest: "+path);
            string database=Resolve(directory,m.Database), decksPath=Resolve(directory,m.DecksDir);
            string scripts=Resolve(directory,m.ScriptsDir); Resolve(directory,m.PresentationsDir);
            if(!File.Exists(database) || !Directory.Exists(scripts) || !Directory.Exists(decksPath))
                throw new InvalidDataException("Pack database, scripts or decks directory is missing: "+directory);
            Dictionary<uint,SqliteCard> cards;
            using(var db=new SqliteRepository(database)) cards=db.ReadAllCards().ToDictionary(c=>checked((uint)c.Id));
            var decks=new List<CardDeck>();
            foreach(string deck in Directory.GetFiles(decksPath,"*.ydk").OrderBy(p=>p,StringComparer.Ordinal)) decks.Add(ReadDeck(deck,cards));
            return new CardPack(directory,m,decks);
        }
        private static string Resolve(string root,string relative)
        {
            if(string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) throw new InvalidDataException("Pack paths must be relative.");
            string parent=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string full=Path.GetFullPath(Path.Combine(parent,relative));
            if(!full.StartsWith(parent,StringComparison.Ordinal)) throw new InvalidDataException("Pack path escapes its directory: "+relative);
            return full;
        }
        private static CardDeck ReadDeck(string path,Dictionary<uint,SqliteCard> cards)
        {
            var main=new List<uint>();var extra=new List<uint>();var side=new List<uint>();List<uint>? current=null;
            bool seenMain=false,seenExtra=false,seenSide=false;
            foreach(string raw in File.ReadLines(path))
            {
                string line=raw.Trim();if(line.Length==0)continue;
                if(line=="#main") {if(seenMain || seenExtra || seenSide)throw new InvalidDataException("Invalid #main: "+path);seenMain=true;current=main;continue;}
                if(line=="#extra") {if(!seenMain || seenExtra || seenSide)throw new InvalidDataException("Invalid #extra: "+path);seenExtra=true;current=extra;continue;}
                if(line=="!side") {if(!seenExtra || seenSide)throw new InvalidDataException("Invalid !side: "+path);seenSide=true;current=side;continue;}
                if(line[0]=='#')continue;
                if(current==null || !uint.TryParse(line,NumberStyles.None,CultureInfo.InvariantCulture,out uint id) || !cards.TryGetValue(id,out SqliteCard? card))
                    throw new InvalidDataException("Invalid or unknown deck card '"+line+"' in "+path);
                bool isExtra=DeckRules.IsExtraDeck((uint)card.Type);
                if((current==main && isExtra) || (current==extra && !isExtra)) throw new InvalidDataException("Card is in the wrong deck section: "+id);
                current.Add(id);
            }
            var all=main.Concat(extra).Concat(side).ToArray();
            if(!seenMain || !seenExtra || !seenSide || main.Count!=DeckRules.MainDeckSize || extra.Count>DeckRules.ExtraDeckLimit ||
                side.Count>DeckRules.SideDeckLimit || all.GroupBy(x=>cards[x].Name,StringComparer.Ordinal).Any(g=>g.Count()>DeckRules.SameNameLimit))
                throw new InvalidDataException("Deck violates the 20-card demo format: "+path);
            return new CardDeck(Path.GetFileNameWithoutExtension(path),main,extra,side);
        }
    }
}
