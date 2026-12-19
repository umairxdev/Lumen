using System.IO;

namespace Lumen.Windows;

public static class ClipFiles
{
    public static string Availability(IEnumerable<string> paths,CancellationToken stop)
    {
        int count=0,missing=0,unknown=0;
        foreach(var path in paths)
        {
            stop.ThrowIfCancellationRequested();
            if(++count>64)return missing>0?$"{missing} unavailable in first 64":"Large group · not fully checked";
            try
            {
                if(!Apps.Local(path)){unknown++;continue;}
                string full=Path.GetFullPath(path);
                string current=full[..3];
                foreach(var name in full[3..].Split('\\',StringSplitOptions.RemoveEmptyEntries))
                {
                    stop.ThrowIfCancellationRequested();
                    current=Path.Combine(current,name);
                    if((File.GetAttributes(current)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)
                    {unknown++;break;}
                }
            }
            catch(Exception e) when(e is FileNotFoundException or DirectoryNotFoundException){missing++;}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){unknown++;}
        }
        if(count==1)return missing!=0?"File unavailable":unknown!=0?"Not checked":"Available";
        return missing>0?$"{missing} unavailable":unknown>0?$"{unknown} not checked":"All available";
    }
}
