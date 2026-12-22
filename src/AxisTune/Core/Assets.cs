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
        const string SysHash = "8A62C4DEEF2774B43A7363B352EDA79897533A1080C9C26FFEFF0559E43358D7";
        public static string Base => AppDomain.CurrentDomain.BaseDirectory;
        public static string DriverRoot => Path.Combine(Base, "Driver");
        public static bool DriverPresent
        {
            get
            {
                if (File.Exists(Path.Combine(Environment.SystemDirectory, "drivers", "rawaccel.sys")))
                    return true;
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\rawaccel");
                return key != null;
            }
        }

        public static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }
        static void Verify(string root, string file, string digest)
        {
            string path = Path.Combine(root, file);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 4194304 || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                Hash(File.ReadAllBytes(path)) != digest)
                throw new InvalidDataException("组件校验失败，请重新解压完整的发行包。\n" + file);
        }
        public static void Libraries(string root)
        {
            Verify(root, "wrapper.dll", "E17D540FB0BB5E47BA7C8E01AFF39F1570BFB7EF673A1DDC0BCCD2A26F9EFB78");
            Verify(root, "Newtonsoft.Json.dll", "B624949DF8B0E3A6153FDFB730A7C6F4990B6592EE0D922E1788433D276610F3");
        }

        public static void InstallerFiles(string directory)
        {
            Verify(directory, "installer.exe", "B3B4948DE9470A5727390ED016507B59D2C628463E42AAF1B75E906EE04F58A9");
            Verify(directory, "uninstaller.exe", "62090DA1ECD73AA18C2119650A4384D80691FCBABB90716CF5F731ED084A51CA");
            Verify(directory, @"driver\rawaccel.sys", SysHash);
            foreach (string dir in new[] { directory, Path.Combine(directory, "driver") })
            {
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0 ||
                   Directory.EnumerateFiles(dir).Any(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("请把发行包解压到新的本地文件夹，再运行驱动安装程序。");
            }
        }

        public static Process RequestSetup(bool uninstall)
        {
            InstallerFiles(DriverRoot);
            if (uninstall)
            {
                var file = new FileInfo(Path.Combine(Environment.SystemDirectory, "drivers", "rawaccel.sys"));
                if (!file.Exists || file.Length > 4194304 || Hash(File.ReadAllBytes(file.FullName)) != SysHash)
                    throw new InvalidOperationException("系统驱动文件与本包不一致或已移除。请重启确认，其他版本请使用原有卸载工具。");
            }
            else if (DriverPresent)
                throw new InvalidOperationException("已检测到驱动。请先刷新状态或重启，避免重复安装。");
            var setup = Path.Combine(DriverRoot, uninstall ? "uninstaller.exe" : "installer.exe");
            return Process.Start(new ProcessStartInfo
            {
                FileName = setup,
                WorkingDirectory = DriverRoot,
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
