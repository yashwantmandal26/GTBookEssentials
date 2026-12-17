using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace GTBook {
    public static partial class Store {
        static readonly string[] BackupFlags = {
            "dark-theme", "follow-windows-theme", "mode-sounds", "auto-energy-saver",
            "rear-resume-music", "rear-power-enabled", "dim-lighting-on-battery", "fn-keys",
            "screenshot-intercept", "oem-insert-remap", "resume-extra"
        };
        static readonly string[] BackupFiles = BackupFlags.Select(flag => flag + ".txt")
            .Concat(new[] { "keyboard.json", "rear.json", "lighting-profiles.json", "language.txt", KeyboardCycleFile }).ToArray();
        static string PendingBackup { get { return Path.Combine(DirectoryPath, "settings-restore.pending"); } }

        public sealed class SettingsArchive {
            public int Version;
            public Dictionary<string, string> Preferences;
        }

        internal static void ExportPreferences(string path) {
            lock (gate) {
                var preferences = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string name in BackupFiles) {
                    string file = Path.Combine(DirectoryPath, name);
                    if (File.Exists(file)) preferences.Add(name, File.ReadAllText(file));
                    else if (File.Exists(file + ".bak")) preferences.Add(name, File.ReadAllText(file + ".bak"));
                }
                var archive = new SettingsArchive { Version = 1, Preferences = preferences };
                ValidateArchive(archive);
                AtomicText(path, new JavaScriptSerializer().Serialize(archive));
            }
        }

        static SettingsArchive ReadArchive(string path) {
            if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Settings backup exceeds 1 MB.");
            var archive = new JavaScriptSerializer().Deserialize<SettingsArchive>(File.ReadAllText(path));
            ValidateArchive(archive);
            return archive;
        }

        static void ValidateArchive(SettingsArchive archive) {
            if (archive == null || archive.Version != 1 || archive.Preferences == null)
                throw new InvalidDataException("This file is not a supported GTBOOK Essentials settings backup.");
            var json = new JavaScriptSerializer();
            foreach (var entry in archive.Preferences) {
                if (!BackupFiles.Contains(entry.Key) || entry.Value == null)
                    throw new InvalidDataException("Unknown preference in settings backup.");
                if (entry.Key == "keyboard.json" || entry.Key == "rear.json") {
                    var request = json.Deserialize<Request>(entry.Value);
                    Protocol.Validate(request);
                    bool valid = entry.Key == "keyboard.json"
                        ? request.Action == "keyboard" || request.Action == "keyboard-animation"
                        : request.Action == "rear" || request.Action == "rear-music";
                    if (!valid) throw new InvalidDataException("Invalid lighting preset in settings backup.");
                } else if (entry.Key == "lighting-profiles.json") {
                    var profiles = json.Deserialize<List<LightingProfile>>(entry.Value);
                    if (profiles == null) throw new InvalidDataException("Invalid lighting profiles.");
                    foreach (var profile in profiles) profile.Validate();
                } else if (entry.Key == "language.txt") {
                    if (entry.Value.Trim() != "en-us" && !Languages.Names.Contains(entry.Value.Trim()))
                        throw new InvalidDataException("Invalid language in settings backup.");
                } else if (entry.Key == KeyboardCycleFile) {
                    int minutes;
                    if (!TryParseKeyboardCycleMinutes(entry.Value, out minutes))
                        throw new InvalidDataException("Invalid cycle interval in settings backup.");
                } else {
                    bool flag;
                    if (!bool.TryParse(entry.Value, out flag)) throw new InvalidDataException("Invalid setting in backup.");
                }
            }
        }

        internal static void StagePreferences(string path) {
            var archive = ReadArchive(path);
            lock (gate) AtomicText(PendingBackup, new JavaScriptSerializer().Serialize(archive));
        }

        internal static void RestoreStagedPreferences() {
            lock (gate) {
                if (!File.Exists(PendingBackup)) return;
                var archive = ReadArchive(PendingBackup);
                var original = new Dictionary<string, string>();
                foreach (string name in BackupFiles) {
                    string path = Path.Combine(DirectoryPath, name);
                    foreach (string file in new[] { path, path + ".bak" })
                        original.Add(file, File.Exists(file) ? File.ReadAllText(file) : null);
                }
                try {
                    foreach (string name in BackupFiles) {
                        string path = Path.Combine(DirectoryPath, name);
                        string value;
                        if (archive.Preferences.TryGetValue(name, out value)) AtomicText(path, value);
                        else File.Delete(path);
                        File.Delete(path + ".bak");
                    }
                    File.Delete(PendingBackup + ".bak");
                    File.Delete(PendingBackup);
                    Warning = "Settings restored from backup.";
                } catch {
                    foreach (var entry in original) {
                        if (entry.Value == null) File.Delete(entry.Key);
                        else AtomicText(entry.Key, entry.Value);
                    }
                    throw;
                }
            }
        }
    }
}
