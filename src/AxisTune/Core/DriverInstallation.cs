using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security;
using System.ServiceProcess;

namespace AxisTune.Core
{
    internal enum Installation
    {
        Missing, Installed, Removing, Different, Incomplete
    }

    // The official uninstaller detaches the mouse filter and queues rawaccel.sys.tmp
    // for deletion at reboot. The interface can still respond until then, and the
    // demand-start service registration can remain after the reboot.
    internal static class DriverInstallation
    {
        const string MouseKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e96f-e325-11ce-bfc1-08002be10318}";
        const string ServiceKey = @"SYSTEM\CurrentControlSet\Services\rawaccel";
        static readonly string Binary = Path.Combine(Environment.SystemDirectory, "drivers", "rawaccel.sys");

        internal enum Image { Absent, Ours, Other }
        internal enum Service { Absent, Standard, Other }

        internal static Image Identify(string path)
        {
            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 ||
                    new FileInfo(path).Length > 4194304)
                    return Image.Other;
                return Assets.Hash(File.ReadAllBytes(path)) == Assets.SysHash ? Image.Ours : Image.Other;
            }
            catch (FileNotFoundException) { return Image.Absent; }
        }

        internal static Service Registration(string imagePath, object type, object start)
        {
            if (!Equals(type, 1) || !Equals(start, 3))
                return Service.Other;
            string path = (imagePath ?? "").Trim().Trim('"');
            return new[] { Binary, @"\??\" + Binary, @"\SystemRoot\System32\drivers\rawaccel.sys",
                @"%SystemRoot%\System32\drivers\rawaccel.sys", @"System32\drivers\rawaccel.sys" }
                .Contains(path, StringComparer.OrdinalIgnoreCase) ? Service.Standard : Service.Other;
        }

        internal static Installation Classify(Image file, Image temp, bool attached, Service service, bool stopped)
        {
            if (file == Image.Other || service == Service.Other)
                return Installation.Different;
            if (file == Image.Ours)
                return service == Service.Standard && attached ? Installation.Installed : Installation.Incomplete;
            if (attached)
                return Installation.Incomplete;
            if (temp == Image.Ours)
                return Installation.Removing;
            if (temp != Image.Absent || (service == Service.Standard && !stopped))
                return Installation.Incomplete;
            return Installation.Missing;
        }

        public static Installation Read()
        {
            try
            {
                var file = Identify(Binary);
                var temp = file == Image.Absent ? Identify(Binary + ".tmp") : Image.Absent;
                using var mouse = Registry.LocalMachine.OpenSubKey(MouseKey);
                if (!(mouse?.GetValue("UpperFilters") is string[] filters))
                    return Installation.Incomplete;
                bool attached = filters.Contains("rawaccel", StringComparer.OrdinalIgnoreCase);
                using var key = Registry.LocalMachine.OpenSubKey(ServiceKey);
                var service = key == null ? Service.Absent :
                    Registration(key.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string,
                        key.GetValue("Type"), key.GetValue("Start"));
                bool stopped = false;
                if (service == Service.Standard && !attached && file == Image.Absent && temp == Image.Absent)
                {
                    using var controller = new ServiceController("rawaccel");
                    stopped = controller.Status == ServiceControllerStatus.Stopped;
                }
                return Classify(file, temp, attached, service, stopped);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is SecurityException ||
                                       e is InvalidOperationException || e is Win32Exception)
            {
                // Never interpret denied reads or a transient SCM error as permission to install.
                return Installation.Incomplete;
            }
        }

        public static void Require(Installation installation, bool uninstall)
        {
            if (installation == (uninstall ? Installation.Installed : Installation.Missing))
                return;
            throw new InvalidOperationException(installation switch
            {
                Installation.Removing => Snapshot.RemovalAdvice,
                Installation.Different => "安装的驱动与本包不匹配。请使用对应版本的原卸载工具。",
                Installation.Incomplete => Snapshot.IncompleteAdvice,
                Installation.Missing => "未检测到驱动，无需再次卸载。请刷新驱动状态。",
                _ => "已检测到驱动。请先刷新状态或重启，避免重复安装。"
            });
        }
    }
}
