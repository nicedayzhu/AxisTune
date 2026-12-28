using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AxisTune.Core
{
    // Keep network state separate from mouse preferences. No device or profile data enters requests.
    internal sealed class UpdateChecker
    {
        const string Endpoint = "https://api.github.com/repos/nicedayzhu/AxisTune/releases/latest";
        public const string Repository = "https://github.com/nicedayzhu/AxisTune";
        public const string Releases = Repository + "/releases";
        static readonly Regex Tag = new Regex(@"\A[vV]?((?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4}))\z", RegexOptions.CultureInvariant);

        [DataContract]
        sealed class Release
        {
            [DataMember(Name = "tag_name", IsRequired = true)] public string Name { get; set; }
            [DataMember(Name = "draft", IsRequired = true)] public bool Draft { get; set; }
            [DataMember(Name = "prerelease", IsRequired = true)] public bool Prerelease { get; set; }
        }

        [DataContract]
        sealed class Settings
        {
            [DataMember] public bool Disabled;
            [DataMember] public long LastAttempt;
            [DataMember] public string Latest;
            [DataMember] public string Ignored;
        }

        readonly string file;
        readonly Settings settings;
        readonly Version installed;
        Version ignored;
        readonly Func<CancellationToken, Task<string>> request;
        public bool Automatic => !settings.Disabled;
        public bool Busy { get; private set; }
        public bool Failed { get; private set; }
        public bool Saved { get; private set; } = true;
        public Version Latest { get; private set; }
        public bool Available => Latest != null && Latest > installed;
        public bool ShowNotice => Automatic && Available && ignored != Latest;
        // Build the target from a validated tag, never follow a URL supplied by a response or a cache.
        public string ReleaseUrl => Available ? Releases + "/tag/" + settings.Latest : Releases + "/latest";

        public UpdateChecker(string home, Func<CancellationToken, Task<string>> fetch = null)
        {
            file = Path.Combine(home, "updates.json");
            settings = Disk.Read<Settings>(file) ?? new Settings();
            installed = new Version(typeof(UpdateChecker).Assembly.GetName().Version.ToString(3));
            Latest = Parse(settings.Latest);
            ignored = Parse(settings.Ignored);
            request = fetch ?? RequestLatest;
        }

        static Version Parse(string tag)
        {
            if (string.IsNullOrEmpty(tag) || tag.Length > 18)
                return null;
            var m = Tag.Match(tag);
            return m.Success && Version.TryParse(m.Groups[1].Value, out var version) ? version : null;
        }

        internal static string ReadRelease(Stream json)
        {
            var release = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(json);
            if (release == null || release.Draft || release.Prerelease || Parse(release.Name) == null)
                return null;
            return release.Name;
        }

        internal static async Task<string> RequestLatest(CancellationToken cancel)
        {
            using var client = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseDefaultCredentials = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            })
            {
                Timeout = TimeSpan.FromSeconds(8),
                MaxResponseContentBufferSize = 512 * 1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AxisTune");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var result = await client.GetAsync(Endpoint, cancel).ConfigureAwait(false);
            if (result.StatusCode != HttpStatusCode.OK)
                return null;
            using var stream = await result.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return ReadRelease(stream);
        }

        void Save()
        {
            try
            {
                Disk.Store(file, settings);
                Saved = true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)
            {
                Saved = false;
            }
        }

        public void SetAutomatic(bool enabled)
        {
            settings.Disabled = !enabled;
            Save();
        }

        public void Dismiss()
        {
            if (!Available)
                return;
            ignored = Latest;
            settings.Ignored = ignored.ToString(3);
            Save();
        }

        public bool Due(DateTime utc)
        {
            long age = utc.Ticks - settings.LastAttempt;
            return Automatic && !Busy && (age < 0 || age >= TimeSpan.TicksPerDay);
        }

        public async Task CheckAsync(bool manual, DateTime utc, CancellationToken cancel)
        {
            if (Busy || cancel.IsCancellationRequested || (!manual && !Due(utc)))
                return;
            Busy = true;
            Failed = false;
            try
            {
                // Throttle failures too. A manual check is always available.
                settings.LastAttempt = utc.Ticks;
                Save();
                string tag = await Task.Run(() => request(cancel), cancel);
                if (cancel.IsCancellationRequested)
                    return;
                var version = Parse(tag);
                if (version == null)
                {
                    Failed = true;
                    return;
                }
                settings.Latest = tag;
                Latest = version;
                Save();
            }
            catch (Exception e) when (e is HttpRequestException || e is WebException || e is IOException ||
                                       e is OperationCanceledException || e is SerializationException ||
                                       e is System.Xml.XmlException || e is InvalidOperationException ||
                                       e is System.Security.SecurityException || e is FormatException)
            {
                Failed = !cancel.IsCancellationRequested;
            }
            finally { Busy = false; }
        }
    }
}
