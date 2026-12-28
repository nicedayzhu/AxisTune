using System;
using System.IO;
using System.Reflection;

namespace AxisTune.Core
{
    // Official binaries are ordinary embedded resources. The C++/CLI wrapper must
    // be loaded from a file. Never unpack anything next to the player's EXE.
    internal static class Components
    {
        const string Prefix = "AxisTune.Bundle.";
        const string VersionFolder = "RawAccel-1.7.1";
        static string libraries;

        public static string LibraryRoot => libraries ?? AppDomain.CurrentDomain.BaseDirectory;

        static string Folder(string home, params string[] names)
        {
            if (string.IsNullOrWhiteSpace(home) || !Path.IsPathRooted(home))
                throw new InvalidDataException("无法定位本地组件目录。");
            string folder = Path.GetFullPath(home);
            if ((Directory.CreateDirectory(folder).Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("请使用普通的本地数据目录。");
            foreach (var part in names)
            {
                folder = Path.Combine(folder, part);
                if ((Directory.CreateDirectory(folder).Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("组件目录必须是普通的本地文件夹。");
            }
            return folder;
        }

        internal static byte[] Read(string name)
        {
            using var resource = typeof(Components).Assembly.GetManifestResourceStream(Prefix + name);
            if (resource == null || resource.Length <= 0 || resource.Length > 4194304)
                throw new InvalidDataException("内置组件缺失或损坏，请重新下载 AxisTune。");
            using var data = new MemoryStream((int)resource.Length);
            resource.CopyTo(data);
            return data.ToArray();
        }

        static void Materialize(string directory, string name, string digest)
        {
            string file = Path.Combine(directory, name);
            try
            {
                var flags = File.GetAttributes(file);
                if ((flags & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException("组件路径异常，已停止加载。" + name);
                if (new FileInfo(file).Length <= 4194304 && Assets.Hash(File.ReadAllBytes(file)) == digest)
                    return;
            }
            catch (FileNotFoundException) { }

            byte[] data = Read(name);
            if (Assets.Hash(data) != digest)
                throw new InvalidDataException("内置组件校验失败，请重新下载 AxisTune。" + name);
            try { Disk.Atomic(file, data); }
            catch (IOException)
            {
                // Another instance (normal / preview) can finish the same first launch.
                // Accept only the exact verified file in that case.
                Assets.Verify(directory, name, digest);
            }
        }

        internal static string PrepareLibraries(string home)
        {
            var dir = Folder(home, "Components", VersionFolder, "Runtime");
            Materialize(dir, "Newtonsoft.Json.dll", Assets.JsonHash);
            Materialize(dir, "wrapper.dll", Assets.WrapperHash);
            Assets.Libraries(dir);
            foreach (var file in Directory.EnumerateFiles(dir, "*.dll"))
            {
                var name = Path.GetFileName(file);
                if (!name.Equals("Newtonsoft.Json.dll", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("wrapper.dll", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("运行库目录包含未知的 DLL，请检查本地组件缓存。");
            }
            return dir;
        }

        // Only used after confirmation. Startup and preview never unpack setup files.
        internal static string PrepareDriver(string home)
        {
            var dir = Folder(home, "Components", VersionFolder, "Driver");
            var sub = Folder(dir, "driver");
            Materialize(dir, "installer.exe", Assets.InstallerHash);
            Materialize(dir, "uninstaller.exe", Assets.UninstallerHash);
            Materialize(sub, "rawaccel.sys", Assets.SysHash);
            Assets.InstallerFiles(dir);
            return dir;
        }

        public static void Initialize(string home)
        {
            if (libraries != null)
                return;

            // The CLR checks the application directory before raising AssemblyResolve.
            // Check any legacy, side-by-side copies before the first upstream call.
            string local = AppDomain.CurrentDomain.BaseDirectory;
            if (File.Exists(Path.Combine(local, "wrapper.dll")))
                Assets.Verify(local, "wrapper.dll", Assets.WrapperHash);
            if (File.Exists(Path.Combine(local, "Newtonsoft.Json.dll")))
                Assets.Verify(local, "Newtonsoft.Json.dll", Assets.JsonHash);

            libraries = PrepareLibraries(home);
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            var requested = new AssemblyName(args.Name);
            string file = requested.Name switch
            {
                "wrapper" => "wrapper.dll",
                "Newtonsoft.Json" => "Newtonsoft.Json.dll",
                _ => null
            };
            if (file == null)
                return null;
            Assets.Libraries(libraries);
            var path = Path.Combine(libraries, file);
            var actual = AssemblyName.GetAssemblyName(path);
            if (!string.Equals(requested.FullName, actual.FullName, StringComparison.OrdinalIgnoreCase))
                return null;
            return Assembly.LoadFrom(path);
        }
    }
}
