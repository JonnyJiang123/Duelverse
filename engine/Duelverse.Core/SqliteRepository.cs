#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Duelverse.Core
{
    public sealed class SqliteCard
    {
        public long Id { get; internal set; }
        public long Ot { get; internal set; }
        public long Alias { get; internal set; }
        public long SetCode { get; internal set; }
        public long Type { get; internal set; }
        public long Attack { get; internal set; }
        public long Defense { get; internal set; }
        public long Level { get; internal set; }
        public ulong Race { get; internal set; }
        public long Attribute { get; internal set; }
        public long Category { get; internal set; }
        public string Name { get; internal set; } = "";
        public string Description { get; internal set; } = "";
        public IReadOnlyList<string> EffectStrings { get; internal set; } = Array.Empty<string>();

        public SqliteCard() { }

        public SqliteCard(long id, string name, long type, long attack, long defense, long level,
            ulong race = 0, long attribute = 0, long category = 0)
        {
            Id = id; Name = name; Type = type; Attack = attack; Defense = defense;
            Level = level; Race = race; Attribute = attribute; Category = category;
        }
    }

    // Reads the standard cards.cdb schema without UnityEngine or managed provider dependencies.
    // A repository must not be used concurrently, and must be disposed by its owner.
    public sealed class SqliteRepository : IDisposable
    {
        private const int Ok=0, Row=100, Done=101, Null=5, ReadOnly=1;
        private IntPtr database;
        public SqliteRepository(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("A database path is required.", nameof(path));
            if (!File.Exists(path)) throw new FileNotFoundException("Card database not found.", path);
            int result=sqlite3_open_v2(path,out database,ReadOnly,IntPtr.Zero);
            if(result!=Ok) { string message=ErrorMessage(); if(database!=IntPtr.Zero)sqlite3_close_v2(database); database=IntPtr.Zero; throw new InvalidDataException("SQLite open failed: "+message); }
        }
        public IReadOnlyList<SqliteCard> ReadAllCards()
        {
            if(database==IntPtr.Zero)throw new ObjectDisposedException(nameof(SqliteRepository));
            const string sql="SELECT d.id,d.ot,d.alias,d.setcode,d.type,d.atk,d.def,d.level,d.race,d.attribute,d.category,t.name,t.desc,t.str1,t.str2,t.str3,t.str4,t.str5,t.str6,t.str7,t.str8,t.str9,t.str10,t.str11,t.str12,t.str13,t.str14,t.str15,t.str16 FROM datas d JOIN texts t ON t.id=d.id ORDER BY d.id";
            int result=sqlite3_prepare_v2(database,sql,-1,out IntPtr statement,IntPtr.Zero);
            if(result!=Ok){if(statement!=IntPtr.Zero)sqlite3_finalize(statement);throw new InvalidDataException("SQLite prepare failed: "+ErrorMessage());}
            try
            {
                var cards=new List<SqliteCard>();
                while((result=sqlite3_step(statement))==Row)
                {
                    for(int column=0;column<29;column++)if(sqlite3_column_type(statement,column)==Null)throw new InvalidDataException($"Card column {column} is NULL.");
                    var strings=new string[16];for(int i=0;i<strings.Length;i++)strings[i]=Text(statement,13+i);
                    cards.Add(new SqliteCard { Id=Number(statement,0),Ot=Number(statement,1),Alias=Number(statement,2),SetCode=Number(statement,3),Type=Number(statement,4),Attack=Number(statement,5),Defense=Number(statement,6),Level=Number(statement,7),Race=unchecked((ulong)Number(statement,8)),Attribute=Number(statement,9),Category=Number(statement,10),Name=Text(statement,11),Description=Text(statement,12),EffectStrings=Array.AsReadOnly(strings) });
                }
                if(result!=Done)throw new InvalidDataException("SQLite read failed: "+ErrorMessage());
                return cards.AsReadOnly();
            }
            finally {sqlite3_finalize(statement);}
        }
        private static long Number(IntPtr statement,int column)=>sqlite3_column_int64(statement,column);
        private static string Text(IntPtr statement,int column)
        {
            IntPtr data=sqlite3_column_text(statement,column);int length=sqlite3_column_bytes(statement,column);
            if(data==IntPtr.Zero)throw new InvalidDataException("SQLite returned a null string.");
            var bytes=new byte[length];if(length!=0)Marshal.Copy(data,bytes,0,length);return Encoding.UTF8.GetString(bytes);
        }
        private string ErrorMessage()=>database==IntPtr.Zero?"unknown error":Marshal.PtrToStringAnsi(sqlite3_errmsg(database)) ?? "unknown error";
        public void Dispose(){if(database!=IntPtr.Zero){sqlite3_close_v2(database);database=IntPtr.Zero;}}
        private const string Library="sqlite3";
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)] string sql,int length,out IntPtr statement,IntPtr tail);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_step(IntPtr statement);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_column_type(IntPtr statement,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern long sqlite3_column_int64(IntPtr statement,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_text(IntPtr statement,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern int sqlite3_column_bytes(IntPtr statement,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] private static extern IntPtr sqlite3_errmsg(IntPtr db);
    }
}
