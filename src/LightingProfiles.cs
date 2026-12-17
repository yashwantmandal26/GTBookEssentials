using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace GTBook {
    internal sealed class LightingProfile {
        public string Name;
        public Request Keyboard;
        public Request Rear;
        public bool RearOn;

        public void Validate() {
            if (string.IsNullOrWhiteSpace(Name) || Name.Length > 40 || Name.Any(char.IsControl))
                throw new ArgumentException("Enter a profile name of up to 40 characters.");
            Protocol.Validate(Keyboard);
            Protocol.Validate(Rear);
            if (Keyboard.Action != "keyboard" || (Rear.Action != "rear" && Rear.Action != "rear-music"))
                throw new InvalidDataException("Invalid lighting profile.");
        }
    }

    internal static class LightingProfiles {
        static readonly string path = Path.Combine(Store.DirectoryPath, "lighting-profiles.json");

        internal static List<LightingProfile> Load() {
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return new List<LightingProfile>();
            try { return Read(path); }
            catch (Exception error) {
                Store.Log("Lighting profiles: " + error.Message);
                if (!File.Exists(path + ".bak")) throw;
                return Read(path + ".bak");
            }
        }

        static List<LightingProfile> Read(string file) {
            var profiles = new JavaScriptSerializer().Deserialize<List<LightingProfile>>(File.ReadAllText(file));
            if (profiles == null) throw new InvalidDataException("Invalid lighting profiles.");
            foreach (var profile in profiles) profile.Validate();
            return profiles;
        }

        internal static void Save(List<LightingProfile> profiles) {
            foreach (var profile in profiles) profile.Validate();
            Store.AtomicText(path, new JavaScriptSerializer().Serialize(profiles));
        }
    }
}
