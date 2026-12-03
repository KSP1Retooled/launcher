using System.Runtime.InteropServices;

namespace KSP.Retooled.Patch.Utils;

internal static class FileClone
{
    public static void LinkOrCopy(string source, string destination)
    {
        if (TryHardLink(source, destination))
        {
            return;
        }

        File.Copy(source, destination);
    }

    public static bool TryHardLink(string source, string destination)
    {
        try
        {
            File.CreateHardLink(Path.GetFullPath(destination), Path.GetFullPath(source));
            return true;
        }
        catch (EntryPointNotFoundException) { }
        catch (DllNotFoundException) { }

        return false;
    }
}
