using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AxisTune.Core
{
    // Driver API boundary. Only the production adapter writes to a system device.
    internal interface ITransport
    {
        Installation InstallationState { get; }
        Version Check();
        List<Target> Enumerate();
        DriverConfig Read();
        void Write(DriverConfig data);
    }

    internal sealed class RawAccelTransport : ITransport
    {
        public Installation InstallationState => DriverInstallation.Read();
        public Version Check() => VersionHelper.ValidOrThrow();
        public List<Target> Enumerate() => MultiHandleDevice.GetList()
            .Where(d => !string.IsNullOrWhiteSpace(d.id) && d.id.Length < 200)
            .Select(d => new Target { Id = d.id, Name = (d.name ?? "").Trim(), Handles = d.handles.ToArray() }).ToList();
        public DriverConfig Read() => DriverConfig.GetActive();
        public void Write(DriverConfig data) => data.Activate();
    }

    internal static class RawConfig
    {
        public static string Digest(DriverConfig cfg)
        {
            // Upstream does not expose minimumSpeed in ToJSON. Include it in the stale-state check.
            string hidden = string.Join("|", cfg.profiles.Select(p => p.minimumSpeed.ToString("R", CultureInfo.InvariantCulture)));
            return Assets.Hash(Encoding.UTF8.GetBytes(cfg.ToJSON() + "\n" + hidden));
        }

        static void CheckName(string s, int size, string field)
        {
            if (s == null || s.Length >= size || s.IndexOf('\0') >= 0)
                throw new InvalidOperationException(field + " 不能安全写入。未修改驱动。");
        }
        public static void Validate(DriverConfig cfg)
        {
            if (cfg == null || cfg.profiles == null || cfg.accels == null || cfg.profiles.Count == 0 ||
               cfg.accels.Count != cfg.profiles.Count || cfg.devices == null ||
               cfg.profiles.Count > 256 || cfg.devices.Count > 512)
                throw new InvalidOperationException("驱动中的设备或配置列表异常。未修改驱动。");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in cfg.profiles)
            {
                CheckName(p.name, 256, "配置名称");
                if (p.name.Length == 0 || !names.Add(p.name) || double.IsInfinity(p.rotation) || double.IsNaN(p.rotation))
                    throw new InvalidOperationException("驱动配置名称重复、为空或角度无效。");
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in cfg.devices)
            {
                CheckName(d.id, 200, "设备标识");
                CheckName(d.profile, 256, "配置名称");
                CheckName(d.name, 256, "设备名称");
                if (!ids.Add(d.id) || d.id.Length == 0 || (d.profile.Length > 0 && !names.Contains(d.profile)))
                    throw new InvalidOperationException("存在重复设备或无效的配置引用。请先在原工具中检查。");
            }
        }
        static DeviceSettings Device(DriverConfig cfg, string id) => cfg.devices.FirstOrDefault(d => d.id == id);
        static int Index(DriverConfig cfg, DeviceSettings device) =>
            string.IsNullOrEmpty(device?.profile) ? 0 : cfg.profiles.FindIndex(p => p.name == device.profile);
        static bool Shared(DriverConfig cfg, int index) => index == 0 ||
            cfg.devices.Count(d => d.profile == cfg.profiles[index].name) > 1;

        public static void Describe(DriverConfig cfg, Target target)
        {
            var dev = Device(cfg, target.Id);
            var idx = Index(cfg, dev);
            var p = cfg.profiles[idx];
            var settings = dev?.config ?? cfg.defaultDeviceConfig;
            target.ProfileName = p.name;
            target.Angle = p.rotation;
            target.Shared = Shared(cfg, idx);
            target.Disabled = settings.disable;
            target.Tune = NativeTune.Read(p, settings);
            target.Accelerated = p.argsX.mode != AccelMode.noaccel ||
                (!p.inputSpeedArgs.combineMagnitudes && p.argsY.mode != AccelMode.noaccel);
            target.Distorted = p.snap != 0 || p.yxOutputDPIRatio != 1 || p.udOutputDPIRatio != 1 || p.lrOutputDPIRatio != 1 ||
                (!p.inputSpeedArgs.combineMagnitudes && p.inputSpeedArgs.outputSmoothHalflife > 0) ||
                (target.Accelerated && (!p.inputSpeedArgs.combineMagnitudes || p.rangeXY.x != p.rangeXY.y));
        }
        static string ProfileName(DriverConfig cfg, string id)
        {
            string name = "AxisTune-" + Assets.Hash(Encoding.UTF8.GetBytes(id)).Substring(0, 10);
            string unique = name;
            int i = 1;
            while (cfg.profiles.Any(p => p.name == unique))
                unique = name + "-" + (++i);
            return unique;
        }

        public static Receipt Rotate(DriverConfig cfg, Target target, double angle, Tuning tune = null)
        {
            Validate(cfg);
            if (!Angles.Valid(angle))
                throw new ArgumentOutOfRangeException(nameof(angle));
            CheckName(target.Id, 200, "设备标识");
            if (string.IsNullOrWhiteSpace(target.Id))
                throw new InvalidOperationException("请先选择一只已连接的鼠标。");
            Describe(cfg, target);
            if (target.Disabled && tune == null)
                throw new InvalidOperationException("此设备已暂停处理，请在「高级调校」的「设备」中启用。");
            if (!Angles.Valid(target.Angle))
                throw new InvalidOperationException("现有角度超出 ±45°，请先在原工具中恢复后再校准。");
            if (tune == null)
            {
                angle = Angles.Round(angle);
                if (Math.Abs(target.Angle - angle) < 1e-8)
                    throw new InvalidOperationException("这个角度已经生效。");
            }
            else
            {
                // A tuning edit leaves rotation at full precision. Validate both ends for undo.
                target.Tune.Check();
                NativeTune.Verify(tune);
                angle = target.Angle;
            }
            var dev = Device(cfg, target.Id);
            int index = Index(cfg, dev);
            var change = new Receipt
            {
                DeviceId = target.Id,
                Name = target.Label,
                OldAngle = target.Angle,
                OldTuning = tune == null ? null : target.Tune.Copy(),
                NewAngle = angle,
                Before = Digest(cfg),
                NewDevice = dev == null,
                OriginalBinding = dev?.profile ?? "",
                AddedProfile = "",
                Created = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            };
            // ManagedAccel.Settings returns an independent copy of the native profile.
            // Never mutate a profile inherited by another device.
            var copy = cfg.accels[index].Settings;
            copy.rotation = angle;
            if (tune != null)
            {
                NativeTune.SetProfile(copy, tune);
                var proposed = new DeviceSettings { config = dev?.config ?? cfg.defaultDeviceConfig };
                NativeTune.SetDevice(proposed, tune);
                if (NativeTune.Read(copy, proposed.config).Stamp() == target.Tune.Stamp())
                    throw new InvalidOperationException("这组调校参数已经生效。");
            }
            if (Shared(cfg, index))
            {
                if (dev == null)
                {
                    CheckName(target.Label, 256, "设备名称");
                    dev = new DeviceSettings { id = target.Id, name = target.Label, config = cfg.defaultDeviceConfig };
                    cfg.devices.Add(dev);
                }
                dev.profile = copy.name = change.AddedProfile = ProfileName(cfg, target.Id);
                cfg.profiles.Add(copy);
                cfg.accels.Add(new ManagedAccel(copy));
            }
            else
            {
                cfg.SetProfileAt(index, copy);
            }
            if (tune != null)
                NativeTune.SetDevice(dev, tune);
            Validate(cfg);
            var error = cfg.Errors();
            if (!string.IsNullOrEmpty(error))
                throw new InvalidOperationException("官方接口拒绝了这份配置。\n" + error);
            change.After = Digest(cfg);
            return change;
        }

        public static void Reverse(DriverConfig cfg, Receipt r)
        {
            Validate(cfg);
            if (r == null || !r.IsValid || Digest(cfg) != r.After)
                throw Stale();
            var d = Device(cfg, r.DeviceId);
            if (d == null)
                throw Stale();
            int index = Index(cfg, d);
            if (index < 1 || Shared(cfg, index) || cfg.profiles[index].rotation != r.NewAngle)
                throw Stale();
            r.OldTuning?.Check();
            if (!string.IsNullOrEmpty(r.AddedProfile))
            {
                if (d.profile != r.AddedProfile)
                    throw Stale();
                if (r.NewDevice)
                    cfg.devices.Remove(d);
                else
                    d.profile = r.OriginalBinding;
                var old = cfg.accels[index];
                cfg.profiles.RemoveAt(index);
                cfg.accels.RemoveAt(index);
                old.Dispose();
            }
            else
            {
                if (!Angles.Valid(r.OldAngle))
                    throw Stale();
                var copy = cfg.accels[index].Settings;
                copy.rotation = r.OldAngle;
                if (r.OldTuning != null)
                    NativeTune.SetProfile(copy, r.OldTuning);
                cfg.SetProfileAt(index, copy);
            }
            if (!r.NewDevice && r.OldTuning != null)
                NativeTune.SetDevice(d, r.OldTuning);
            Validate(cfg);
            if (Digest(cfg) != r.Before || !string.IsNullOrEmpty(cfg.Errors()))
                throw Stale();
        }
        public static InvalidOperationException Stale() =>
            new InvalidOperationException("驱动设置已发生变化。请刷新并重新确认，避免覆盖其他程序的修改。");
    }

    internal sealed class DriverBackend : IBackend, ITuningBackend
    {
        readonly ITransport io;
        readonly Journal journal;
        public DriverBackend(ITransport transport, Journal history)
        {
            io = transport;
            journal = history;
        }

        public Snapshot Inspect()
        {
            var result = new Snapshot();
            try
            {
                // The loaded driver can outlive its files. Do not treat an old
                // in-memory interface as an installation ready for new writes.
                var installation = io.InstallationState;
                if (installation != Installation.Installed)
                {
                    result.State = installation switch
                    {
                        Installation.Missing => DriverState.Missing,
                        Installation.Removing => DriverState.Removing,
                        Installation.Different => DriverState.Incompatible,
                        _ => DriverState.Incomplete
                    };
                    if (result.OfflineMeasurement)
                        result.Targets = io.Enumerate();
                    return result;
                }
                result.Targets = io.Enumerate();
                var v = io.Check();
                result.Version = v.ToString(3);
                var cfg = io.Read();
                RawConfig.Validate(cfg);
                result.Fingerprint = RawConfig.Digest(cfg);
                foreach (var t in result.Targets)
                    RawConfig.Describe(cfg, t);
                result.State = DriverState.Ready;
            }
            catch (InteropException e)
            {
                result.Error = e.Message;
                if (e.Message.IndexOf("reinstallation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    e.Message.IndexOf("newer driver", StringComparison.OrdinalIgnoreCase) >= 0)
                    result.State = DriverState.Incompatible;
                else
                    result.State = DriverState.Restart;
            }
            catch (Exception e)
            {
                result.State = Assets.LoadProblem(e) ? DriverState.MissingRuntime : DriverState.Unavailable;
                result.Error = e.GetBaseException().Message;
            }
            return result;
        }

        DriverConfig Fresh(string id, string expected, out Target target)
        {
            if (io.InstallationState != Installation.Installed)
                throw new InvalidOperationException("驱动状态已改变。请返回首页刷新，安装或卸载后请先重启电脑。");
            io.Check();
            target = io.Enumerate().SingleOrDefault(t => t.Id == id);
            if (target == null)
                throw new InvalidOperationException("鼠标已断开，请重新连接并刷新设备列表。");
            var cfg = io.Read();
            RawConfig.Validate(cfg);
            if (RawConfig.Digest(cfg) != expected)
                throw RawConfig.Stale();
            return cfg;
        }

        public bool CanRestoreAtLogin(string id, string expected)
        {
            var cfg = Fresh(id, expected, out var t);
            RawConfig.Describe(cfg, t);
            // Startup only works on the vendor's factory-neutral state.
            return !t.Disabled && !t.Distorted && !t.Accelerated && t.Angle == 0 &&
                RawConfig.Digest(DriverConfig.GetDefault()) == expected;
        }

        public Receipt Apply(string id, string expected, double angle) => Change(id, expected, angle, null);

        public Receipt ApplyTuning(string id, string expected, Tuning settings)
        {
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));
            settings.Check();
            return Change(id, expected, 0, settings.Copy());
        }

        Receipt Change(string id, string expected, double angle, Tuning tune)
        {
            var cfg = Fresh(id, expected, out var target);
            string original = cfg.ToJSON();
            var r = RawConfig.Rotate(cfg, target, angle, tune);
            journal.BeforeWrite(r, original);
            WriteChecked(cfg, id, expected, r.After, r.NewAngle);
            journal.Commit(r);
            return r;
        }

        public Receipt Undo(Receipt last, string expected)
        {
            if (last == null || expected != last.After)
                throw RawConfig.Stale();
            var cfg = Fresh(last.DeviceId, expected, out _);
            string original = cfg.ToJSON();
            RawConfig.Reverse(cfg, last);
            // A safety backup is retained even for the reverse operation.
            journal.BeforeUndo(last, original);
            WriteChecked(cfg, last.DeviceId, expected, last.Before, last.OldAngle);
            journal.Commit(last.Previous);
            return last;
        }

        void WriteChecked(DriverConfig cfg, string id, string original, string requested, double angle)
        {
            // Validate again after the backup. The upstream API has no atomic compare/exchange.
            Fresh(id, original, out _);
            io.Write(cfg);
            var after = io.Read();
            RawConfig.Validate(after);
            var target = new Target { Id = id };
            RawConfig.Describe(after, target);
            if (Math.Abs(target.Angle - angle) > 1e-7 || RawConfig.Digest(after) != requested)
                throw new InvalidOperationException("已发送设置，但驱动回读不一致。请先刷新检查，未自动重试。");
        }
    }
}
