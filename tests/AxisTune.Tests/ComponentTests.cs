using AxisTune.Core;
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace AxisTune.Tests
{
    internal static partial class Program
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void ComponentChecks()
        {
            Expect(Assets.Hash(Components.Read("AxisTune.txt")) == "BD3AA9B6F30B767C7102C98448B4CEF1D14C48584468CBAED39B327615DA68A3" &&
                Assets.Hash(Components.Read("RawAccel.txt")) == "5781F726C7CE4D8871B6F79824273E69585ED820C919A2E3D395B91EC47E8E90" &&
                Assets.Hash(Components.Read("Newtonsoft.Json.txt")) == "D7F83BBEA3264A8E23D7739E44D9DB1A4994B357274DF6F00876EB2E623827AD",
                "Executable includes the complete original licenses");
            Expect(!AxisTune.Program.PreviewRequested(Array.Empty<string>(), false) &&
                AxisTune.Program.PreviewRequested(Array.Empty<string>(), true), "Shift launches a read-only session");
            Expect(AxisTune.Program.PreviewRequested(new[] { "--preview" }, false) &&
                !AxisTune.Program.PreviewRequested(new[] { "--restore" }, true) &&
                !AxisTune.Program.PreviewRequested(new[] { "--unknown" }, true), "Explicit commands take priority over Shift");
            var launch = AxisTune.Program.PreviewStart();
            Expect(launch.FileName == System.Reflection.Assembly.GetEntryAssembly().Location &&
                launch.Arguments == "--preview" && !launch.UseShellExecute &&
                launch.WorkingDirectory == AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),
                "Preview opens the current executable without a command script");
            var folder = Components.LibraryRoot;
            Expect(Directory.GetFiles(folder).Length == 2 &&
                !Directory.Exists(Path.Combine(Directory.GetParent(folder).FullName, "Driver")),
                "Startup extracts only the two runtime libraries");
            Expect(Assets.Hash(Components.Read("wrapper.dll")) == Assets.WrapperHash &&
                Assets.Hash(Components.Read("Newtonsoft.Json.dll")) == Assets.JsonHash &&
                Assets.Hash(Components.Read("installer.exe")) == Assets.InstallerHash &&
                Assets.Hash(Components.Read("uninstaller.exe")) == Assets.UninstallerHash &&
                Assets.Hash(Components.Read("rawaccel.sys")) == Assets.SysHash,
                "All five embedded Raw Accel files have the pinned upstream digests");
            Reject(() => Components.Read("not-a-bundled-file"), "Unavailable resources fail closed");

            // Exercise real C++/CLI and managed binding, not just the resource names.
            foreach (var library in new[] { typeof(DriverConfig).Assembly, typeof(Newtonsoft.Json.JsonConvert).Assembly })
            {
                var name = library.GetName().Name + ".dll";
                var sibling = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
                var expected = File.Exists(sibling) ? sibling : Path.Combine(folder, name);
                Expect(string.Equals(expected, library.Location, StringComparison.OrdinalIgnoreCase),
                    "Verified assembly location for " + name);
            }
            var scratch = Path.Combine(root, "校验 缓存");
            var lib = Components.PrepareLibraries(scratch);
            var file = Path.Combine(lib, "wrapper.dll");
            File.SetLastWriteTimeUtc(file, new DateTime(2024, 3, 4, 0, 0, 0, DateTimeKind.Utc));
            var originalTime = File.GetLastWriteTimeUtc(file);
            Components.PrepareLibraries(scratch);
            Expect(File.GetLastWriteTimeUtc(file) == originalTime, "A repeated launch reuses intact components");
            File.WriteAllText(file, "corrupt");
            Components.PrepareLibraries(scratch);
            Expect(Assets.Hash(File.ReadAllBytes(file)) == Assets.WrapperHash, "A damaged runtime cache is repaired offline");
            File.WriteAllText(Path.Combine(lib, "unknown.dll"), "test");
            Reject(() => Components.PrepareLibraries(scratch), "Stop on unexpected libraries in the runtime directory");

            var simultaneous = Path.Combine(root, "concurrent");
            Parallel.For(0, 4, i => Components.PrepareLibraries(simultaneous));
            var shared = Components.PrepareLibraries(simultaneous);
            Expect(Directory.GetFiles(shared).Length == 2, "Concurrent startup leaves no partial files");
            var blocked = Path.Combine(root, "unavailable-cache");
            File.WriteAllText(blocked, "keep");
            Reject(() => Components.PrepareLibraries(blocked), "Unavailable cache fails without writing to the program folder");
            Expect(File.ReadAllText(blocked) == "keep", "Unrelated file preserved");
            var setup = Components.PrepareDriver(scratch);
            var sys = Path.Combine(setup, "driver", "rawaccel.sys");
            File.WriteAllText(sys, "corrupt");
            Components.PrepareDriver(scratch);
            Expect(Assets.Hash(File.ReadAllBytes(sys)) == Assets.SysHash,
                "Restore setup data from trusted resources without executing the installer");
            File.WriteAllText(Path.Combine(setup, "unexpected.dll"), "test");
            Reject(() => Components.PrepareDriver(scratch), "Unexpected setup dependency blocks launch");
        }
    }
}
