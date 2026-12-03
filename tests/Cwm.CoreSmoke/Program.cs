using System.Buffers.Binary;
using CronoxWallpaperManager;

static void Assert(bool value,string message){if(!value)throw new Exception(message);}
static void Header(Stream s,int size,string name){Span<byte> bytes=stackalloc byte[8];BinaryPrimitives.WriteInt32BigEndian(bytes[..4],size);System.Text.Encoding.ASCII.GetBytes(name.AsSpan(),bytes[4..]);s.Write(bytes);}
static void MakeMp4(string path,int payload){using var s=File.Create(path);Header(s,16,"ftyp");s.Write(new byte[8]);Header(s,17,"moov");Header(s,9,"trak");s.WriteByte(0);Header(s,payload+8,"mdat");s.SetLength(s.Position+payload);}
var scratch=Path.Combine(Path.GetTempPath(),"cwm-smoke-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(scratch);
try{
    // Synthetic boxes exercise structure only, not actual codec decoding.
    var large=Path.Combine(scratch,"large.mp4");MakeMp4(large,21*1024*1024);
    Assert(Mp4Validation.IsValid(large),"A structurally valid output above 20 MiB must not be rejected by the MP4 guard");
    var copied=Path.Combine(scratch,"copy.mp4");await Mp4Validation.CopyWhenComplete(large,copied,_=>{},()=>Task.FromResult(true));
    Assert(new FileInfo(copied).Length==new FileInfo(large).Length,"Large output copy must preserve length");
    var bad=Path.Combine(scratch,"bad.mp4");File.WriteAllBytes(bad,new byte[48]);Assert(!Mp4Validation.IsValid(bad),"48-byte output must fail structural validation");
    var source=Path.Combine(scratch,"source.mp4");MakeMp4(source,1024);
    var f=new FileInfo(source);var w=new Wallpaper{Source=source,Cache=copied,SourceLength=f.Length,SourceTicks=f.LastWriteTimeUtc.Ticks};
    Assert(!Storage.IsReady(w),"Legacy unknown cache must not be reused");w.CacheEngine=Storage.NativeEngine;Assert(Storage.IsReady(w),"Native cache should be reusable");
    using(var stream=File.OpenWrite(source))stream.SetLength(Storage.MaxSourceBytes+1);f.Refresh();w.SourceLength=f.Length;w.SourceTicks=f.LastWriteTimeUtc.Ticks;Assert(!Storage.IsReady(w),"Oversized source must not be reusable");
    // Tests run from their own build output, never from the installed app directory.
    Storage.Init();LogStore.Clear();var log=Storage.Resolve("logs/cwm.log");using(var stream=File.Create(log))stream.SetLength(5L*1024*1024-8);LogStore.Write("rotate this message");Assert(File.Exists(Storage.Resolve("logs/cwm.1.log")),"Log must rotate");
    var archived=Storage.Resolve("logs/cwm.1.log");File.SetLastWriteTimeUtc(archived,DateTime.UtcNow.AddDays(-8));LogStore.Maintain();Assert(!File.Exists(archived),"Expired log must be deleted");LogStore.Clear();
    Console.WriteLine("Core smoke checks passed. Hardware and codec playback are not covered.");
}finally{Directory.Delete(scratch,true);}
namespace CronoxWallpaperManager { internal static class L { public static string Get(string text)=>text;public static string T(string zh,string en)=>en; } }
