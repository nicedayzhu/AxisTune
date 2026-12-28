using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace AxisTune.Core
{
    internal static class Assets
    {
        public const string Site = "https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1";
        public const string RuntimeUrl = "https://aka.ms/vs/17/release/vc_redist.x64.exe";
        internal const string WrapperHash = "E17D540FB0BB5E47BA7C8E01AFF39F1570BFB7EF673A1DDC0BCCD2A26F9EFB78";
        internal const string JsonHash = "B624949DF8B0E3A6153FDFB730A7C6F4990B6592EE0D922E1788433D276610F3";
        internal const string InstallerHash = "B3B4948DE9470A5727390ED016507B59D2C628463E42AAF1B75E906EE04F58A9";
        internal const string UninstallerHash = "62090DA1ECD73AA18C2119650A4384D80691FCBABB90716CF5F731ED084A51CA";
        internal const string SysHash = "8A62C4DEEF2774B43A7363B352EDA79897533A1080C9C26FFEFF0559E43358D7";
        public static string Base => AppDomain.CurrentDomain.BaseDirectory;
        public static bool DriverPresent => DriverInstallation.Read() != Installation.Missing;

        public static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }
        internal static void Verify(string root, string file, string digest)
        {
            string path = Path.Combine(root, file);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 4194304 || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                Hash(File.ReadAllBytes(path)) != digest)
                throw new InvalidDataException("组件校验失败，请把最新版 AxisTune.exe 放在新的本地文件夹后重试。\n" + file);
        }
        public static void Libraries(string root)
        {
            Verify(root, "wrapper.dll", WrapperHash);
            Verify(root, "Newtonsoft.Json.dll", JsonHash);
        }

        public static void InstallerFiles(string directory)
        {
            Verify(directory, "installer.exe", InstallerHash);
            Verify(directory, "uninstaller.exe", UninstallerHash);
            Verify(directory, @"driver\rawaccel.sys", SysHash);
            // Only the verified installer pair, driver subdirectory and signed image
            // belong here. Do not elevate if a cache contains any extra entries.
            var sub = Path.Combine(directory, "driver");
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0 ||
                Directory.EnumerateFileSystemEntries(directory).Count() != 3 ||
                Directory.EnumerateFileSystemEntries(sub).Count() != 1)
                throw new InvalidDataException("驱动组件目录包含异常文件，请先检查本地组件缓存。");
        }

        public static Process RequestSetup(bool uninstall)
        {
            DriverInstallation.Require(DriverInstallation.Read(), uninstall);
            var driverRoot = Components.PrepareDriver(Disk.DefaultRoot);
            DriverInstallation.Require(DriverInstallation.Read(), uninstall);
            var setup = Path.Combine(driverRoot, uninstall ? "uninstaller.exe" : "installer.exe");
            return Process.Start(new ProcessStartInfo
            {
                FileName = setup,
                WorkingDirectory = driverRoot,
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Normal
            });
        }

        public static bool LoadProblem(Exception e)
        {
            var cause = e.GetBaseException();
            return cause is BadImageFormatException || cause is FileNotFoundException || cause is FileLoadException ||
                   cause is DllNotFoundException || cause is TypeLoadException || cause is EntryPointNotFoundException;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static IBackend Open(Journal journal) => new DriverBackend(new RawAccelTransport(), journal);
    }

    internal static class Login
    {
        const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Value = "AxisTune";
        static string Command => "\"" + Assembly.GetEntryAssembly().Location + "\" --restore";
        public static bool IsRegistered()
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return string.Equals(key?.GetValue(Value) as string, Command, StringComparison.OrdinalIgnoreCase);
        }

        // Called solely when the user opts in or out in the settings view.
        public static void Register(bool enable)
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            string existing = key?.GetValue(Value) as string;
            if (existing != null && !string.Equals(existing, Command, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("另一路径已注册登录恢复。请先在原目录的 AxisTune 中关闭此功能。");
            if (enable)
            {
                if (Command.Length > 259 || Command.StartsWith("\"\\\\", StringComparison.Ordinal))
                    throw new InvalidOperationException("请把程序移到较短的本地路径后再启用。");
                key.SetValue(Value, Command, RegistryValueKind.String);
            }
            else if (existing != null)
                key.DeleteValue(Value, false);
        }
    }
}
