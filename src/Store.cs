using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace GTBook {
    public static partial class Store {
        static readonly object gate=new object();public static string Warning="";
#if TESTING
        public static readonly string DirectoryPath=Path.Combine(Path.GetTempPath(),"GTBook-test-profile-"+Guid.NewGuid().ToString("N"));
#else
        public static string DirectoryPath {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GTBookStable");}}
#endif
        public static void Log(string line){lock(gate)try{Directory.CreateDirectory(DirectoryPath);string path=Path.Combine(DirectoryPath,"activity.log");if(File.Exists(path)&&new FileInfo(path).Length>512000){File.Copy(path,path+".previous",true);File.WriteAllText(path,"");}File.AppendAllText(path,DateTime.Now.ToString("s")+"  "+line+Environment.NewLine);}catch{}}
        static Request Read(string path){var value=new JavaScriptSerializer().Deserialize<Request>(File.ReadAllText(path));Protocol.Validate(value);value.Feedback="";value.KeyboardSession="";return value;}
        public static Request Load(string name){
            string path=Path.Combine(DirectoryPath,name+".json");
            return name=="rear"?LoadRearPath(path):LoadPath(path);
        }
        // The power journal is the authoritative last acknowledged gate state.
        // It is separate from the editable preset so a torn preset write cannot
        // turn the bar back on during startup.
        internal static Request LoadRearPath(string presetPath){
            lock(gate){
                var value=LoadPath(presetPath);
                string journal=Path.Combine(Path.GetDirectoryName(presetPath),"rear-power-enabled.txt");
                bool enabled;
                if(TryReadFlag(journal,out enabled))value.RearPowerEnabled=enabled;
                else if(TryReadFlag(journal+".bak",out enabled))value.RearPowerEnabled=enabled && value.RearPowerEnabled!=false;
                return value;
            }
        }
        internal static Request LoadPath(string path){lock(gate){
            if(!File.Exists(path)&&!File.Exists(path+".bak"))return new Request();
            try{return Read(path);}catch{try{var restored=Read(path+".bak");Warning="Recovered the last saved preferences from backup. No hardware settings were changed.";return restored;}catch{Warning="Saved preferences could not be read; defaults loaded. No hardware settings were changed.";return new Request();}}
        }}
        internal static void AtomicText(string path,string text){
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){byte[] data=new UTF8Encoding(false).GetBytes(text);stream.Write(data,0,data.Length);stream.Flush(true);}if(File.Exists(path))File.Replace(temp,path,path+".bak",true);else File.Move(temp,path);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        public static void Save(string name,Request request){SavePath(Path.Combine(DirectoryPath,name+".json"),request);}
        public static void SaveRear(Request request){
            SaveRearPath(Path.Combine(DirectoryPath,"rear.json"),request);
        }
        internal static void SaveRearPath(string path,Request request){
            if(request==null||(request.Action!="rear"&&request.Action!="rear-music"))throw new ArgumentException("Choose a rear lighting preset.");
            lock(gate){
                Protocol.Validate(request);
                bool enabled=request.Brightness>0;
                string journal=Path.Combine(Path.GetDirectoryName(path),"rear-power-enabled.txt");
                // A crash between writes must leave Off authoritative in either direction.
                if(!enabled)AtomicText(journal,bool.FalseString);
                request.RearPowerEnabled=enabled;
                SavePath(path,request);
                if(enabled)AtomicText(journal,bool.TrueString);
            }
        }
        internal static void SaveRearOffPreset(Request preset) {
            lock (gate) {
                Protocol.Validate(preset);
                preset.RearPowerEnabled = false;
                AtomicText(Path.Combine(DirectoryPath, "rear-power-enabled.txt"), bool.FalseString);
                SavePath(Path.Combine(DirectoryPath, "rear.json"), preset);
            }
        }
        internal static void SaveRearPowerEnabled(string path,bool enabled){
            lock(gate){
                Request preset=LoadPath(path);
                AtomicText(Path.Combine(Path.GetDirectoryName(path),"rear-power-enabled.txt"),enabled.ToString());
                if(preset.Action=="probe")return;
                preset.RearPowerEnabled=enabled;
                SavePath(path,preset);
            }
        }
        internal static void SavePath(string path,Request request){Protocol.Validate(request);lock(gate)AtomicText(path,new JavaScriptSerializer().Serialize(request));}
        static bool ReadFlag(string path){bool value;if(!bool.TryParse(File.ReadAllText(path),out value))throw new InvalidDataException("Invalid saved preference.");return value;}
        static bool TryReadFlag(string path,out bool value){
            try{value=ReadFlag(path);return true;}catch{value=false;return false;}
        }
        public static bool Flag(string name,bool fallback=false){return FlagPath(Path.Combine(DirectoryPath,name+".txt"),fallback);}
        internal static bool FlagPath(string path,bool fallback=false){lock(gate){try{return ReadFlag(path);}catch{try{return ReadFlag(path+".bak");}catch{return fallback;}}}}
        public static void SaveFlag(string name,bool value){lock(gate)AtomicText(Path.Combine(DirectoryPath,name+".txt"),value.ToString());}

        private const string KeyboardCycleFile = "keyboard-cycle-minutes.txt";

        private static bool TryParseKeyboardCycleMinutes(string value, out int minutes) {
            return int.TryParse(value, out minutes) && (minutes == 5 || minutes == 10 || minutes == 30 || minutes == 60);
        }

        internal static int KeyboardCycleMinutes() {
            lock (gate) {
                string path = Path.Combine(DirectoryPath, KeyboardCycleFile);
                foreach (string candidate in new[] { path, path + ".bak" }) {
                    try {
                        int minutes;
                        if (File.Exists(candidate) && TryParseKeyboardCycleMinutes(File.ReadAllText(candidate), out minutes)) return minutes;
                    } catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                return 5;
            }
        }

        internal static void SaveKeyboardCycleMinutes(int minutes) {
            lock (gate) AtomicText(Path.Combine(DirectoryPath, KeyboardCycleFile), minutes.ToString());
        }
    }
}
