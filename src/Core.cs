using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace GTBook {
    public sealed class Request {
        public string Action = "probe";
        public string Feedback = "";
        public long FeedbackSequence;
        public string KeyboardSession = "";
        public bool ArmKeyboardAwake = true;
        public int Mode = 1;
        public string Effect = "Static";
        public string[] Colors = new[] { "#7600FF", "#00D9FF", "#FF006A", "#FFBF00" };
        public int Brightness = 65;
        public int KeyboardOnBrightness;
        public int Speed = 4;
        public int SyncFadeMs = 350;
        public string SyncDisplay = "";

        internal Request LightingOutput(bool dim) {
            if (!dim || (Action != "keyboard" && Action != "keyboard-animation" && Action != "rear" && Action != "rear-music")) return this;
            var output = (Request)MemberwiseClone();
            output.Brightness = (Brightness + 1) / 2;
            if (RearSecondBrightness.HasValue) output.RearSecondBrightness = (RearSecondBrightness.Value + 1) / 2;
            return output;
        }
        public int Direction;
        public bool Enabled;
        // Nullable keeps older rear.json files backward compatible. When set,
        // this is the user's last acknowledged rear power state, independent
        // of the editable colour/effect preset.
        public bool? RearPowerEnabled;
        public int? RearSecondBrightness;
        public Dictionary<string, RearLook> RearLooks;
        public bool KeepAwake;
        public string ZoneEffect="Static";
        public int Step;
        public bool RestoreAutoCooling;
        public int OwnerProcessId;
        public long OwnerStartedTicks;
    }
    public sealed class Reply {
        public bool Ok;
        public string Message = "";
        public Dictionary<string, string> Data = new Dictionary<string, string>();
        public static Reply Fail(string message) { return new Reply { Message = message }; }
    }
    public static class Protocol {
        public static byte[] Color(string hex) {
            if (hex == null || hex.Length != 7 || hex[0] != '#') throw new ArgumentException("Choose a valid #RRGGBB colour.");
            return new[] { byte.Parse(hex.Substring(1,2), NumberStyles.HexNumber), byte.Parse(hex.Substring(3,2), NumberStyles.HexNumber), byte.Parse(hex.Substring(5,2), NumberStyles.HexNumber) };
        }
        public static void Validate(Request r) {
            if (r == null) throw new ArgumentException("Missing request.");
            if (r.SyncDisplay == null || r.SyncDisplay.Length > 128 || r.SyncDisplay.Any(char.IsControl)) throw new ArgumentException("Invalid Screen Sync display.");
            if (r.SyncFadeMs < 100 || r.SyncFadeMs > 1000) throw new ArgumentException("Invalid Screen Sync fade time.");
            if(r.Direction<0||r.Direction>1)throw new ArgumentException("Invalid animation direction.");
            Guid session;if(!string.IsNullOrEmpty(r.KeyboardSession)&&!Guid.TryParseExact(r.KeyboardSession,"N",out session))throw new ArgumentException("Invalid keyboard session.");
            if (!new[] { "probe", "device-info", "refresh", "mode", "auto", "fan", "usb", "gpu", "keyboard", "keyboard-animation", "rear", "rear-off", "rear-music", "screen-brightness", "lighting-power" }.Contains(r.Action)) throw new ArgumentException("Unknown command.");
            if(r.Step < -100 || r.Step >100 || r.Action=="screen-brightness"&&r.Step==0)throw new ArgumentException("Invalid brightness step.");
            if (r.Action == "mode" ? (r.Mode < 0 || r.Mode > 3) : (r.Mode < 0 || r.Mode > 2)) throw new ArgumentException("Unsupported power mode.");
            if (r.Brightness < 0 || r.Brightness > 100 || r.KeyboardOnBrightness < 0 || r.KeyboardOnBrightness > 100 || r.Speed < 1 || r.Speed > 9) throw new ArgumentException("Setting outside its valid range.");
            if (r.Colors == null || r.Colors.Length != 4) throw new ArgumentException("Four zone colours are required.");
            foreach (string c in r.Colors) Color(c);
            if(!new[]{"Static","Breathing","Clock","Rainbow"}.Contains(r.ZoneEffect))throw new ArgumentException("Invalid custom-zone effect.");
            if (r.RearSecondBrightness.HasValue&&(r.RearSecondBrightness<0||r.RearSecondBrightness>100))throw new ArgumentException("Invalid second rear brightness.");
            if (!new[] { "Static", "Breathing", "Rainbow", "Clock", "Flow", "Wave", "Four zones", "Loop", "Cover", "Rhythm", "Beat" }.Contains(r.Effect)&&!ExtraEffects.Contains(r.Effect)&&!(r.Action=="rear"&&r.Effect=="Default")) throw new ArgumentException("Unknown lighting effect.");
            if(r.Action=="keyboard-animation"&&!ExtraEffects.Contains(r.Effect))throw new ArgumentException("Choose an Extra animation.");
            if(r.Action=="keyboard"&&!new[]{"Static","Breathing","Rainbow","Clock","Flow","Wave","Four zones"}.Contains(r.Effect)&&!ExtraEffects.Contains(r.Effect))throw new ArgumentException("Invalid keyboard effect.");
            if (r.Action == "rear" && !new[]{"Static","Breathing","Loop","Cover","Default"}.Contains(r.Effect)) throw new ArgumentException("Choose a native rear effect.");
            if(r.Action=="rear-music" && r.Effect!="Rhythm" && r.Effect!="Beat")throw new ArgumentException("Choose a music effect.");
        }
        public static byte[] Keyboard(int command, string color, int brightness) {
            if (!(command>=0x11&&command<=0x16 || command==0x19 || command>=0x60&&command<=0x67 || command>=0x70&&command<=0x77) || brightness < 0 || brightness > 100) throw new ArgumentException("Invalid keyboard packet.");
            byte[] rgb = Color(color), packet = new byte[64];
            packet[0] = 6; packet[1] = (byte)command; packet[2] = 4;
            Array.Copy(rgb, 0, packet, 7, 3); packet[10] = (byte)Math.Round(brightness * 255.0 / 100);
            packet[63] = (byte)(packet.Skip(1).Take(62).Sum(x => (int)x) & 255);
            return packet;
        }
        public static byte[][] NativeKeyboardPackets(Request r){
            Validate(r);if(r.Action!="keyboard"||ExtraEffects.Contains(r.Effect))throw new ArgumentException("Choose a native keyboard effect.");
            var packets=new List<byte[]>();
            if(r.KeepAwake&&r.ArmKeyboardAwake)packets.Add(Keyboard(0x19,"#000000",0));
            if(r.Effect=="Four zones"){
                if(r.Feedback!="keyboard-brightness")packets.Add(Keyboard(0x11,r.Colors[0],r.Brightness));
                int offset=Array.IndexOf(new[]{"Static","Breathing","Clock","Rainbow"},r.ZoneEffect);
                int[] zones={0x60,0x64,0x70,0x74};for(int i=0;i<4;i++)packets.Add(Keyboard(zones[i]+offset,r.Colors[i],r.Brightness));
            }else packets.Add(Keyboard(r.Effect=="Breathing"?0x12:r.Effect=="Clock"?0x13:r.Effect=="Rainbow"?0x14:r.Effect=="Flow"?0x15:r.Effect=="Wave"?0x16:0x11,r.Colors[0],r.Brightness));
            return packets.ToArray();
        }
        public static byte[] Rear(string effect, string color, int brightness, int speed) {
            if (!new[]{"Static","Breathing","Loop","Cover","Rhythm","Beat"}.Contains(effect) || brightness < 0 || brightness > 100 || speed < 1 || speed > 9) throw new ArgumentException("Invalid rear packet.");
            byte[] rgb = Color(color), packet = new byte[17];
            packet[0] = 0x34; packet[1] = 0x0e; packet[2] = (byte)(Array.IndexOf(new[]{"Static","Breathing","Rhythm","Beat","Loop","Cover"},effect)+1);
            packet[3] = rgb[0]; packet[5] = rgb[1]; packet[7] = rgb[2];
            packet[9] = (byte)speed; packet[10] = RearLevel(brightness);
            return packet; // OEM PARAMS uses zero for the final byte, not a guessed checksum.
        }
        internal static byte RearLevel(int brightness){return (byte)(brightness==0?0:Math.Max(1,brightness*44/100));}
    }
    public sealed class Identity {
        public string Manufacturer, Model, Bios;
        public bool Supported { get { return (Manufacturer??"").IndexOf("INFINIX", StringComparison.OrdinalIgnoreCase) >= 0 && string.Equals(Model,"GL613",StringComparison.OrdinalIgnoreCase) && Bios == "1.00"; } }
        static readonly object identityGate=new object();static Identity cached;
        public static Identity Read(){lock(identityGate){if(cached==null)cached=ReadCore();return new Identity{Manufacturer=cached.Manufacturer,Model=cached.Model,Bios=cached.Bios};}}
        static Identity ReadCore() {
            using (var systems = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
            using (var result = systems.Get())
            using (var bios = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion FROM Win32_BIOS"))
            using (var versions = bios.Get()) {
                var s = result.Cast<ManagementObject>().First(); var b = versions.Cast<ManagementObject>().First();
                return new Identity { Manufacturer = Convert.ToString(s["Manufacturer"]).Trim(), Model = Convert.ToString(s["Model"]).Trim(), Bios = Convert.ToString(b["SMBIOSBIOSVersion"]).Trim() };
            }
        }
    }
    public sealed class NativeDevices : IDisposable {
        OemProtocol oem;KeyboardDevice keyboard;
        public OemProtocol Oem{get{return oem??(oem=new OemProtocol());}}
        public KeyboardDevice Keyboard{get{return keyboard??(keyboard=new KeyboardDevice());}}
        public void Dispose(){if(keyboard!=null){keyboard.Dispose();keyboard=null;}if(oem!=null){oem.Dispose();oem=null;}}
    }
    public static class Hardware {
        static uint Telemetry(Func<uint> read){using(var lease=new HardwareLease()){if(!lease.Acquire(300))throw new IOException("Device busy; reading deferred.");try{return read();}finally{lease.Release();}}}
        static readonly object conflictLock=new object();static readonly ConflictCache pythonCache=new ConflictCache();
        static ConflictCheckResult cachedConflict;static long cachedConflictAtMs;
        public static string Base { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string OemDirectory { get { return Path.GetFullPath(Path.Combine(Base, "..", "Official_ControlCenter")); } }
        public static Func<string> ConflictProbe = null;
        public static readonly string[] RecognizedConflictProcesses = new[] {
            "controlcenter",
            "infinixgttoolkit",
            "infinix toolkit",
            "infinixtoolkit",
            "infinixtoolkitfast"
        };
        public struct ConflictCheckResult {
            public bool HasConflict;
            public string ProcessName;
            public string Message;
        }
        public static ConflictCheckResult CheckConflict() {
            if (ConflictProbe != null) {
                string probe = ConflictProbe();
                if (!string.IsNullOrEmpty(probe)) return new ConflictCheckResult { HasConflict = true, ProcessName = "Probe", Message = probe };
                return new ConflictCheckResult { HasConflict = false, ProcessName = "", Message = "" };
            }
            lock(conflictLock){
                long now=Environment.TickCount&0x7fffffff;
                if(cachedConflictAtMs!=0&&unchecked((uint)(now-cachedConflictAtMs))<1000)return cachedConflict;
                cachedConflict=CheckConflictCore();
                cachedConflictAtMs=now==0?1:now;
                return cachedConflict;
            }
        }
        public static string Conflict() {
            return CheckConflict().Message ?? "";
        }
        static ConflictCheckResult CheckConflictCore(){
            var python=new List<string>();
            foreach (var p in Process.GetProcesses()) {
                using (p) {
                    string name;
                    try { name = p.ProcessName.Trim().ToLowerInvariant(); } catch (InvalidOperationException) { continue; }
                    if (RecognizedConflictProcesses.Contains(name)) {
                        return new ConflictCheckResult {
                            HasConflict = true,
                            ProcessName = p.ProcessName,
                            Message = p.ProcessName + " is running. Close it from its tray before using hardware controls, then Refresh."
                        };
                    }
                    if(name=="python"||name=="pythonw"){try{python.Add(p.Id+":"+p.StartTime.ToUniversalTime().Ticks);}catch{}}
                }
            }
            string pythonMsg = pythonCache.Check(python,()=>{
                try{
                    using (var q = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE Name = 'python.exe' OR Name = 'pythonw.exe'"))
                    using (var rows = q.Get()) {
                        foreach (ManagementObject row in rows) {
                            string command = Convert.ToString(row["CommandLine"]).ToLowerInvariant();
                            if (command.Contains("infinix_toolkit.py") || command.Contains("infinix_backlight.py")) return "The old Python toolkit is running. Close it before using hardware controls.";
                        }
                    }
                }catch{}
                return "";
            });
            if (!string.IsNullOrEmpty(pythonMsg)) {
                return new ConflictCheckResult { HasConflict = true, ProcessName = "python", Message = pythonMsg };
            }
            return new ConflictCheckResult { HasConflict = false, ProcessName = "", Message = "" };
        }
        static object Oem() {
            return new OemProtocol();
        }
        static uint Call(object oem, string method, params object[] args) {
            try { return Convert.ToUInt32(oem.GetType().GetMethod(method).Invoke(oem, args)); }
            catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
        }
        static string Temperature(uint raw) { return raw >= 1 && raw <= 125 ? raw + " °C" : "Unavailable"; }
        public static Reply Execute(Request r,NativeDevices reuse=null) {
            Protocol.Validate(r);
            if(r.Action=="device-info")return DeviceInformation.Read();
            if(r.Action=="screen-brightness")return DisplayBrightness.Change(r.Step);
            Identity id = Identity.Read();
            var answer = new Reply { Ok = true, Message = "Device checked. Settings change only when you press Apply." };
            answer.Data["device"] = id.Manufacturer + " " + id.Model;
            answer.Data["bios"] = id.Bios;
            answer.Data["supported"] = id.Supported.ToString();
            string conflict = Conflict(); answer.Data["conflict"] = conflict;
            answer.Data["transport"] = "Native OEM ACPI/WMI provider; no ControlCenter DLL required";
            if (r.Action == "probe") return answer;
            if (!id.Supported) throw new InvalidOperationException("Native controls currently support INFINIX GL613 BIOS 1.00. Detected: " + id.Model + ", " + id.Bios + ". Use the official app for this firmware.");
            if (conflict.Length > 0) throw new InvalidOperationException(conflict);
            if(r.Action=="keyboard-animation")return KeyboardAnimation.Run(r);
            if(reuse!=null)return ExecuteDevice(r,answer,reuse);
            using(var owned=new NativeDevices())return ExecuteDevice(r,answer,owned);
        }
        static Reply ExecuteDevice(Request r,Reply answer,NativeDevices devices){
            // One worker owns all transports. The original app does not honour our mutex,
            // so ownership is also checked immediately before each action.
            if(r.Action=="lighting-power"){
                uint gates=devices.Oem.Read(0x5e);
                answer.Data["keyboard-power"]=(gates&1)==0?"On":"Off";
                answer.Data["rear-power"]=(gates&2)==0?"On":"Off";
                return answer;
            }
            if (r.Action == "keyboard") {
                if(ExtraEffects.Contains(r.Effect))throw new ArgumentException("Extra effects require the keyboard animation worker.");
                using(var ownership=new HardwareLease(@"Global\GTBookStableKeyboard")){
                if(!ownership.Acquire(0))throw new IOException("Stop the active Extra animation before sending a native keyboard command.");
                devices.Oem.KeyLight(r.Brightness>0);
                foreach(var packet in Protocol.NativeKeyboardPackets(r))devices.Keyboard.Send(packet);
                answer.Message = "Keyboard command sent • " + r.Effect + ", " + r.Brightness + "% (visual confirmation needed).";
                return answer;
                }
            }
            var native=devices.Oem;{
            object oem=native;
            if (r.Action == "mode") {
                var modeReply=PerformanceModes.ApplyModeWithCooling(native,r.Mode,r.RestoreAutoCooling,Thread.Sleep,Store.Log);
                answer.Ok=modeReply.Ok;
                answer.Message=modeReply.Message;
                foreach(var kv in modeReply.Data)answer.Data[kv.Key]=kv.Value;
            } else if (r.Action == "auto" || r.Action=="fan") {
                bool enabled=r.Action=="fan" && r.Enabled;
                Call(oem, "SetFanFullMode", enabled);bool matched=false;
                for(int attempt=0;attempt<8;attempt++){if(attempt>0)Thread.Sleep(100);if(Call(oem,"GetFanFullMode")== (enabled?1u:0u)){matched=true;break;}}
                if (!matched) throw new IOException("Firmware did not confirm cooling mode.");
                answer.Message = enabled?"Fan Max confirmed.":"Automatic firmware cooling confirmed.";
                answer.Data["cooling"]=enabled?"Full fan override":"Firmware auto";
            } else if(r.Action=="usb") {
                var usb=UsbCharging.Apply(native,r.Enabled,Thread.Sleep);answer.Message=usb.Message;answer.Data["usb"]=usb.Data["usb"];
            } else if(r.Action=="gpu") {
                var gpu=GpuModes.Apply(native,r.Mode,Thread.Sleep);answer.Message=gpu.Message;foreach(var item in gpu.Data)answer.Data[item.Key]=item.Value;
            } else if (r.Action == "rear" || r.Action == "rear-off") {
                using(var ownership=new HardwareLease(@"Global\GTBookStableRear")){
                    if(!ownership.Acquire(0))throw new IOException("Stop music sync before changing rear lighting.");
                    if (r.Action == "rear-off"||r.Brightness==0) {
                        RearLighting.Power(false,enabled=>native.BackLight(enabled),()=>native.getLight2()==0,Thread.Sleep);
                        answer.Data["rear-power"]="Off";
                        answer.Message = "Rear power gate confirmed off.";
                    } else {
                        // Open only the reviewed UART before enabling its power gate.
                        using(var rear=new RearDevice(RearDevice.FindPort())){
                            byte[] frame=RearLighting.Frame(r,r.Effect=="Default"?(int)native.GetPerformanceMode():0);
                            RearLighting.Power(true,enabled=>native.BackLight(enabled),()=>native.getLight2()==0,Thread.Sleep);
                            rear.Send(frame);
                        }
                        answer.Data["rear-power"]="On";
                        answer.Message = "Rear command sent • " + r.Effect + " (visual confirmation needed).";
                    }
                }
                return answer;
            } else if(r.Action=="rear-music") {
                if(r.Brightness==0)throw new ArgumentException("Use rear-off for zero brightness.");
                if(!KeyboardAnimation.OwnerAlive(r.OwnerProcessId,r.OwnerStartedTicks))throw new IOException("The music owner is no longer running.");
                string port=RearDevice.FindPort();
                using(var ownership=new HardwareLease(@"Global\GTBookStableRear")){
                if(!ownership.Acquire(0))throw new IOException("Another rear-light controller is active.");
                using(var rear=new RearDevice(port))
                using(var meter=new AudioMeter())
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,RearMusic.ReadyName))
                using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\GTBookMusicStop")) {
                    if(stop.WaitOne(0)||!KeyboardAnimation.OwnerAlive(r.OwnerProcessId,r.OwnerStartedTicks))throw new IOException("Music sync cancelled before starting.");
                    using(var lease=new HardwareLease()){if(!lease.Acquire(3000))throw new IOException("Another hardware command is busy.");RearLighting.Power(true,enabled=>native.BackLight(enabled),()=>native.getLight2()==0,Thread.Sleep);}
                    try {
                        int checks=0;bool alive=true;
                        RearMusic.Stream(()=>stop.WaitOne(0),()=>{
                            if(checks++%20==0){alive=KeyboardAnimation.OwnerAlive(r.OwnerProcessId,r.OwnerStartedTicks);if(Conflict().Length>0)throw new IOException("Another control utility started; music stopped.");}
                            return alive;
                        },()=>meter.Peak(),peak=>{
                            byte[] frame=RearLighting.Frame(r);frame[12]=peak;frame[15]=peak;rear.Send(frame);
                        },()=>ready.Set(),()=>stop.WaitOne(50));
                    } finally {rear.Send(Protocol.Rear("Static",r.Colors[0],r.Brightness,1));}
                }
                answer.Message="Music sync stopped; static rear colour restored.";return answer;
                }
            }
            if(r.Action!="refresh")return answer;
            uint mode = Telemetry(()=>Call(oem, "GetPerformanceMode"));
            answer.Data["mode"] = mode <= 3 ? new[] { "Quiet", "Balanced", "Performance", "OEM mode 3" }[mode] : "Unknown (" + mode + ")";
            answer.Data["cpu"] = Temperature(Telemetry(()=>Call(oem, "GetCPUTem")));
            answer.Data["cooling"] = Telemetry(()=>Call(oem, "GetFanFullMode")) == 0 ? "Firmware auto" : "Full fan override";
            foreach(var field in new[]{"gpu","cpu-fan","gpu-fan","usb","gpu-mode"}) {
                try { uint v=Telemetry(()=>Call(oem,field=="gpu"?"GetGPUTem":field=="cpu-fan"?"GetCPUFan":field=="gpu-fan"?"GetGPUFan":field=="usb"?"GetUSBCharging":"GetGPUMode"));
                    if(field=="gpu-mode"){
                        if(v<1||v>3){int pnp=GpuModes.DetectPnpMode();if(pnp>=1&&pnp<=3)v=(uint)pnp;}
                        answer.Data[field]=GpuModes.Name(v);
                        if(v>=1&&v<=3)answer.Data["gpu-raw"]=v.ToString();
                    }else if(field=="gpu"){
                        if(v>=1&&v<=125){
                            answer.Data["gpu"]=v+" °C";
                            answer.Data["gpu-status"]="Ok";
                        }else if(v==0){
                            answer.Data["gpu"]="0 °C";
                            answer.Data["gpu-status"]="Asleep";
                        }else{
                            answer.Data["gpu"]="Unavailable";
                            answer.Data["gpu-status"]="Unknown";
                        }
                    }else{
                        answer.Data[field]=field.EndsWith("fan")?(v*100)+" RPM":field=="usb"?(v==1?"On":"Off"):GpuModes.Name(v);
                    }
                } catch(Exception e){
                    if(field=="gpu-mode"){
                        int pnp=GpuModes.DetectPnpMode();
                        if(pnp>=1&&pnp<=3){
                            answer.Data[field]=GpuModes.Name((uint)pnp);
                            answer.Data["gpu-raw"]=pnp.ToString();
                        }else answer.Data[field]="Unavailable: "+e.Message;
                    }else if(field=="gpu"){
                        string msg=e.Message??"";
                        if(msg.IndexOf("busy",StringComparison.OrdinalIgnoreCase)>=0){
                            answer.Data["gpu-status"]="Busy";
                            answer.Data["gpu"]="Unavailable: Device busy; reading deferred.";
                        }else if(e is UnauthorizedAccessException||msg.IndexOf("access",StringComparison.OrdinalIgnoreCase)>=0||msg.IndexOf("denied",StringComparison.OrdinalIgnoreCase)>=0){
                            answer.Data["gpu-status"]="AccessDenied";
                            answer.Data["gpu"]="Unavailable: Access denied.";
                        }else if(msg.IndexOf("sleep",StringComparison.OrdinalIgnoreCase)>=0||msg.IndexOf("d3",StringComparison.OrdinalIgnoreCase)>=0){
                            answer.Data["gpu-status"]="Asleep";
                            answer.Data["gpu"]="Unavailable: Asleep";
                        }else{
                            answer.Data["gpu-status"]="Error";
                            answer.Data["gpu"]="Unavailable: "+msg;
                        }
                    }else answer.Data[field]="Unavailable: "+e.Message;
                }
            }
            try{answer.Data["rear-power"]=Telemetry(()=>Call(oem,"getLight2"))==0?"On":"Off";}catch(Exception e){answer.Data["rear-power-read-error"]=e.Message;}
            if (r.Action == "refresh") answer.Message = "Hardware refreshed • " + DateTime.Now.ToString("HH:mm:ss");
            return answer;
            }
        }
    }
    public static class WorkerClient {
        internal const string MissingWorkerReply="worker-exited-without-reply";
        static readonly Lazy<BrightnessBroker> brightness=new Lazy<BrightnessBroker>(()=>new BrightnessBroker(true));
        static readonly Lazy<NativeKeyboardBroker> keyboard=new Lazy<NativeKeyboardBroker>(()=>new NativeKeyboardBroker());
        public static Reply WarmUpBrightness(){return brightness.Value.WarmUp();}
        public static void DisposeShared(){if(brightness.IsValueCreated)brightness.Value.Dispose();if(keyboard.IsValueCreated)keyboard.Value.Dispose();}
        public static Reply Run(Request request, int timeout = 12000, WaitHandle stop = null) {
            try {if(request.Action=="screen-brightness"){Protocol.Validate(request);return brightness.Value.Run(request.Step);}if(NativeKeyboardBroker.Supports(request))return keyboard.Value.Run(request);return RunCore(request,timeout,stop);}catch(Exception e){return Reply.Fail("Hardware helper could not complete: "+e.Message);}
        }
        static Reply RunCore(Request request, int timeout, WaitHandle stop) {
            string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(request)));
            var start = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--worker " + encoded) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using (var process = AppResourceMeter.Track(Process.Start(start))) {
                var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
                bool exited;
                if(stop==null)exited=process.WaitForExit(timeout);
                else {while(!process.WaitForExit(100) && !stop.WaitOne(0)){} exited=process.HasExited || process.WaitForExit(4000);}
                if (!exited) {
                    process.Kill(); process.WaitForExit();
                    return Reply.Fail("Hardware timed out. A command may have partially applied; Refresh before retrying.");
                }
                string json = output.Result;
                try {
                    var reply=new JavaScriptSerializer().Deserialize<Reply>(json);
                    if(reply!=null)return reply;
                    string diagnostic=errors.Result.Trim();
                    var failure=Reply.Fail("Hardware worker exited without replying (exit code "+process.ExitCode+")."+
                        (diagnostic.Length==0?"":" "+diagnostic));
                    failure.Data[MissingWorkerReply]=process.ExitCode.ToString();
                    return failure;
                }
                catch { return Reply.Fail("Hardware worker failed: " + errors.Result + " " + json); }
            }
        }
    }
}


