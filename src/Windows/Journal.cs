using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Lumen.Windows;

/// <summary>Optional NTFS fast path. Only reads existing journals. Unknown or ambiguous states trigger enumeration.</summary>
public static class Journal
{
    public sealed record Snapshot(string Volume, ulong Id, long First, long Next, ulong RootId, HashSet<ulong> Directories)
    {
        public bool Covers(Snapshot last) => Volume == last.Volume && RootId == last.RootId && Id == last.Id &&
            last.Next >= First && last.Next <= Next;
    }
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name,uint access,uint share,nint sa,uint disposition,uint attributes,nint template);
    [DllImport("kernel32",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle file,uint code,byte[]? input,int inBytes,[Out] byte[] output,int outBytes,out int returned,nint overlap);
    [DllImport("kernel32",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file,[Out] byte[] info);
    static SafeFileHandle Volume(string path) => CreateFile(@"\\.\" + path[..2],0x80000000,7,0,3,0,0);
    public static ulong DirectoryId(string path)
    {
        using var file = CreateFile(path,0,7,0,3,0x02200000,0);
        byte[] info = new byte[52];
        if (file.IsInvalid || !GetFileInformationByHandle(file,info)) return 0;
        return ((ulong)BitConverter.ToUInt32(info,44)<<32) | BitConverter.ToUInt32(info,48);
    }
    public static Snapshot? Read(string root)
    {
        try
        {
            if (!Directory.Exists(root) || !Apps.Local(root) || new DriveInfo(root[..3]).DriveFormat != "NTFS") return null;
            using var volume = Volume(root);
            byte[] data = new byte[128];
            if (volume.IsInvalid || !DeviceIoControl(volume,0x900f4,null,0,data,data.Length,out int bytes,0) || bytes < 56) return null;
            ulong id = DirectoryId(root);
            if (id == 0) return null;
            return new(root[..2],BitConverter.ToUInt64(data),BitConverter.ToInt64(data,8),BitConverter.ToInt64(data,16),id,[id]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    public static bool Unchanged(Snapshot current,Snapshot prior,CancellationToken token)
    {
        if (!current.Covers(prior) || !prior.Directories.Contains(current.RootId)) return false;
        if (prior.Next == current.Next) return true;
        using var volume = Volume(current.Volume);
        if (volume.IsInvalid) return false;
        byte[] request = new byte[40], response = new byte[65536];
        BitConverter.TryWriteBytes(request.AsSpan(8),uint.MaxValue);
        BitConverter.TryWriteBytes(request.AsSpan(32),current.Id);
        long cursor = prior.Next;
        for (int block = 0; block < 64 && cursor < current.Next; block++)
        {
            token.ThrowIfCancellationRequested();
            BitConverter.TryWriteBytes(request.AsSpan(),cursor);
            if (!DeviceIoControl(volume,0x900bb,request,request.Length,response,response.Length,out int count,0) || count < 8) return false;
            long next = BitConverter.ToInt64(response);
            if (next <= cursor || !Unrelated(response.AsSpan(8,count-8),prior.Directories)) return false;
            cursor = next;
        }
        return cursor >= current.Next;
    }
    public static bool Unrelated(ReadOnlySpan<byte> records,HashSet<ulong> directories)
    {
        while (!records.IsEmpty)
        {
            if (records.Length < 60 || BitConverter.ToUInt16(records[4..]) != 2) return false;
            int size = BitConverter.ToInt32(records);
            if (size < 60 || size > records.Length || directories.Contains(BitConverter.ToUInt64(records[8..])) ||
                directories.Contains(BitConverter.ToUInt64(records[16..]))) return false;
            records = records[size..];
        }
        return true;
    }
}
