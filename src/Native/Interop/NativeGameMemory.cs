using System.Runtime.InteropServices;
using Trainer.Core.ProcessManagement;

namespace Trainer.Native.Interop;

/// <summary>Managed side of the C ABI declared in trainer_native.h.</summary>
public sealed partial class NativeGameMemory : GameMemory
{
    private const string Library = NativeLibraryFile.Name;
    private static readonly Lazy<bool> Loaded = new(() => { NativeLibraryFile.Load(); return true; });
    private const int AbiVersion = 1;

    private enum Status { Ok = 0, InvalidArgument = 1, AccessDenied = 2, NotSupported = 3, NotFound = 4, WrongType = 5, ReadFailed = 6, WriteFailed = 7 }

    private readonly SessionHandle _handle;

    private NativeGameMemory(SessionHandle handle, ImageIdentity image) => (_handle, Image) = (handle, image);

    public override ImageIdentity Image { get; }
    public override bool IsAlive => !_handle.IsClosed && trainer_is_alive(_handle) != 0;

    public static NativeGameMemory Open(int processId)
    {
        _ = Loaded.Value;
        if (trainer_abi_version() != AbiVersion) throw new NotSupportedException("The native component does not match this trainer");
        var status = trainer_open((uint)processId, out var handle);
        switch (status)
        {
            case Status.Ok: break;
            case Status.AccessDenied: handle.Dispose(); throw new UnauthorizedAccessException("Windows denied access to the game process");
            default: handle.Dispose(); throw new NotSupportedException($"Native open: {status}");
        }
        trainer_image_identity(handle, out var stamp, out var size);
        return new NativeGameMemory(handle, new ImageIdentity(stamp, size));
    }

    public override bool TryRead(string path, out double value) => trainer_read(_handle, path, out value) == Status.Ok;
    public override bool TryWrite(string path, double value) => trainer_write(_handle, path, value) == Status.Ok;
    public override void Dispose() => _handle.Dispose();

    private sealed class SessionHandle() : SafeHandle(IntPtr.Zero, true)
    {
        public override bool IsInvalid => handle == IntPtr.Zero;
        protected override bool ReleaseHandle() { trainer_close(handle); return true; }
    }

    [DllImport(Library)] private static extern int trainer_abi_version();
    [DllImport(Library)] private static extern Status trainer_open(uint pid, out SessionHandle session);
    [DllImport(Library)] private static extern void trainer_close(nint session);
    [DllImport(Library)] private static extern int trainer_is_alive(SessionHandle session);
    [DllImport(Library)] private static extern Status trainer_image_identity(SessionHandle session, out uint timeDateStamp, out uint sizeOfImage);
    [DllImport(Library)] private static extern Status trainer_read(SessionHandle session, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, out double value);
    [DllImport(Library)] private static extern Status trainer_write(SessionHandle session, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, double value);
}

public sealed class NativeGameMemoryFactory : IGameMemoryFactory
{
    public IGameMemory Open(int processId) => NativeGameMemory.Open(processId);
}
