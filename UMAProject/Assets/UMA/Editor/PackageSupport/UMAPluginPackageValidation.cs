using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace UMA.Editors.PackageSupport
{
    public enum UMAPluginValidationIssue
    {
        /// <summary>A packaged file or folder is not in the project.</summary>
        Missing,
        /// <summary>The file's contents differ from the package.</summary>
        Modified,
        /// <summary>The .meta file is gone.</summary>
        ImportSettingsMissing,
        /// <summary>The .meta file differs from the package, with the same GUID.</summary>
        ImportSettingsModified,
        /// <summary>The .meta file has another GUID, so references to the asset no longer resolve.</summary>
        GuidChanged,
        /// <summary>The file is there but could not be read, for example because another program has it locked.</summary>
        Unreadable
    }

    public readonly struct UMAPluginValidationDifference
    {
        public readonly string Path;
        public readonly UMAPluginValidationIssue Issue;

        public UMAPluginValidationDifference(string path, UMAPluginValidationIssue issue)
        {
            Path = path;
            Issue = issue;
        }

        public string Description => Issue switch
        {
            UMAPluginValidationIssue.Missing => "missing",
            UMAPluginValidationIssue.Modified => "modified",
            UMAPluginValidationIssue.ImportSettingsMissing => "import settings (.meta) missing",
            UMAPluginValidationIssue.ImportSettingsModified => "import settings (.meta) modified",
            UMAPluginValidationIssue.Unreadable => "could not be read",
            _ => "GUID changed"
        };
    }

    public sealed class UMAPluginValidationResult
    {
        public UMAContentKind Kind;
        /// <summary>False when there was nothing to compare with; <see cref="Message"/> says why.</summary>
        public bool Checked;
        public bool Cancelled;
        public string Message = string.Empty;
        public string Version = string.Empty;
        /// <summary>Files and folders the package describes.</summary>
        public int PackagedCount;
        public readonly List<UMAPluginValidationDifference> Differences = new();
        /// <summary>Files in the plugin's folders that the package does not contain. They are reported, not counted as differences.</summary>
        public readonly List<string> ExtraFiles = new();

        public bool Matches => Checked && Differences.Count == 0;
        public int DifferingCount => Differences.Select(d => d.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        public string Summary
        {
            get
            {
                if (Cancelled) return "Validation cancelled.";
                if (!Checked) return Message;
                string extra = ExtraFiles.Count == 0 ? string.Empty
                    : "; " + ExtraFiles.Count + (ExtraFiles.Count == 1 ? " extra file" : " extra files") + " not from the package";
                return (Matches
                    ? PackagedCount + " packaged items match"
                    : DifferingCount + " of " + PackagedCount + " packaged items differ") + extra;
            }
        }
    }

    /// <summary>
    /// Compares an installed plugin with the manifest its package installed. The manifest was checked against the
    /// package archive when it was installed, so this needs no download. Nothing in the project is changed.
    /// </summary>
    public static class UMAPluginPackageValidation
    {
        /// <param name="progress">Called on the calling thread, at the start and then about 20 times a second, with a file path and a 0..1 fraction; return true to cancel.</param>
        public static UMAPluginValidationResult Validate(UMAContentKind kind, Func<string, float, bool> progress = null)
        {
            if (!UMAContentCatalog.IsPlugin(kind)) throw new ArgumentException("Only optional plugins can be validated.", nameof(kind));
            string root = UMAContentCatalog.Root(kind);
            if (!Directory.Exists(UMAPathUtility.ResolveAbsolutePath(root)))
                return new UMAPluginValidationResult { Kind = kind, Message = "Not installed." };
            if (!UMAContentPackageArchiveValidator.TryReadInstalledManifest(kind, out UMAContentManifest manifest, out string error))
                return new UMAPluginValidationResult
                {
                    Kind = kind,
                    Message = "Cannot be validated: " + error + " Reinstall the plugin to restore its package manifest."
                };
            return Compare(kind, manifest, root, path => UMAContentCatalog.OwnsPluginPath(kind, path), progress);
        }

        /// <summary>
        /// Compares the files a manifest describes with the files on disk. <paramref name="ownsPath"/> limits the search
        /// for extra files, so that a companion package inside the plugin's folder is not reported as extra.
        /// </summary>
        public static UMAPluginValidationResult Compare(UMAContentKind kind, UMAContentManifest manifest, string root,
            Func<string, bool> ownsPath = null, Func<string, float, bool> progress = null)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            var assets = manifest.assets ?? Array.Empty<UMAContentManifestAsset>();
            var result = new UMAPluginValidationResult
            {
                Kind = kind, Checked = true, PackagedCount = assets.Length,
                Version = string.IsNullOrEmpty(manifest.umaVersion) ? manifest.contentVersion ?? string.Empty : manifest.umaVersion
            };
            var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Paths are resolved here: the workers below must not call Unity.
            var absolute = new string[assets.Length];
            long totalBytes = 0;
            for (int i = 0; i < assets.Length; i++)
            {
                expected.Add(assets[i].path);
                absolute[i] = UMAPathUtility.ResolveAbsolutePath(assets[i].path);
                totalBytes += assets[i].bytes + assets[i].metaBytes;
            }

            // Hashing is the whole cost (about 15 MB a second on one thread), so the files are hashed side by side.
            var content = new UMAPluginValidationIssue?[assets.Length];
            var meta = new UMAPluginValidationIssue?[assets.Length];
            long doneBytes = 0;
            int current = 0;
            using (var cancel = new CancellationTokenSource())
            {
                var options = new ParallelOptions
                {
                    MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1),
                    CancellationToken = cancel.Token
                };
                bool Report() => progress != null && progress(assets.Length == 0 ? string.Empty : assets[Volatile.Read(ref current)].path,
                    totalBytes == 0 ? 0 : Mathf.Clamp01((float)(Interlocked.Read(ref doneBytes) / (double)totalBytes)));
                bool cancelled = Report();
                if (!cancelled)
                {
                    Task work = Task.Run(() => Parallel.For(0, assets.Length, options, i =>
                    {
                        Volatile.Write(ref current, i);
                        Check(assets[i], absolute[i], out content[i], out meta[i]);
                        Interlocked.Add(ref doneBytes, assets[i].bytes + assets[i].metaBytes);
                    }));
                    while (!Finished(work, 50))
                        if (!cancelled && Report())
                        {
                            cancelled = true;
                            cancel.Cancel();
                        }
                }
                if (cancelled)
                {
                    result.Cancelled = true; result.Checked = false;
                    return result;
                }
            }
            for (int i = 0; i < assets.Length; i++)
            {
                if (content[i].HasValue) result.Differences.Add(new UMAPluginValidationDifference(assets[i].path, content[i].Value));
                if (meta[i].HasValue) result.Differences.Add(new UMAPluginValidationDifference(assets[i].path, meta[i].Value));
            }

            string manifestPath = root + "/" + UMAContentCatalog.ManifestFileName;
            string absoluteRoot = UMAPathUtility.ResolveAbsolutePath(root).Replace('\\', '/').TrimEnd('/');
            if (Directory.Exists(absoluteRoot))
                foreach (string file in Directory.EnumerateFiles(absoluteRoot, "*", SearchOption.AllDirectories))
                {
                    string relative = file.Replace('\\', '/').Substring(absoluteRoot.Length + 1);
                    // A .meta follows its asset, and Unity does not import hidden or "~" items.
                    if (relative.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ||
                        relative.Split('/').Any(part => part.StartsWith(".", StringComparison.Ordinal) || part.EndsWith("~", StringComparison.Ordinal)))
                        continue;
                    string path = root + "/" + relative;
                    if (expected.Contains(path) || string.Equals(path, manifestPath, StringComparison.OrdinalIgnoreCase) ||
                        (ownsPath != null && !ownsPath(path)))
                        continue;
                    result.ExtraFiles.Add(path);
                }
            result.ExtraFiles.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        /// <summary>The full list of differences and extra files, one plugin after another.</summary>
        public static string BuildReport(IEnumerable<UMAPluginValidationResult> results)
        {
            var text = new StringBuilder();
            foreach (UMAPluginValidationResult result in results)
            {
                text.Append(UMAContentCatalog.DisplayName(result.Kind));
                if (!string.IsNullOrEmpty(result.Version)) text.Append(' ').Append(result.Version);
                text.Append(": ").Append(result.Summary).Append('\n');
                foreach (var difference in result.Differences.OrderBy(d => d.Path, StringComparer.OrdinalIgnoreCase))
                    text.Append("  ").Append(difference.Description).Append(": ").Append(difference.Path).Append('\n');
                foreach (string extra in result.ExtraFiles)
                    text.Append("  extra, not from the package: ").Append(extra).Append('\n');
            }
            return text.ToString();
        }

        public static string ReportPath => Path.GetFullPath(Path.Combine("Library/UMA/ContentInstaller", "LastValidationReport.txt"));

        public static string WriteReport(IEnumerable<UMAPluginValidationResult> results)
        {
            string path = ReportPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "UMA plugin validation, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n\n" + BuildReport(results));
            return path;
        }

        // Runs on worker threads: file access only.
        private static void Check(UMAContentManifestAsset asset, string absolute,
            out UMAPluginValidationIssue? content, out UMAPluginValidationIssue? meta)
        {
            content = null; meta = null;
            try
            {
                // The manifest records a folder as zero bytes.
                if (asset.bytes == 0 ? !Directory.Exists(absolute) && !File.Exists(absolute) : !File.Exists(absolute))
                {
                    // The .meta of a missing item says nothing more.
                    content = UMAPluginValidationIssue.Missing;
                    return;
                }
                if (asset.bytes != 0 && !Matches(absolute, asset.bytes, asset.sha256)) content = UMAPluginValidationIssue.Modified;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                content = UMAPluginValidationIssue.Unreadable;
            }
            try
            {
                string metaPath = absolute + ".meta";
                if (!File.Exists(metaPath)) meta = UMAPluginValidationIssue.ImportSettingsMissing;
                else if (!Matches(metaPath, asset.metaBytes, asset.metaSha256))
                    meta = string.Equals(ReadMetaGuid(metaPath), asset.guid, StringComparison.OrdinalIgnoreCase)
                        ? UMAPluginValidationIssue.ImportSettingsModified
                        : UMAPluginValidationIssue.GuidChanged;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                if (content != UMAPluginValidationIssue.Unreadable) meta = UMAPluginValidationIssue.Unreadable;
            }
        }

        private static bool Finished(Task work, int milliseconds)
        {
            try { return work.Wait(milliseconds); }
            // Cancelling ends the loop with this exception; anything else is a real failure.
            catch (AggregateException exception) when (exception.Flatten().InnerExceptions.All(inner => inner is OperationCanceledException))
            {
                return true;
            }
        }

        private static bool Matches(string absolute, long bytes, string sha256)
        {
            if (new FileInfo(absolute).Length != bytes) return false;
            using SHA256 sha = SHA256.Create();
            using FileStream stream = File.OpenRead(absolute);
            return string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty), sha256, StringComparison.OrdinalIgnoreCase);
        }

        private static string ReadMetaGuid(string metaPath)
        {
            foreach (string line in File.ReadLines(metaPath))
                if (line.StartsWith("guid:", StringComparison.Ordinal))
                    return line.Substring(5).Trim();
            return string.Empty;
        }
    }
}
