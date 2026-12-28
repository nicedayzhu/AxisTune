using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AxisTune.Core
{
    internal enum DriverState
    {
        Ready, Missing, Restart, Incompatible, MissingRuntime, Unavailable, BrokenFiles, Removing, Incomplete
    }

    internal sealed class Target
    {
        public string Id = "", Name = "", ProfileName = "";
        public IntPtr[] Handles = Array.Empty<IntPtr>();
        public bool Disabled, Distorted, Accelerated, Shared;
        public double Angle;
        public Tuning Tune;
        public string Label => string.IsNullOrWhiteSpace(Name) ? (string.IsNullOrWhiteSpace(Id) ? "自动识别鼠标" : Id) : Name;
        public override string ToString() => Label;
    }

    internal sealed class Snapshot
    {
        public const string RemovalAdvice = "请保存工作，然后重新启动 Windows 完成卸载。无需再次卸载。";
        public const string IncompleteAdvice = "无法确认驱动文件、鼠标过滤项或服务的状态。请先重启并刷新，暂不安装或写入。";
        public DriverState State = DriverState.Unavailable;
        public string Version = "", Error = "", Fingerprint = "";
        public bool OfflineMeasurement => State == DriverState.Missing || (State == DriverState.MissingRuntime && VerifiedNoDriver);
        public bool VerifiedNoDriver;
        public List<Target> Targets = new List<Target>();
        public bool Ready => State == DriverState.Ready;
        public Target Find(string id) => Targets.FirstOrDefault(x => x.Id == id);
        public Target Match(IntPtr h) => Targets.FirstOrDefault(t => Array.IndexOf(t.Handles, h) >= 0);
        public string Status => State switch
        {
            DriverState.Ready => "驱动已连接",
            DriverState.Missing => "未安装驱动",
            DriverState.Restart => "驱动未就绪",
            DriverState.Removing => "卸载待重启",
            DriverState.Incomplete => "驱动状态异常",
            DriverState.Incompatible => "驱动版本不符",
            DriverState.MissingRuntime => "缺少运行库",
            DriverState.BrokenFiles => "组件校验失败",
            _ => "驱动不可用"
        };
        public string Advice => State switch
        {
            DriverState.Ready => "已连接 Raw Accel。只在你确认应用时写入设置。",
            DriverState.Missing => "可以先测量和保存方案。应用到鼠标前，请安装驱动并重启电脑。",
            DriverState.Restart => "检测到了驱动文件，但没有连上驱动。安装或卸载后请先重启电脑。若仍不可用，请检查 Windows 设备状态。",
            DriverState.Removing => RemovalAdvice,
            DriverState.Incomplete => IncompleteAdvice,
            DriverState.Incompatible => "本版适配 Raw Accel v1.7.1 发行包中的 1.7.0 驱动接口。请勿覆盖安装其他版本。",
            DriverState.MissingRuntime => "请完整解压程序并安装微软 Visual C++ v14 x64 运行库，然后重新启动 AxisTune。",
            DriverState.BrokenFiles => "组件缺失或与发行版不一致。请重新获取完整的 AxisTune 压缩包，解压后运行。",
            _ => "暂时无法读取配置。请先关闭其他正在修改鼠标的程序，再刷新状态。"
        };
    }

    internal interface IBackend
    {
        Snapshot Inspect();
        Receipt Apply(string id, string expected, double angle);
        Receipt Undo(Receipt last, string expected);
        bool CanRestoreAtLogin(string id, string expected);
    }

    // An explicitly read-only launch uses a separate preference folder and no write adapter.
    internal sealed class PreviewBackend : IBackend
    {
        readonly IBackend source;
        public PreviewBackend(IBackend input) => source = input;
        public Snapshot Inspect() => source.Inspect();
        public bool CanRestoreAtLogin(string id, string fingerprint) => false;
        public Receipt Apply(string id, string fingerprint, double value) => throw new NotSupportedException("只读体验模式无法写入。");
        public Receipt Undo(Receipt receipt, string fingerprint) => throw new NotSupportedException("只读体验模式无法写入。");
    }

    [DataContract]
    internal sealed class Preset
    {
        [DataMember]
        public string Name
        {
            get; set;
        }
        [DataMember]
        public double Angle
        {
            get; set;
        }
    }

    [DataContract]
    internal sealed class Preferences
    {
        [DataMember] public List<Preset> Presets = new List<Preset>();
        [DataMember] public string LastDevice = "";
        [DataMember] public string RestoreId = "";
        [DataMember] public double RestoreAngle = 0;
        [DataMember] public bool RestoreEnabled;
        [DataMember] public bool Dark = false;
        [DataMember] public bool QuickMeasure;
        public static Preferences Load(string root)
        {
            var v = Disk.Read<Preferences>(Path.Combine(root, "preferences.json")) ?? new Preferences();
            v.Presets = (v.Presets ?? new List<Preset>()).Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name) &&
                p.Name.Length <= 28 && Angles.Valid(p.Angle)).Take(24).ToList();
            if (string.IsNullOrWhiteSpace(v.RestoreId) || !Angles.Valid(v.RestoreAngle))
                v.RestoreEnabled = false;
            return v;
        }
        public void Save(string root) => Disk.Store(Path.Combine(root, "preferences.json"), this);
    }

    [DataContract]
    internal sealed class Receipt
    {
        [DataMember] public string DeviceId, Name, Before, After, AddedProfile, OriginalBinding, Created;
        [DataMember] public double OldAngle, NewAngle;
        [DataMember] public bool NewDevice;
        [DataMember(EmitDefaultValue = false)] public Tuning OldTuning;
        [DataMember(EmitDefaultValue = false)] public Receipt Previous;
        public bool IsValid => !string.IsNullOrEmpty(DeviceId) && !string.IsNullOrEmpty(Before) &&
            !string.IsNullOrEmpty(After) && Before.Length == 64 && After.Length == 64 &&
            !double.IsNaN(OldAngle) && !double.IsInfinity(OldAngle) && Angles.Valid(NewAngle);
    }

    internal static class Disk
    {
        public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxisTune");
        public static T Read<T>(string file) where T : class
        {
            try
            {
                using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (s.Length == 0 || s.Length > 2 * 1024 * 1024)
                    return null;
                return new DataContractJsonSerializer(typeof(T)).ReadObject(s) as T;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is SerializationException ||
                                       e is FormatException || e is ArgumentException || e is System.Xml.XmlException)
            {
                return null;
            }
        }
        public static void Store<T>(string file, T item)
        {
            using var s = new MemoryStream();
            new DataContractJsonSerializer(typeof(T)).WriteObject(s, item);
            Atomic(file, s.ToArray());
        }
        public static void Atomic(string path, byte[] bytes)
        {
            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string tmp = Path.Combine(folder, Path.GetRandomFileName());
            bool created = false;
            try
            {
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(tmp, path, null);
                else
                    File.Move(tmp, path);
            }
            finally { if (created && File.Exists(tmp)) File.Delete(tmp); }
        }
    }

    internal sealed class Journal
    {
        readonly string root;
        public Journal(string root) => this.root = root;
        public Receipt Last
        {
            get
            {
                var r = Disk.Read<Receipt>(Path.Combine(root, "undo.json"));
                return r != null && r.IsValid ? r : null;
            }
        }
        public const int HistoryLimit = 12;
        public Receipt Recover(string current)
        {
            if (string.IsNullOrEmpty(current))
                return null;
            var pending = Disk.Read<Receipt>(Path.Combine(root, "pending.json"));
            if (pending != null && pending.IsValid && pending.After == current)
                return pending;
            var old = Last;
            return old?.After == current ? old : null;
        }

        public void BeforeWrite(Receipt change, string original)
        {
            // Only chain consecutive changes made against exactly the same live configuration.
            change.Previous = Recover(change.Before);
            var cursor = change;
            for (int i = 1; i < HistoryLimit && cursor.Previous != null; i++)
                cursor = cursor.Previous;
            cursor.Previous = null;
            Stage(change, original);
        }
        public void BeforeUndo(Receipt last, string original) => Stage(last.Previous, original);

        void Stage(Receipt next, string original)
        {
            string name = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Disk.Atomic(Path.Combine(root, "Backups", name + ".json"), Encoding.UTF8.GetBytes(original));
            Disk.Store(Path.Combine(root, "pending.json"), next ?? new Receipt());
        }
        public void Commit(Receipt next)
        {
            Disk.Store(Path.Combine(root, "undo.json"), next ?? new Receipt());
            Disk.Store(Path.Combine(root, "pending.json"), new Receipt());
        }
    }
}
