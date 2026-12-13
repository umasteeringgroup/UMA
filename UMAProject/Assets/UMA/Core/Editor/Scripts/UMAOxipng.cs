using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// Recompresses PNG files losslessly with Oxipng, a free command-line tool that is not shipped
    /// with UMA. A file is only replaced when Oxipng's output is smaller and decodes to exactly the
    /// same pixels; the GUID and import settings are kept, because only the file's bytes change.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMAOxipng
    {
        /// <summary>EditorPrefs key holding the path to the Oxipng executable. Empty means "search for it".</summary>
        public const string PathPreference = "UMA.TextureTools.OxipngPath";
        public const string DownloadUrl = "https://github.com/shssoichiro/oxipng/releases";
        /// <summary>Highest level; passed to Oxipng as "max".</summary>
        public const int MaxLevel = 7;

        public sealed class Status
        {
            public bool Available;
            public string ExecutablePath, Version, Problem;
        }

        [Serializable]
        public sealed class Options
        {
            /// <summary>0 to 6, or <see cref="MaxLevel"/> for Oxipng's "max".</summary>
            public int Level = 4;
            /// <summary>Zopfli compression: much slower, usually a few percent smaller.</summary>
            public bool Zopfli;
            /// <summary>Removes metadata chunks that do not change how the image looks (Oxipng "--strip safe").</summary>
            public bool StripMetadata = true;
            /// <summary>Longest time one file may take before Oxipng is stopped.</summary>
            public int TimeoutSeconds = 900;
            /// <summary>
            /// How many Oxipng processes run at once (1 to <see cref="MaxParallel"/>). With more than one,
            /// each process is limited to its share of the CPU threads.
            /// </summary>
            public int Parallel = 1;
        }

        /// <summary>Most Oxipng processes that run at the same time.</summary>
        public const int MaxParallel = 32;

        public sealed class Result
        {
            public string Guid, Path, Message;
            public bool Recompressed, Failed;
            public long BytesBefore, BytesAfter;
        }

        private static Status cached;

        /// <summary>The executable chosen in Texture Tools, or empty to search the PATH and the usual install folders.</summary>
        public static string ConfiguredPath
        {
            get => EditorPrefs.GetString(PathPreference, string.Empty);
            set
            {
                if (string.IsNullOrEmpty(value)) EditorPrefs.DeleteKey(PathPreference);
                else EditorPrefs.SetString(PathPreference, value);
                cached = null;
            }
        }

        /// <summary>Whether Oxipng can be run. The answer is cached; pass <paramref name="refresh"/> to look again.</summary>
        public static Status GetStatus(bool refresh = false)
        {
            if (cached == null || refresh) cached = Probe(ConfiguredPath);
            return cached;
        }

        /// <summary>Checks one executable (or, with an empty path, searches for one) by running "oxipng --version".</summary>
        public static Status Probe(string executable)
        {
            string path = executable;
            if (string.IsNullOrEmpty(path))
            {
                path = FindOnSystem();
                if (path == null)
                    return new Status { Problem = "Oxipng was not found on the PATH or in the usual install folders." };
            }
            else if (!File.Exists(path))
            {
                return new Status { Problem = $"Oxipng was not found at the chosen path ({path})." };
            }

            ProcessOutput output = Run(path, "--version", 15, null);
            string version = (output.StandardOutput + " " + output.StandardError).Trim();
            if (output.Error != null)
                return new Status { ExecutablePath = path, Problem = $"{path} could not be run: {output.Error}" };
            if (output.ExitCode != 0 || !version.StartsWith("oxipng", StringComparison.OrdinalIgnoreCase))
                return new Status { ExecutablePath = path, Problem = $"{path} did not answer like Oxipng (exit code {output.ExitCode}: {Shorten(version)})." };
            return new Status { Available = true, ExecutablePath = path, Version = version.Split('\n')[0].Trim() };
        }

        /// <summary>The first Oxipng executable on the PATH or in a usual install folder, or null.</summary>
        public static string FindOnSystem()
        {
            bool windows = Application.platform == RuntimePlatform.WindowsEditor;
            string fileName = windows ? "oxipng.exe" : "oxipng";
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var folders = new List<string>();
            folders.AddRange((Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator));
            // An Editor started from the Dock or a desktop shortcut often has a short PATH, so look in the
            // folders the common installers use as well.
            folders.Add(Path.Combine(home, ".cargo", "bin"));
            if (windows)
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                folders.Add(Path.Combine(local, "Microsoft", "WinGet", "Links"));
                folders.Add(Path.Combine(home, "scoop", "shims"));
                folders.Add(@"C:\ProgramData\chocolatey\bin");
            }
            else
            {
                folders.Add("/opt/homebrew/bin");
                folders.Add("/usr/local/bin");
                folders.Add("/usr/bin");
                folders.Add(Path.Combine(home, ".local", "bin"));
            }
            foreach (string folder in folders)
            {
                if (string.IsNullOrWhiteSpace(folder)) continue;
                try
                {
                    string candidate = Path.Combine(folder.Trim().Trim('"'), fileName);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException) { } // A malformed PATH entry.
            }
            return null;
        }

        /// <summary>Returns why a texture is not recompressed, or null when it can be.</summary>
        public static string GetSkipReason(string path)
        {
            string blocker = UMATextureToolsOperations.GetWriteBlocker(path);
            if (blocker != null) return blocker;
            if (!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
                return "not a PNG file (convert it to PNG first).";
            if (!File.Exists(path)) return "the file is missing.";
            if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0) return "the image file is read-only.";
            if (!AssetDatabase.IsOpenForEdit(path)) return "the image file needs to be checked out.";
            return null;
        }

        /// <summary>The command-line arguments for one file.</summary>
        public static string BuildArguments(Options options, string input, string output)
        {
            var arguments = new StringBuilder();
            int level = Mathf.Clamp(options.Level, 0, MaxLevel);
            arguments.Append("-o ").Append(level == MaxLevel ? "max" : level.ToString());
            if (options.Zopfli) arguments.Append(" --zopfli");
            if (options.StripMetadata) arguments.Append(" --strip safe");
            int parallel = Mathf.Clamp(options.Parallel, 1, MaxParallel);
            // One process uses every thread by default; several share the threads instead of fighting over them.
            if (parallel > 1) arguments.Append(" -t ").Append(Math.Max(1, Environment.ProcessorCount / parallel));
            // No "--alpha": it changes the color of fully transparent pixels, and UMA can keep data
            // under zero alpha. "--out" leaves the original untouched until the result is checked.
            arguments.Append(" --out ").Append(Quote(output)).Append(' ').Append(Quote(input));
            return arguments.ToString();
        }

        /// <summary>One Oxipng process working on one file.</summary>
        private sealed class Job
        {
            public Result Result;
            public string Temporary;
            public RunningProcess Process;
        }

        /// <summary>
        /// Recompresses each PNG with Oxipng, running up to <see cref="Options.Parallel"/> processes at
        /// once, then reimports the replaced files as one batch. Everything that touches Unity (paths,
        /// pixel checks, replacing files) happens on the calling thread; only Oxipng runs alongside.
        /// <paramref name="progress"/> is called while Oxipng runs; returning true cancels, and the
        /// files still being worked on are left unchanged.
        /// </summary>
        public static List<Result> Recompress(IList<string> guids, Options options, Func<float, string, bool> progress = null)
        {
            options ??= new Options();
            int parallel = Mathf.Clamp(options.Parallel, 1, MaxParallel);
            var results = new List<Result>();
            var toImport = new List<string>();
            var running = new List<Job>();
            Status status = GetStatus();
            bool cancelled = false;
            int next = 0, finished = 0;
            try
            {
                while (next < guids.Count || running.Count > 0)
                {
                    // Start new files while there is room.
                    while (!cancelled && running.Count < parallel && next < guids.Count)
                    {
                        string path = AssetDatabase.GUIDToAssetPath(guids[next]);
                        var result = new Result { Guid = guids[next], Path = path, BytesBefore = FileSize(path) };
                        results.Add(result);
                        next++;
                        if (!status.Available)
                        {
                            result.Failed = true;
                            result.Message = "Failed: " + status.Problem;
                            finished++;
                            continue;
                        }
                        string skip = GetSkipReason(path);
                        if (skip != null) { result.Message = "Skipped: " + skip; finished++; continue; }

                        string temporary = Path.Combine(Path.GetTempPath(), "uma-oxipng-" + System.Guid.NewGuid().ToString("N") + ".png");
                        RunningProcess process = RunningProcess.Start(status.ExecutablePath, BuildArguments(options, Path.GetFullPath(path), temporary));
                        if (process.Error != null)
                        {
                            result.Failed = true;
                            result.Message = "Failed: " + process.Error;
                            finished++;
                            process.Dispose();
                            continue;
                        }
                        running.Add(new Job { Result = result, Temporary = temporary, Process = process });
                    }

                    if (cancelled && next < guids.Count)
                    {
                        // Files not started yet.
                        for (; next < guids.Count; next++)
                        {
                            string path = AssetDatabase.GUIDToAssetPath(guids[next]);
                            results.Add(new Result { Guid = guids[next], Path = path, BytesBefore = FileSize(path), Message = "Not processed (cancelled)." });
                        }
                    }

                    // Finish the files whose Oxipng has exited.
                    bool anyDone = false;
                    for (int j = running.Count - 1; j >= 0; j--)
                    {
                        Job job = running[j];
                        bool timedOut = job.Process.Elapsed.TotalSeconds > options.TimeoutSeconds;
                        if (!job.Process.HasExited && !timedOut) continue;
                        running.RemoveAt(j);
                        anyDone = true;
                        finished++;
                        if (timedOut && !job.Process.HasExited)
                        {
                            job.Process.Kill();
                            job.Result.Failed = true;
                            job.Result.Message = $"Failed: Oxipng took longer than {options.TimeoutSeconds} seconds and was stopped.";
                        }
                        else
                        {
                            FinishJob(job, toImport);
                        }
                        job.Process.Dispose();
                        DeleteTemporary(job.Temporary);
                    }

                    string label = running.Count == 0 ? string.Empty
                        : running.Count == 1 ? running[0].Result.Path + " (Oxipng)"
                        : $"{running.Count} files in Oxipng: " + string.Join(", ", running.Select(r => Path.GetFileName(r.Result.Path)));
                    if (!cancelled && progress != null && progress((float)finished / Math.Max(1, guids.Count), label))
                    {
                        cancelled = true;
                        foreach (Job job in running)
                        {
                            job.Process.Kill();
                            job.Result.Message = "Not processed (cancelled); the file was not changed.";
                            job.Process.Dispose();
                            DeleteTemporary(job.Temporary);
                        }
                        running.Clear();
                        continue;
                    }
                    if (!anyDone && running.Count > 0) System.Threading.Thread.Sleep(50);
                }
            }
            finally
            {
                // An exception above must not leave Oxipng running or temporary files behind.
                foreach (Job job in running)
                {
                    job.Process.Kill();
                    job.Process.Dispose();
                    DeleteTemporary(job.Temporary);
                }
            }

            if (toImport.Count > 0)
            {
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (string path in toImport) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
                finally { AssetDatabase.StopAssetEditing(); }
            }
            return results;
        }

        /// <summary>Decodes two image files and returns how their pixels differ, or null when they are the same.</summary>
        public static string ComparePixels(byte[] original, byte[] recompressed)
        {
            var a = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            var b = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                if (!a.LoadImage(original, false)) return "the original could not be decoded";
                if (!b.LoadImage(recompressed, false)) return "the new file could not be decoded";
                if (a.width != b.width || a.height != b.height) return $"size {a.width}x{a.height} became {b.width}x{b.height}";
                if (a.format == b.format)
                {
                    Unity.Collections.NativeArray<byte> x = a.GetPixelData<byte>(0), y = b.GetPixelData<byte>(0);
                    if (x.Length != y.Length) return "different data length";
                    for (int i = 0; i < x.Length; i++)
                        if (x[i] != y[i]) return $"byte {i} differs";
                    return null;
                }
                // Different decoded formats (for example 16 bits reduced to 8 without loss): compare as 8-bit colors.
                Color32[] p = a.GetPixels32(), q = b.GetPixels32();
                for (int i = 0; i < p.Length; i++)
                    if (p[i].r != q[i].r || p[i].g != q[i].g || p[i].b != q[i].b || p[i].a != q[i].a)
                        return $"pixel {i % a.width},{i / a.width} differs";
                return null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(a);
                UnityEngine.Object.DestroyImmediate(b);
            }
        }

        /// <summary>Checks one finished Oxipng run and replaces the file when the result is smaller and decodes the same.</summary>
        private static void FinishJob(Job job, List<string> toImport)
        {
            Result result = job.Result;
            try
            {
                if (job.Process.ExitCode != 0)
                {
                    result.Failed = true;
                    result.Message = $"Failed: Oxipng exit code {job.Process.ExitCode}: {Shorten(job.Process.StandardError)}";
                    return;
                }
                long after = FileSize(job.Temporary);
                if (after == 0 || after >= result.BytesBefore)
                {
                    result.Message = "Unchanged: Oxipng found no smaller encoding.";
                    return;
                }
                string difference = ComparePixels(File.ReadAllBytes(result.Path), File.ReadAllBytes(job.Temporary));
                if (difference != null)
                {
                    result.Failed = true;
                    result.Message = "Failed: the recompressed file decodes differently (" + difference + "), so the original was kept.";
                    return;
                }
                File.Copy(job.Temporary, result.Path, true);
                toImport.Add(result.Path);
                result.Recompressed = true;
                result.BytesAfter = after;
                result.Message = $"Recompressed: {Percent(result.BytesBefore, after)} smaller; pixels, GUID and import settings unchanged.";
            }
            catch (Exception exception)
            {
                result.Failed = true;
                result.Message = "Failed: " + exception.Message;
            }
        }

        private static void DeleteTemporary(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>An Oxipng process started without waiting for it; its output is collected as it runs.</summary>
        private sealed class RunningProcess : IDisposable
        {
            private Process process;
            private readonly StringBuilder standardError = new StringBuilder();
            private readonly Stopwatch timer = new Stopwatch();
            private int exitCode = -1;
            private bool exited;

            public string Error { get; private set; }
            public TimeSpan Elapsed => timer.Elapsed;

            public static RunningProcess Start(string executable, string arguments)
            {
                var running = new RunningProcess();
                var info = new ProcessStartInfo(executable, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetTempPath()
                };
                try
                {
                    running.process = new Process { StartInfo = info };
                    running.process.OutputDataReceived += (_, e) => { };
                    running.process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (running.standardError) running.standardError.AppendLine(e.Data); };
                    running.process.Start();
                    running.process.BeginOutputReadLine();
                    running.process.BeginErrorReadLine();
                    running.timer.Start();
                }
                catch (Exception exception)
                {
                    running.Error = exception.Message;
                }
                return running;
            }

            public bool HasExited
            {
                get
                {
                    if (exited) return true;
                    if (process == null || !process.WaitForExit(0)) return false;
                    process.WaitForExit(); // Flushes the redirected output.
                    exitCode = process.ExitCode;
                    exited = true;
                    return true;
                }
            }

            public int ExitCode => HasExited ? exitCode : -1;

            public string StandardError
            {
                get { lock (standardError) return standardError.ToString(); }
            }

            public void Kill()
            {
                if (process == null || exited) return;
                try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                try { process.WaitForExit(5000); } catch (InvalidOperationException) { }
            }

            public void Dispose()
            {
                process?.Dispose();
                process = null;
            }
        }

        private sealed class ProcessOutput
        {
            public int ExitCode = -1;
            public string StandardOutput = string.Empty, StandardError = string.Empty, Error;
            public bool Cancelled;
        }

        private static ProcessOutput Run(string executable, string arguments, int timeoutSeconds, Func<bool> cancel)
        {
            var result = new ProcessOutput();
            var standardOutput = new StringBuilder();
            var standardError = new StringBuilder();
            var info = new ProcessStartInfo(executable, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetTempPath()
            };
            try
            {
                using var process = new Process { StartInfo = info };
                process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (standardOutput) standardOutput.AppendLine(e.Data); };
                process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (standardError) standardError.AppendLine(e.Data); };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                var timer = Stopwatch.StartNew();
                while (!process.WaitForExit(100))
                {
                    bool timedOut = timer.Elapsed.TotalSeconds > timeoutSeconds;
                    if (timedOut || (cancel != null && cancel()))
                    {
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        process.WaitForExit(5000);
                        if (timedOut) result.Error = $"Oxipng took longer than {timeoutSeconds} seconds and was stopped.";
                        else result.Cancelled = true;
                        return result;
                    }
                }
                process.WaitForExit(); // Flushes the redirected output.
                result.ExitCode = process.ExitCode;
            }
            catch (Exception exception)
            {
                result.Error = exception.Message;
            }
            lock (standardOutput) result.StandardOutput = standardOutput.ToString();
            lock (standardError) result.StandardError = standardError.ToString();
            return result;
        }

        private static string Quote(string path) => "\"" + path.Replace("\"", "\\\"") + "\"";

        private static string Shorten(string text)
        {
            text = (text ?? string.Empty).Trim().Replace('\r', ' ').Replace('\n', ' ');
            return text.Length > 300 ? text.Substring(0, 300) + "…" : text;
        }

        private static string Percent(long before, long after) =>
            before <= 0 ? "0%" : (100.0 * (before - after) / before).ToString("0.#") + "%";

        private static long FileSize(string path) => !string.IsNullOrEmpty(path) && File.Exists(path) ? new FileInfo(path).Length : 0;
    }
}
