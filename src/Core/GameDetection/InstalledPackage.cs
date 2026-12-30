using System.Runtime.InteropServices;

namespace Trainer.Core.GameDetection;

/// <summary>A Microsoft Store package installed in Windows, whether or not it is running.</summary>
public sealed partial record InstalledPackage(string Folder, Version Version)
{
    private const int Success = 0, InsufficientBuffer = 122;

    public static InstalledPackage? Find(string packageFamilyName)
    {
        uint count = 0, length = 0;
        if (GetPackagesByPackageFamily(packageFamilyName, ref count, null, ref length, IntPtr.Zero) != InsufficientBuffer || count == 0) return null;
        var names = new nint[count];
        var buffer = Marshal.AllocHGlobal((int)length * sizeof(char)); // the names point into it
        string fullName;
        try
        {
            if (GetPackagesByPackageFamily(packageFamilyName, ref count, names, ref length, buffer) != Success || count == 0) return null;
            fullName = Marshal.PtrToStringUni(names[0])!;
        }
        finally { Marshal.FreeHGlobal(buffer); }

        uint size = 0;
        if (GetPackagePathByFullName(fullName, ref size, null) != InsufficientBuffer) return null;
        var path = new char[size];
        // Full name: Name_Version_Architecture_Resource_Publisher.
        return GetPackagePathByFullName(fullName, ref size, path) == Success && Version.TryParse(fullName.Split('_')[1], out var version)
            ? new InstalledPackage(new string(path, 0, (int)size - 1), version) : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackagesByPackageFamily(string family, ref uint count, [Out] nint[]? fullNames, ref uint length, IntPtr buffer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackagePathByFullName(string fullName, ref uint length, [Out] char[]? path);
}
