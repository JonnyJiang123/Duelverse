#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Duelverse.Core
{
    public enum DeckSection { Main, Extra, Side }

    public sealed class DeckCardEntry
    {
        public DeckSection Section { get; }
        public uint CardId { get; }
        public int Quantity { get; }
        public DeckCardEntry(DeckSection section, uint cardId, int quantity)
        {
            if (!Enum.IsDefined(typeof(DeckSection), section)) throw new ArgumentOutOfRangeException(nameof(section));
            if (cardId == 0 || quantity <= 0) throw new ArgumentOutOfRangeException(nameof(cardId));
            Section=section; CardId=cardId; Quantity=quantity;
        }
    }

    public sealed class DuelDeckDefinition
    {
        public string DeckId { get; }
        public string Name { get; }
        public string Format { get; }
        public string UpdatedAt { get; }
        public IReadOnlyList<DeckCardEntry> Cards { get; }
        public DuelDeckDefinition(string deckId,string name,string format,string updatedAt,IEnumerable<DeckCardEntry> cards)
        {
            DeckId=deckId ?? ""; Name=name ?? ""; Format=string.IsNullOrWhiteSpace(format) ? "MR5" : format;
            UpdatedAt=updatedAt ?? ""; Cards=(cards ?? throw new ArgumentNullException(nameof(cards))).ToArray();
        }
        public int Count(DeckSection section) => Cards.Where(c=>c.Section==section).Sum(c=>c.Quantity);
        public IReadOnlyList<uint> Expanded(DeckSection section) => Cards.Where(c=>c.Section==section)
            .SelectMany(c=>Enumerable.Repeat(c.CardId,c.Quantity)).ToArray();
    }

    public sealed class DeckValidationResult
    {
        public bool IsValid => Errors.Count==0;
        public IReadOnlyList<string> Errors { get; }
        public DeckValidationResult(IEnumerable<string> errors) { Errors=errors.ToArray(); }
    }

    public static class DeckRules
    {
        public const int MainDeckSize=20, ExtraDeckLimit=15, SideDeckLimit=15, SameNameLimit=3;
        public static bool IsExtraDeck(uint cardType) => (cardType & (0x40u|0x2000u|0x800000u|0x4000000u)) != 0;
        public static DeckValidationResult Validate(DuelDeckDefinition deck,IReadOnlyDictionary<uint,SqliteCard> catalog)
        {
            if (deck==null) throw new ArgumentNullException(nameof(deck));
            if (catalog==null) throw new ArgumentNullException(nameof(catalog));
            var errors=new List<string>();
            if (string.IsNullOrWhiteSpace(deck.DeckId) || deck.DeckId.Any(c=>!(char.IsLetterOrDigit(c)||c=='_'||c=='-')))
                errors.Add("Deck ID must contain only letters, digits, underscore or hyphen.");
            if (string.IsNullOrWhiteSpace(deck.Name)) errors.Add("Deck name is required.");
            if (deck.Count(DeckSection.Main)!=MainDeckSize) errors.Add("Main deck must contain exactly 20 cards.");
            if (deck.Count(DeckSection.Extra)>ExtraDeckLimit) errors.Add("Extra deck cannot exceed 15 cards.");
            if (deck.Count(DeckSection.Side)>SideDeckLimit) errors.Add("Side deck cannot exceed 15 cards.");
            var entries=deck.Cards.GroupBy(c=>(c.Section,c.CardId)).Select(g=>new DeckCardEntry(g.Key.Item1,g.Key.Item2,g.Sum(c=>c.Quantity))).ToArray();
            foreach(var entry in entries)
            {
                if(entry.Quantity>SameNameLimit) errors.Add("A card cannot exceed 3 copies.");
                if(!catalog.TryGetValue(entry.CardId,out var card)) { errors.Add("Unknown card "+entry.CardId+"."); continue; }
                if(IsExtraDeck((uint)card.Type) && entry.Section!=DeckSection.Extra) errors.Add(card.Name+" belongs in the extra deck.");
                if(!IsExtraDeck((uint)card.Type) && entry.Section==DeckSection.Extra) errors.Add(card.Name+" cannot be placed in the extra deck.");
            }
            foreach(var group in entries.Select(e=>catalog.TryGetValue(e.CardId,out var card) ? (card,entry:e) : (card:null,entry:e))
                .Where(x=>x.card!=null).GroupBy(x=>x.card!.Name,StringComparer.Ordinal))
            {
                int count=group.Sum(x=>x.entry.Quantity);
                if(count>SameNameLimit) errors.Add("Card name '"+group.Key+"' exceeds 3 copies across the deck.");
            }
            return new DeckValidationResult(errors);
        }
    }

    /// <summary>Owns player deck persistence and YDK export; it never modifies card databases.</summary>
    public sealed class DeckRepository : IDisposable
    {
        private const int Ok=0, Row=100, Done=101, ReadWrite=2, Transient=-1;
        private IntPtr database;

        public DeckRepository(string databasePath,bool readOnly=false)
        {
            if(string.IsNullOrWhiteSpace(databasePath)) throw new ArgumentException("A database path is required.",nameof(databasePath));
            string path=Path.GetFullPath(databasePath);
            if(!File.Exists(path)) throw new FileNotFoundException("Deck database not found.",path);
            int result=sqlite3_open_v2(path,out database,readOnly?1:ReadWrite,IntPtr.Zero);
            if(result!=Ok) { string message=ErrorMessage(); if(database!=IntPtr.Zero)sqlite3_close_v2(database); database=IntPtr.Zero; throw new InvalidDataException("SQLite open failed: "+message); }
            if(!readOnly) Exec("PRAGMA foreign_keys = ON;");
        }

        public void VerifyWritable()
        {
            EnsureOpen();
            Exec("BEGIN IMMEDIATE;");
            try
            {
                Exec("CREATE TABLE IF NOT EXISTS _duelverse_write_probe(id INTEGER PRIMARY KEY);");
                Exec("INSERT OR REPLACE INTO _duelverse_write_probe(id) VALUES(1);");
                Exec("DELETE FROM _duelverse_write_probe WHERE id=1;");
                Exec("COMMIT;");
            }
            catch
            {
                try { Exec("ROLLBACK;"); } catch { }
                throw;
            }
        }

        public IReadOnlyList<DuelDeckDefinition> LoadDecks()
        {
            EnsureOpen();
            const string sql="SELECT deck_id,name,format,updated_at FROM deck ORDER BY name,deck_id";
            IntPtr statement=Prepare(sql);
            try
            {
                var rows=new List<(string id,string name,string format,string updated)>();
                int result;
                while((result=sqlite3_step(statement))==Row)
                    rows.Add((Text(statement,0),Text(statement,1),Text(statement,2),Text(statement,3)));
                if(result!=Done) throw Error("SQLite deck read failed");
                return rows.Select(r=>new DuelDeckDefinition(r.id,r.name,r.format,r.updated,LoadCards(r.id))).ToArray();
            }
            finally {sqlite3_finalize(statement);}
        }

        public IReadOnlyDictionary<uint,int> LoadCardTiers()
        {
            EnsureOpen();
            using var statement=Statement("SELECT card_id,MAX(tier) FROM card_asset GROUP BY card_id ORDER BY card_id");
            var tiers=new Dictionary<uint,int>();
            int result;
            while((result=sqlite3_step(statement.Statement))==Row)
                tiers[checked((uint)sqlite3_column_int64(statement.Statement,0))]=sqlite3_column_int(statement.Statement,1);
            if(result!=Done) throw Error("SQLite card tier read failed");
            return tiers;
        }

        public void SaveDeck(DuelDeckDefinition deck,IReadOnlyDictionary<uint,SqliteCard> catalog)
        {
            EnsureOpen();
            var validation=DeckRules.Validate(deck,catalog);
            if(!validation.IsValid) throw new InvalidDataException(string.Join(" ",validation.Errors));
            string updated=DateTimeOffset.UtcNow.ToString("O",CultureInfo.InvariantCulture);
            Exec("BEGIN IMMEDIATE;");
            try
            {
                using var upsert=Statement("INSERT INTO deck(deck_id,name,format,updated_at) VALUES(?1,?2,?3,?4) ON CONFLICT(deck_id) DO UPDATE SET name=excluded.name,format=excluded.format,updated_at=excluded.updated_at");
                BindText(upsert.Statement,1,deck.DeckId); BindText(upsert.Statement,2,deck.Name);
                BindText(upsert.Statement,3,deck.Format); BindText(upsert.Statement,4,updated); StepDone(upsert.Statement);
                using var clear=Statement("DELETE FROM deck_card WHERE deck_id=?1"); BindText(clear.Statement,1,deck.DeckId); StepDone(clear.Statement);
                foreach(var entry in deck.Cards.GroupBy(c=>(c.Section,c.CardId)).Select(g=>(section:g.Key.Section,id:g.Key.CardId,quantity:g.Sum(c=>c.Quantity))))
                {
                    using var insert=Statement("INSERT INTO deck_card(deck_id,section,card_id,quantity) VALUES(?1,?2,?3,?4)");
                    BindText(insert.Statement,1,deck.DeckId); BindText(insert.Statement,2,SectionName(entry.section));
                    sqlite3_bind_int64(insert.Statement,3,entry.id); sqlite3_bind_int(insert.Statement,4,entry.quantity); StepDone(insert.Statement);
                }
                Exec("COMMIT;");
            }
            catch { try{Exec("ROLLBACK;");}catch{} throw; }
        }

        public void DeleteDeck(string deckId)
        {
            EnsureOpen();
            using var statement=Statement("DELETE FROM deck WHERE deck_id=?1");
            BindText(statement.Statement,1,deckId);
            StepDone(statement.Statement);
        }

        public static void ExportYdk(DuelDeckDefinition deck,string path)
        {
            if(deck==null) throw new ArgumentNullException(nameof(deck));
            if(string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A YDK path is required.",nameof(path));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
            var lines=new List<string>{"#created by Duelverse","#main"};
            lines.AddRange(deck.Expanded(DeckSection.Main).Select(id=>id.ToString(CultureInfo.InvariantCulture)));
            lines.Add("#extra"); lines.AddRange(deck.Expanded(DeckSection.Extra).Select(id=>id.ToString(CultureInfo.InvariantCulture)));
            lines.Add("!side"); lines.AddRange(deck.Expanded(DeckSection.Side).Select(id=>id.ToString(CultureInfo.InvariantCulture)));
            File.WriteAllLines(path,lines,new UTF8Encoding(false));
        }

        private IReadOnlyList<DeckCardEntry> LoadCards(string deckId)
        {
            using var query=Statement("SELECT section,card_id,quantity FROM deck_card WHERE deck_id=?1 ORDER BY section,card_id");
            BindText(query.Statement,1,deckId);
            var entries=new List<DeckCardEntry>();
            int result;
            while((result=sqlite3_step(query.Statement))==Row)
                entries.Add(new DeckCardEntry(ParseSection(Text(query.Statement,0)),checked((uint)sqlite3_column_int64(query.Statement,1)),sqlite3_column_int(query.Statement,2)));
            if(result!=Done) throw Error("SQLite deck cards read failed");
            return entries;
        }
        private static string SectionName(DeckSection section)=>section switch {DeckSection.Main=>"main",DeckSection.Extra=>"extra",_=>"side"};
        private static DeckSection ParseSection(string value)=>value switch {"main"=>DeckSection.Main,"extra"=>DeckSection.Extra,"side"=>DeckSection.Side,_=>throw new InvalidDataException("Unknown deck section: "+value)};
        private IntPtr Prepare(string sql)
        {
            int result=sqlite3_prepare_v2(database,sql,-1,out IntPtr statement,IntPtr.Zero);
            if(result!=Ok){if(statement!=IntPtr.Zero)sqlite3_finalize(statement);throw new InvalidDataException("SQLite prepare failed: "+ErrorMessage());}
            return statement;
        }
        private void Exec(string sql)
        {
            if(sqlite3_exec(database,sql,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)!=Ok) throw Error("SQLite statement failed");
        }
        private void StepDone(IntPtr statement) {int result=sqlite3_step(statement);if(result!=Done)throw Error("SQLite write failed");}
        private static void BindText(IntPtr statement,int index,string value)
        {
            byte[] bytes=Encoding.UTF8.GetBytes(value+"\0");
            if(sqlite3_bind_text(statement,index,bytes,bytes.Length-1,new IntPtr(Transient))!=Ok) throw new InvalidDataException("SQLite text bind failed.");
        }
        private static string Text(IntPtr statement,int column)
        {
            IntPtr data=sqlite3_column_text(statement,column);int length=sqlite3_column_bytes(statement,column);
            if(data==IntPtr.Zero) return "";
            var bytes=new byte[length];if(length!=0)Marshal.Copy(data,bytes,0,length);return Encoding.UTF8.GetString(bytes);
        }
        private InvalidDataException Error(string prefix)=>new InvalidDataException(prefix+": "+ErrorMessage());
        private string ErrorMessage()=>database==IntPtr.Zero?"unknown error":Marshal.PtrToStringAnsi(sqlite3_errmsg(database)) ?? "unknown error";
        private void EnsureOpen(){if(database==IntPtr.Zero)throw new ObjectDisposedException(nameof(DeckRepository));}
        private sealed class StatementHandle : IDisposable
        {
            public IntPtr Statement { get; }
            public StatementHandle(IntPtr statement){Statement=statement;}
            public void Dispose(){if(Statement!=IntPtr.Zero)sqlite3_finalize(Statement);}
        }
        private StatementHandle Statement(string sql)=>new StatementHandle(Prepare(sql));
        public void Dispose(){if(database!=IntPtr.Zero){sqlite3_close_v2(database);database=IntPtr.Zero;}}

        private const string Library="sqlite3";
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_exec(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)] string sql,IntPtr callback,IntPtr argument,IntPtr error);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)] string sql,int length,out IntPtr statement,IntPtr tail);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_step(IntPtr statement);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_bind_text(IntPtr statement,int index,byte[] value,int length,IntPtr destructor);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_bind_int64(IntPtr statement,int index,long value);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_bind_int(IntPtr statement,int index,int value);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_column_type(IntPtr statement,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern long sqlite3_column_int64(IntPtr statement,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_column_int(IntPtr statement,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_text(IntPtr statement,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_column_bytes(IntPtr statement,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern IntPtr sqlite3_errmsg(IntPtr db);
    }
}
