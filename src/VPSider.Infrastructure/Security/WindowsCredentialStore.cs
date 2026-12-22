using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

using VPSider.Application.Security.Abstractions;

namespace VPSider.Infrastructure.Security;

[SupportedOSPlatform("windows")]
public sealed class WindowsCredentialStore : ICredentialStore
{
    private const uint CredentialTypeGeneric = 1;
    private const uint CredentialPersistLocalMachine = 2;

    private const int ErrorNotFound = 1168;
    private const int MaximumCredentialBlobSize = 2560;

    public WindowsCredentialStore()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "Windows Credential Manager is only available on Windows.");
        }
    }

    public char[]? Get(string key)
    {
        ValidateKey(key);

        if (!CredRead(
            key,
            CredentialTypeGeneric,
            0,
            out var credentialPointer))
        {
            var error = Marshal.GetLastWin32Error();

            if (error == ErrorNotFound)
                return null;

            throw new Win32Exception(error);
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(
                credentialPointer);

            var size = checked((int)credential.CredentialBlobSize);

            if (size > MaximumCredentialBlobSize)
            {
                throw new InvalidDataException(
                    "Credential blob exceeds the maximum allowed size.");
            }

            if (size % 2 != 0)
            {
                throw new InvalidDataException(
                    "Credential blob contains invalid UTF-16 data.");
            }

            if (size == 0)
                return [];

            if (credential.CredentialBlob == IntPtr.Zero)
            {
                throw new InvalidDataException(
                    "Credential blob is missing.");
            }

            var bytes = new byte[size];

            try
            {
                Marshal.Copy(
                    credential.CredentialBlob,
                    bytes,
                    0,
                    size);

                return Encoding.Unicode.GetChars(bytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        finally
        {
            CredFree(credentialPointer);
        }
    }

    public void Set(string key, ReadOnlySpan<char> secret)
    {
        ValidateKey(key);

        if (secret.IsEmpty)
            throw new ArgumentException(
                "Secret cannot be empty.",
                nameof(secret));

        var byteCount = Encoding.Unicode.GetByteCount(secret);

        if (byteCount > MaximumCredentialBlobSize)
        {
            throw new ArgumentException(
                "Secret exceeds the Windows Credential Manager limit.",
                nameof(secret));
        }

        var bytes = new byte[byteCount];

        IntPtr targetNamePointer = IntPtr.Zero;
        IntPtr userNamePointer = IntPtr.Zero;
        IntPtr blobPointer = IntPtr.Zero;

        try
        {
            Encoding.Unicode.GetBytes(secret, bytes);

            targetNamePointer = Marshal.StringToHGlobalUni(key);
            userNamePointer = Marshal.StringToHGlobalUni("VPSider");

            blobPointer = Marshal.AllocHGlobal(bytes.Length);

            Marshal.Copy(
                bytes,
                0,
                blobPointer,
                bytes.Length);

            var credential = new NativeCredential
            {
                Type = CredentialTypeGeneric,
                TargetName = targetNamePointer,
                CredentialBlobSize = (uint)bytes.Length,
                CredentialBlob = blobPointer,
                Persist = CredentialPersistLocalMachine,
                UserName = userNamePointer
            };

            if (!CredWrite(ref credential, 0))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error());
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);

            ZeroAndFree(blobPointer, byteCount);

            if (targetNamePointer != IntPtr.Zero)
                Marshal.FreeHGlobal(targetNamePointer);

            if (userNamePointer != IntPtr.Zero)
                Marshal.FreeHGlobal(userNamePointer);
        }
    }

    public bool Delete(string key)
    {
        ValidateKey(key);

        if (CredDelete(key, CredentialTypeGeneric, 0))
            return true;

        var error = Marshal.GetLastWin32Error();

        if (error == ErrorNotFound)
            return false;

        throw new Win32Exception(error);
    }

    private static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException(
                "Credential key is required.",
                nameof(key));

        if (key.Any(char.IsControl))
            throw new ArgumentException(
                "Credential key contains invalid characters.",
                nameof(key));
    }

    private static void ZeroAndFree(IntPtr pointer, int size)
    {
        if (pointer == IntPtr.Zero)
            return;

        for (var i = 0; i < size; i++)
            Marshal.WriteByte(pointer, i, 0);

        Marshal.FreeHGlobal(pointer);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;

        public IntPtr TargetName;
        public IntPtr Comment;

        public FILETIME LastWritten;

        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;

        public uint Persist;
        public uint AttributeCount;

        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    [DllImport(
        "Advapi32.dll",
        EntryPoint = "CredReadW",
        CharSet = CharSet.Unicode,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredRead(
        string targetName,
        uint type,
        uint flags,
        out IntPtr credential);

    [DllImport(
        "Advapi32.dll",
        EntryPoint = "CredWriteW",
        CharSet = CharSet.Unicode,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWrite(
        ref NativeCredential credential,
        uint flags);

    [DllImport(
        "Advapi32.dll",
        EntryPoint = "CredDeleteW",
        CharSet = CharSet.Unicode,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredDelete(
        string targetName,
        uint type,
        uint flags);

    [DllImport(
        "Advapi32.dll",
        EntryPoint = "CredFree")]
    private static extern void CredFree(
        IntPtr buffer);
}