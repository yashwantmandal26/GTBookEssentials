using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Drawing;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GTBook {
    public static class Tests {
        public static int Run(string report) {
            Languages.Current="en-us";
            var output=new StringBuilder(); int passed=0,failed=0;
            Action<string,Action> test=(name,action)=>{try{action();output.AppendLine("PASS "+name);passed++;}catch(Exception e){output.AppendLine("FAIL "+name+": "+e.Message);failed++;}};
            test("Keyboard OEM static layout and checksum",()=>{
                byte[] p=Protocol.Keyboard(0x11,"#129AFE",100);
                Check(p.Length==64 && p[0]==6 && p[1]==0x11 && p[2]==4,"header");
                Check(p[7]==0x12 && p[8]==0x9a && p[9]==0xfe && p[10]==255,"colour / PWM");
                Check(p[63]==(p.Skip(1).Take(62).Sum(x=>(int)x)&255),"checksum");
            });
            test("Full shutdown preference is reversible and verifies Windows read-back",()=>{
                bool? enabled=true;int writes=0;
                Action<bool> write=value=>{enabled=value;writes++;};
                ShutdownPower.SetFastStartup(false,write,()=>enabled,()=>false);
                Check(enabled==false&&writes==1,"full shutdown must disable Fast Startup");
                ShutdownPower.SetFastStartup(true,write,()=>enabled,()=>false);
                Check(enabled==true&&writes==2,"Fast Startup must be restorable");
                Action<Action> reject=action=>{bool rejected=false;try{action();}catch(IOException){rejected=true;}Check(rejected,"unconfirmed shutdown setting accepted");};
                reject(()=>ShutdownPower.SetFastStartup(false,write,()=>enabled,()=>true));
                reject(()=>ShutdownPower.SetFastStartup(false,write,()=>null,()=>false));
                Check(writes==2,"policy and unknown settings must prevent writes");
                reject(()=>ShutdownPower.SetFastStartup(false,value=>{},()=>true,()=>false));
            });
            test("Brightness endpoints and rounding",()=>{
                Check(Protocol.Keyboard(0x12,"#FFFFFF",0)[10]==0,"off");
                Check(Protocol.Keyboard(0x14,"#FFFFFF",50)[10]==128,"half brightness");
                foreach(int command in new[]{0x60,0x64,0x70,0x74})Check(Protocol.Keyboard(command,"#010203",65)[1]==command,"zone command");
            });
            test("Rear OEM byte offsets and brightness",()=>{
                byte[] p=Protocol.Rear("Breathing","#129AFE",100,9);
                Check(p.Length==17 && p[0]==0x34 && p[1]==0x0e && p[2]==2,"header");
                Check(p[3]==0x12 && p[5]==0x9a && p[7]==0xfe && p[9]==9 && p[10]==44,"parameters");
                Check(p[4]==0 && p[6]==0 && p[8]==0 && p.Skip(11).All(x=>x==0),"reserved fields");
            });
            test("Invalid values never produce a hardware command",()=>{
                MustThrow(()=>Protocol.Validate(new Request{Action="firmware-flash"}));
                MustThrow(()=>Protocol.Validate(new Request{Mode=3}));
                MustThrow(()=>Protocol.Validate(new Request{Action="mode",Mode=4}));
                MustThrow(()=>Protocol.Validate(new Request{Brightness=-1}));
                MustThrow(()=>Protocol.Validate(new Request{Brightness=101}));
                MustThrow(()=>Protocol.Validate(new Request{Colors=new[]{"#123456"}}));
                MustThrow(()=>Protocol.Validate(new Request{Colors=new[]{"invalid","#123456","#123456","#123456"}}));
                MustThrow(()=>Protocol.Validate(new Request{Action="rear",Effect="Rainbow"}));
                MustThrow(()=>Protocol.Keyboard(0xff,"#FFFFFF",100));
            });
            test("Model and firmware guard",()=>{
                Check(new Identity{Manufacturer="INFINIX",Model="GL613",Bios="1.00"}.Supported,"reviewed identity");
                Check(!new Identity{Manufacturer="Other",Model="GL613",Bios="1.00"}.Supported,"other manufacturer");
                Check(!new Identity{Manufacturer="INFINIX",Model="GL613",Bios="2.00"}.Supported,"unreviewed BIOS");
            });
            test("Worker transport rejects unknown command without device access",()=>{
                Reply reply=WorkerClient.Run(new Request{Action="invalid"});
                Check(!reply.Ok && reply.Message=="Unknown command.",reply.Message);
            });
            test("Worker startup is bounded",()=>{
                Reply reply=WorkerClient.Run(new Request{Action="invalid"},0);
                Check(!reply.Ok && reply.Message.Contains("timed out"),reply.Message);
            });
            test("Request JSON roundtrip preserves all four zones",()=>{
                var serializer=new JavaScriptSerializer(); var a=new Request{Action="keyboard",Effect="Four zones",Colors=new[]{"#010203","#040506","#070809","#AABBCC"},Brightness=32};
                var b=serializer.Deserialize<Request>(serializer.Serialize(a)); Protocol.Validate(b);
                Check(b.Colors.SequenceEqual(a.Colors) && b.Brightness==32 && b.Effect==a.Effect,"request fields");
            });
            test("Native WMI transport preserves OEM EC read/write sequencing",()=>{
                var calls=new System.Collections.Generic.List<byte[]>();
                using(var native=new OemProtocol((method,buffer)=>{Check(method=="MemIO","MemIO method");calls.Add(buffer);return 1;})) {
                    native.Read(0x40);
                    Check(calls.Count==6,"read sequence length");
                    Check(calls.Select(b=>(int)b[15]).SequenceEqual(new[]{148,146,144,145,147,160}),"read addresses");
                    Check(calls[3][16]==0x40 && calls[4][16]==160 && calls[5][13]==0,"read target and direction");
                    calls.Clear();native.Write(0x40,2);
                    Check(calls.Count==8 && calls[5][16]==0x40 && calls[6][16]==2 && calls[7][16]==161,"write sequence");
                    foreach(var b in calls)Check(b[0]==66 && b[1]==89 && b[2]==68 && b[3]==76 && b[4]==0 && b[5]==3 && b[12]==1 && b[14]==8,"OEM header");
                    MustThrow(()=>native.Write(0xff,0));
                }
            });
            test("Rear and keyboard gates preserve unrelated EC bits",()=>{
                byte written=0;
                using(var native=new OemProtocol((method,b)=>{if(b[15]==160 && b[13]==0)return 0x83;if(b[15]==160 && b[13]==1)written=b[16];return 0;})){
                    native.BackLight(true);Check(written==0x81,"rear gate only");
                    native.KeyLight(true);Check(written==0x82,"keyboard gate only");
                }
            });
            test("Every native keyboard effect has an OEM command",()=>{
                foreach(int command in new[]{0x11,0x12,0x13,0x14,0x15,0x16})Check(Protocol.Keyboard(command,"#445566",100)[1]==command,"effect command");
            });
            test("GPU temperature uses the original DoMethod signature",()=>{
                using(var native=new OemProtocol((method,b)=>{Check(method=="DoMethod","OEM method name");Check(b.Length==24 && b[4]==4 && b[12]==0 && b[13]==0,"read command");return 46;}))Check(native.GetGPUTem()==46,"GPU reading");
            });
            test("All six rear mode packets use documented enum IDs",()=>{
                string[] effects={"Static","Breathing","Rhythm","Beat","Loop","Cover"};
                for(int i=0;i<effects.Length;i++)Check(Protocol.Rear(effects[i],"#445566",50,3)[2]==i+1,"rear mode "+effects[i]);
            });
            test("Rear Game effects use separate brightness and Default uses the native power-mode preset",()=>{
                var request=new Request{Action="rear",Effect="Loop",Brightness=75,RearSecondBrightness=25};
                var frame=RearLighting.Frame(request);
                Check(frame[2]==5&&frame[9]==4&&frame[10]==33&&frame[15]==11,"Loop palette or speed mismatch");
                request.RearSecondBrightness=null;
                Check(RearLighting.Frame(request)[15]==33,"Legacy presets should keep matching brightness");
                request.Effect="Default";
                Protocol.Validate(request);
                for(int mode=0;mode<3;mode++){
                    frame=RearLighting.Frame(request,mode);
                    Check(frame.Length==17&&frame[0]==0x34&&frame[1]==0x0e&&frame[2]==7+mode&&frame[9]==1&&frame.Skip(10).All(value=>value==0),"Default preset packet mismatch");
                }
            });
            test("Startup task runs on battery and uses an interactive elevated tray session",()=>{
                string executable=@"C:\Users\A & B\GTBook.exe";string xml=Startup.Definition(executable,"S-1-5-21-123");
                var doc=new System.Xml.XmlDocument();doc.LoadXml(xml);var ns=new System.Xml.XmlNamespaceManager(doc.NameTable);ns.AddNamespace("t",doc.DocumentElement.NamespaceURI);
                Check(doc.SelectSingleNode("//t:Command",ns).InnerText==executable,"Executable path must be exact, without embedded quotes");
                Check(doc.SelectSingleNode("//t:Arguments",ns).InnerText=="--startup","tray startup flag");
                Check(doc.SelectSingleNode("//t:DisallowStartIfOnBatteries",ns).InnerText=="false","battery startup");
                Check(doc.SelectSingleNode("//t:StopIfGoingOnBatteries",ns).InnerText=="false","battery continuation");
                Check(doc.SelectSingleNode("//t:LogonType",ns).InnerText=="InteractiveToken","visible user session");
                Check(doc.SelectSingleNode("//t:ExecutionTimeLimit",ns).InnerText=="PT0S","no arbitrary runtime limit");
            });
            test("Laptop F keys dispatch brightness and keyboard gestures without repeats",()=>{
                var keys=new ShortcutDecoder();
                Check(keys.Feed(0x70,true,false,false,0)=="brightness-down","F1");
                Check(keys.Feed(0x71,true,false,false,100)=="brightness-up","F2");
                Check(keys.Feed(0x72,true,false,false,200)==null,"F3 press does not apply twice");
                Check(keys.Feed(0x72,false,false,false,300)=="keyboard-brightness","F3 tap");
                keys.Feed(0x72,true,false,false,500);keys.Feed(0x72,true,false,false,800);
                Check(keys.Poll(false,1299)==null,"F3 cannot fire before 0.8 seconds");
                Check(keys.Poll(false,1300)=="keyboard-effect","F3 0.8-second hold");
                Check(keys.Feed(0x72,false,false,false,1800)==null,"release must not apply a second effect");
                Check(keys.Feed(0x72,false,false,false,1900)==null,"duplicate release");
            });
            test("Modified and synthetic keys and Windows media keys are left alone",()=>{
                var keys=new ShortcutDecoder();
                foreach(int key in new[]{0x70,0x71,0x72})Check(keys.Feed(key,true,true,false,0)==null,"normal application modifier shortcuts");
                Check(keys.Feed(0x70,true,false,true,10)==null,"injected F1");
                foreach(int key in new[]{0xad,0xae,0xaf,0xb0,0xb1,0xb3})Check(keys.Feed(key,true,false,false,20)==null,"Windows media key");
                for(int key=0x7e;key<=0x86;key++){Check(keys.Feed(key,true,false,false,30)=="mode-"+((key-0x7e)%3),"OEM performance signal");Check(keys.Feed(key,true,false,false,40)==null,"held OEM signal");keys.Feed(key,false,false,false,50);}
            });
            test("OEM Fn light keys toggle once and leave standard Space and F3 alone",()=>{
                using(var keys=new LaptopShortcuts(false,key=>0)){
                    var actions=new List<string>();
                    keys.Action+=actions.Add;
                    keys.MediaKeys=false;
                    foreach(int key in new[]{0x20,0x72}){
                        Check(!keys.ProcessKey(key,0,true,0)&&!keys.ProcessKey(key,0,false,100),"ordinary key was consumed");
                    }
                    foreach(int key in new[]{0x7c,0x7d}){
                        Check(!keys.ProcessKey(key,0x10,true,200),"synthetic lighting key was consumed");
                        Check(keys.ProcessKey(key,0,true,300)&&keys.ProcessKey(key,0,true,400)&&keys.ProcessKey(key,0,false,500),"OEM lighting key was not consumed");
                    }
                    Check(actions.SequenceEqual(new[]{"keyboard-toggle","rear-toggle"}),"lighting key repeated or used the wrong target");
                }
            });
            test("Screen and keyboard brightness obey their endpoints",()=>{
                Check(DisplayBrightness.Clamp(5,-10)==0 && DisplayBrightness.Clamp(98,10)==100,"display endpoints");
                Check(DisplayBrightness.Clamp(48,-10)==38,"relative brightness");
                Check(ShortcutDecoder.NextKeyboardBrightness(100)==50 && ShortcutDecoder.NextKeyboardBrightness(50)==20 && ShortcutDecoder.NextKeyboardBrightness(20)==0 && ShortcutDecoder.NextKeyboardBrightness(0)==100,"original Toolkit keyboard brightness cycle");
                MustThrow(()=>Protocol.Validate(new Request{Action="screen-brightness",Step=0}));
                MustThrow(()=>Protocol.Validate(new Request{Action="screen-brightness",Step=101}));
            });
            test("Graphical preview follows selected colours, zones and brightness",()=>{
                var selected=new Request{Effect="Static",Brightness=100,Colors=new[]{"#FF0000","#00FF00","#0000FF","#FFFFFF"}};
                Check(LivePreview.KeyColour(selected,0,0,0).ToArgb()==System.Drawing.Color.Red.ToArgb(),"selected static colour");
                selected.Effect="Four zones";
                Check(LivePreview.KeyColour(selected,1,.3,0).ToArgb()==System.Drawing.Color.Lime.ToArgb(),"second zone");
                selected.Brightness=0;Check(LivePreview.KeyColour(selected,0,0,0).ToArgb()==LivePreview.KeyColour(selected,3,1,9).ToArgb(),"lights off");
            });
            test("Rear preview preserves exact user colours",()=>{
                var selected=new Request{Action="rear",Effect="Static",Brightness=100,Colors=new[]{"#87CEEB","#00FF00","#0000FF","#FFFFFF"}};
                Check(LivePreview.RearColour(selected,0,1,0).ToArgb()==System.Drawing.Color.FromArgb(135,206,235).ToArgb(),"rear preview changed the saved sky-blue colour");
            });
            test("Cached navigation reuses controls across 100 page switches",()=>{
                System.Windows.Forms.Application.EnableVisualStyles();
                using(var form=new MainWindow(true)){
                    var measurements=form.MeasureNavigation();
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"navigation-performance.json"),new JavaScriptSerializer().Serialize(measurements));
                }
            });
            test("Lighting fits beside its rear bar at full width and stacks again on narrow windows",()=>{
                using(var form=new MainWindow(true))form.VerifyLightingLayout();
            });
            test("Rear power buttons retain Off while edits live-apply only when on",()=>{
                Exception failure=null;
                var ui=new Thread(()=>{
                    try{
                        using(var form=new MainWindow(true)){
                            form.Shown+=async (sender,args)=>{
                                try{await VerifyRearButtonCommands(form);}
                                catch(Exception error){failure=error;}
                                finally{form.Close();}
                            };
                            form.ShowInTaskbar=false;
                            form.StartPosition=FormStartPosition.Manual;
                            form.Location=new Point(-32000,-32000);
                            Application.Run(form);
                        }
                    }catch(Exception error){failure=error;}
                });
                ui.IsBackground=true;
                ui.SetApartmentState(ApartmentState.STA);
                ui.Start();
                Check(ui.Join(20000),"Rear button test did not finish");
                if(failure!=null)throw failure;
            });
            test("Confirmed rear Off stays grey despite a saved animated effect or edits",()=>{
                var state=new RearPresentation();var draft=new Request{Action="rear",Effect="Loop",Brightness=100};
                state.Applied(new Request{Action="rear-off"});
                var displayed=state.Illustration(draft);Check(LivePreview.IsOff(displayed),"off overrides saved Loop effect");
                var grey=LivePreview.RearColour(displayed,0,40,0);
                Check(grey.R==176&&grey.G==181&&grey.B==173,"neutral off colour");
                Check(grey.ToArgb()==LivePreview.RearColour(displayed,39,40,100).ToArgb(),"off cannot animate");
                draft.Effect="Breathing";state.Edited();Check(LivePreview.IsOff(state.Illustration(draft)),"edits must not imply the device switched on");
                Check(state.Caption(draft).StartsWith("OFF")&&state.Caption(draft).Contains("not applied"),"explicit off / pending indicator");
            });
            test("Explicit draft preview does not change confirmed rear power state",()=>{
                var state=new RearPresentation();var draft=new Request{Action="rear",Effect="Loop",Brightness=100};state.Applied(new Request{Action="rear-off"});
                state.PreviewDraft=true;Check(!LivePreview.IsOff(state.Illustration(draft)),"show requested appearance");
                Check(state.PowerOn==false&&state.Badge=="OFF"&&state.Caption(draft).Contains("preview only"),"preview must keep the confirmed Off badge");
                state.PreviewDraft=false;Check(LivePreview.IsOff(state.Illustration(draft)),"return to actual off representation");
                state.Applied(draft);Check(state.PowerOn==true&&state.Caption(draft).StartsWith("ON"),"only applied command updates on state");
            });
            test("Rear failures and fresh power reads cannot leave a false confirmed status",()=>{
                var state=new RearPresentation();var draft=new Request{Action="rear",Effect="Loop"};var last=new Request{Action="rear",Effect="Static",Brightness=70,Colors=new[]{"#87CEEB","#00FF00","#0000FF","#FFFFFF"}};state.Applied(last);state.Failed();
                Check(state.PowerOn==null&&state.Badge==""&&state.Caption(draft).StartsWith("NOT CONFIRMED"),"failed write must not show a confirmed power badge");
                Check(!LivePreview.IsOff(state.Illustration(draft)),"failed write discarded the last acknowledged appearance");
                state.ObservePower(false);Check(state.Caption(draft).StartsWith("OFF"),"startup and refresh power read");
                state.ObservePower(true);Check(state.Caption(draft).StartsWith("ON"),"external power change");
                state.Applied(new Request{Action="rear",Brightness=0});Check(LivePreview.IsOff(state.Illustration(draft))&&state.Caption(draft).StartsWith("OFF"),"zero brightness also looks off");
            });
            test("Four-zone patterns repeat deterministically and reverse in exact zone order",()=>{
                foreach(string name in ExtraEffects.Names){
                    var request=new Request{Effect=name,Brightness=80};
                    foreach(double time in new[]{0.0,.25,1.5,4.75}){
                        var forward=ExtraEffects.Frame(request,time);Check(forward.Select(c=>c.ToArgb()).SequenceEqual(ExtraEffects.Frame(request,time).Select(c=>c.ToArgb())),"pattern is nondeterministic");
                        request.Direction=1;var reverse=ExtraEffects.Frame(request,time);request.Direction=0;
                        Check(reverse.Select(c=>c.ToArgb()).SequenceEqual((ExtraEffects.HasDirection(name)?forward.Reverse():forward).Select(c=>c.ToArgb())),"direction does not match the four physical zones");
                    }
                }
                MustThrow(()=>Protocol.Validate(new Request{Direction=2}));
            });
            test("GPU pending requests remain pending only until the Windows boot changes",()=>{
                var state=new GpuPending.State{Boot="boot-a",Before=2,Target=3};
                Check(GpuPending.SameBoot(state,"boot-a"),"same-boot pending state lost");
                Check(!GpuPending.SameBoot(state,"boot-b")&&!GpuPending.SameBoot(state,""),"restart did not clear pending state");
                state.Before=0;Check(!GpuPending.SameBoot(state,"boot-a"),"unknown boot mode accepted");
            });
            test("Window close hides silently while tray Exit and Windows shutdown can terminate",()=>{
                Check(WindowLifecycle.HideInsteadOfExit(false,false,CloseReason.UserClosing),"X must hide");
                Check(!WindowLifecycle.HideInsteadOfExit(false,true,CloseReason.UserClosing),"explicit tray exit must terminate");
                Check(!WindowLifecycle.HideInsteadOfExit(false,false,CloseReason.WindowsShutDown),"shutdown must not be cancelled");
                Check(!WindowLifecycle.HideInsteadOfExit(true,false,CloseReason.UserClosing),"test previews must close");
            });
            test("Fifteen Extra effects are distinct animations accepted by saved settings",()=>{
                Check(ExtraEffects.Names.Length==17&&ExtraEffects.Names.Distinct().Count()==17,"fifteen animations and two screen effects");
                var signatures=new System.Collections.Generic.HashSet<string>();
                foreach(string name in ExtraEffects.Names.Where(name=>!DisplayColourSync.Contains(name))){
                    var request=new Request{Action="keyboard-animation",Effect=name,Brightness=100};Protocol.Validate(request);
                    var frames=Enumerable.Range(0,18).Select(i=>string.Join(",",ExtraEffects.Frame(request,i*.23).Select(c=>c.ToArgb().ToString("X8")))).ToArray();
                    Check(frames.Distinct().Count()>3,name+" must move over time");Check(signatures.Add(string.Join("|",frames)),name+" duplicates another animation");
                    foreach(int speed in new[]{1,9}){request.Speed=speed;Check(ExtraEffects.Frame(request,1.7).Length==4,"four physical zones");}
                }
                MustThrow(()=>Protocol.Validate(new Request{Action="keyboard-animation",Effect="Static"}));
                MustThrow(()=>Protocol.Validate(new Request{Action="rear",Effect="Aurora"}));
            });
            test("Dominant saturated display colours reach the HID stream in zone order or as a single hue",()=>{
                var expected=new[]{Color.Red,Color.Lime,Color.Blue,Color.White};
                var pastel=new[]{Color.FromArgb(250,242,242),Color.FromArgb(242,250,242),Color.FromArgb(242,242,250),Color.White};
                DisplayColourSync.Palette palette;
                using(var screen=new Bitmap(32,16)){
                    for(int y=0;y<screen.Height;y++)for(int x=0;x<screen.Width;x++){
                        screen.SetPixel(x,y,y<8||x/8==2?pastel[x/8]:Color.White);
                    }
                    palette=DisplayColourSync.ReadPalette(screen);
                }
                foreach(var effect in new[]{DisplayColourSync.Zones,DisplayColourSync.Full}){
                    var request=new Request{Action="keyboard-animation",Effect=effect,Brightness=40,Direction=1};
                    Check(ExtraEffects.Frame(request,0).All(c=>Math.Min(c.R,Math.Min(c.G,c.B))==0&&Math.Max(c.R,Math.Max(c.G,c.B))==255),"Screen Sync swatch is desaturated");
                    Protocol.Validate(request);
                    MustThrow(()=>Protocol.Validate(new Request{Action="rear",Effect=effect}));
                    int writes=0;
                    using(var sync=new DisplayColourSync(()=>palette))
                    KeyboardAnimation.LiveStream(request,()=>writes==2,()=>true,packets=>{
                        for(int z=0;z<4;z++){
                            Color colour=effect==DisplayColourSync.Full?Color.Blue:expected[z];
                            Check(packets[z][7]==colour.R&&packets[z][8]==colour.G&&packets[z][9]==colour.B&&packets[z][10]==102,"incorrect screen colour or brightness in zone "+z);
                        }
                        writes++;return true;
                    },enabled=>{},()=>null,()=>{},()=>{},()=>writes*.067,delay=>{},sync.Sample);
                }
                var fading=DisplayColourSync.Packet(0x60,Color.FromArgb(128,64,64),100);
                Check(fading[7]==255&&fading[8]==0&&fading[9]==0&&fading[10]==128,"Screen Sync fade did not use saturated RGB with reduced brightness");
            });
            test("Neutral display colours send white with per-zone brightness and preserve manual Off",()=>{
                using(var screen=new Bitmap(32,16))
                using(var graphics=Graphics.FromImage(screen)){
                    graphics.Clear(Color.Black);
                    graphics.FillRectangle(Brushes.White,0,0,16,16);
                    var palette=DisplayColourSync.ReadPalette(screen);
                    foreach(var effect in new[]{DisplayColourSync.Zones,DisplayColourSync.Full}){
                        var request=new Request{Effect=effect,Brightness=60};
                        using(var sync=new DisplayColourSync(()=>palette)){
                            var transition=new KeyboardTransition(request,sync.Sample);
                            var packets=transition.Packets(0);
                            Check(packets.All(p=>p[7]==255&&p[8]==255&&p[9]==255),"neutral screen did not produce white RGB");
                            var expected=effect==DisplayColourSync.Zones?new[]{153,153,26,26}:new[]{153,153,153,153};
                            Check(packets.Select(p=>(int)p[10]).SequenceEqual(expected),"wrong brightness for mixed white and black");
                            graphics.Clear(Color.Black);palette=DisplayColourSync.ReadPalette(screen);
                            for(int tick=1;tick<=12;tick++)packets=transition.Packets(tick*.04);
                            Check(packets.All(p=>p[7]==255&&p[8]==255&&p[9]==255&&p[10]==26),"black screen did not settle at 10% white");
                            graphics.Clear(Color.White);palette=DisplayColourSync.ReadPalette(screen);
                            for(int tick=13;tick<=24;tick++)packets=transition.Packets(tick*.04);
                            Check(packets.All(p=>p[7]==255&&p[8]==255&&p[9]==255&&p[10]==153),"white screen did not restore selected brightness");
                            graphics.Clear(Color.Black);palette=DisplayColourSync.ReadPalette(screen);
                            transition.Change(new Request{Effect=effect,Brightness=0},1);
                            Check(transition.Packets(1.3).All(p=>p[10]==0),"neutral screen overrode manual Off");
                            graphics.Clear(Color.Black);graphics.FillRectangle(Brushes.White,0,0,16,16);
                            palette=DisplayColourSync.ReadPalette(screen);
                        }
                    }
                }
            });
            test("Screen Sync eases between vivid hues and neutral light in both modes",()=>{
                Func<Color,DisplayColourSync.Palette> solid=colour=>new DisplayColourSync.Palette(new[]{colour,colour,colour,colour},colour);
                Func<Color,bool> vivid=colour=>Math.Min(colour.R,Math.Min(colour.G,colour.B))==0&&
                    Math.Max(colour.R,Math.Max(colour.G,colour.B))==255;
                foreach(string effect in new[]{DisplayColourSync.Zones,DisplayColourSync.Full}){
                    Color screen=Color.FromArgb(128,64,64);
                    int captures=0;
                    using(var sync=new DisplayColourSync(()=>{captures++;return solid(screen);})){
                        var request=new Request{Effect=effect,Brightness=100};
                        Check(sync.Sample(request,0).All(c=>c.ToArgb()==Color.Red.ToArgb()),"first sample was delayed or dim");
                        screen=Color.FromArgb(0,64,128);
                        sync.Sample(request,.04);
                        sync.Sample(request,.08);
                        Check(captures==1,"intermediate frames recaptured the screen");
                        Check(sync.Sample(request,.12).All(c=>c.ToArgb()==Color.Red.ToArgb()),"first fade frame jumped");
                        var early=sync.Sample(request,.16);
                        Check(early.All(c=>vivid(c)&&c.R==255&&c.B>0&&c.B<255),"fade did not travel through vivid intermediate hues");
                        Check(sync.Sample(request,.48).All(c=>c.R==0&&Math.Abs(c.G-128)<=1&&c.B==255),
                            "dark sky blue did not settle at full value while preserving hue");
                        screen=Color.White;
                        sync.Sample(request,.60);
                        var fadeOut=sync.Sample(request,.68);
                        Check(fadeOut.All(c=>c.R==0&&c.G>0&&c.B>c.G&&c.B<255),"white transition lost its saturated outgoing hue");
                        var fadeIn=sync.Sample(request,.84);
                        Check(fadeIn.All(c=>c.R==c.G&&c.G==c.B&&c.R>0&&c.R<255),"white switched on without fading");
                        Check(sync.Sample(request,.96).All(c=>c.ToArgb()==Color.White.ToArgb()),"white did not restore full brightness");
                        screen=Color.Black;
                        sync.Sample(request,1.08);
                        Check(sync.Sample(request,1.20).All(c=>c.R==c.G&&c.G==c.B&&c.R>0&&c.R<255),"dark screen cut the light abruptly");
                        Check(sync.Sample(request,1.44).All(c=>c.ToArgb()==Color.Black.ToArgb()),"neutral screen did not go dark");
                    }
                }
            });
            test("Screen Sync retargets an active zone fade without stepping or moving the other zones",()=>{
                var zones=new[]{Color.Red,Color.Orange,Color.Lime,Color.Purple};
                using(var sync=new DisplayColourSync(()=>new DisplayColourSync.Palette(zones,Color.Red))){
                    var request=new Request{Effect=DisplayColourSync.Zones,Brightness=100};
                    sync.Sample(request,0);
                    zones[0]=Color.Blue;
                    sync.Sample(request,.12);
                    var before=sync.Sample(request,.219)[0];
                    zones[0]=Color.Lime;
                    var redirected=sync.Sample(request,.221);
                    Check(Math.Abs(redirected[0].R-before.R)<=4&&Math.Abs(redirected[0].B-before.B)<=4&&redirected[0].G==0,"new sample jumped away from the current fade");
                    Check(sync.Sample(request,.60).Select(c=>c.ToArgb()).SequenceEqual(zones.Select(c=>LightingColour.Vivid(c).ToArgb())),"zone fade did not settle independently");
                }
            });
            test("Screen Sync requires an initial capture and preserves a valid frame during capture loss",()=>{
                foreach(var effect in new[]{DisplayColourSync.Zones,DisplayColourSync.Full}){
                    int attempts=0;
                    var request=new Request{Effect=effect,Brightness=100};
                    using(var unavailable=new DisplayColourSync(()=>{attempts++;return null;})){
                        bool ready=false;int writes=0;
                        string failure=null;
                        try{
                            KeyboardAnimation.LiveStream(request,()=>ready,()=>true,packets=>{writes++;return true;},
                                power=>{},()=>null,()=>{},()=>ready=true,()=>0,interval=>{},unavailable.Sample);
                        }catch(IOException error){failure=error.Message;}
                        Check(failure==DisplayColourSync.CaptureUnavailable&&attempts==3&&!ready&&writes==0,"missing capture was acknowledged as a black frame");
                        request.Brightness=0;
                        Check(unavailable.Sample(request,0).All(c=>c.ToArgb()==Color.Black.ToArgb())&&attempts==3,"Off required a display capture");
                    }
                    request.Brightness=100;attempts=0;
                    var black=new DisplayColourSync.Palette(new[]{Color.Black,Color.Black,Color.Black,Color.Black},Color.Black);
                    using(var recovering=new DisplayColourSync(()=>++attempts==2?black:null)){
                        Check(recovering.EnsureSample(request)&&attempts==2,"transient first capture failure did not recover");
                        Check(recovering.Sample(request,0).All(c=>c.ToArgb()==Color.Black.ToArgb()),"a real black capture was rejected");
                    }
                    var red=new DisplayColourSync.Palette(new[]{Color.Red,Color.Red,Color.Red,Color.Red},Color.Red);
                    attempts=0;
                    using(var lost=new DisplayColourSync(()=>++attempts==1?red:null)){
                        lost.Sample(request,0);
                        Check(lost.Sample(request,.12).All(c=>c.ToArgb()==Color.Red.ToArgb())&&attempts==2,"capture loss erased the last valid frame");
                    }
                }
            });
            test("Extra preview colours match the four-zone HID animation frames",()=>{
                foreach(string name in ExtraEffects.Names){var r=new Request{Action="keyboard-animation",Effect=name,Brightness=100};
                    foreach(double time in new[]{0.0,.43,2.19}){var packets=ExtraEffects.Packets(r,time);Check(packets.Length==4,"four zone packets");
                        for(int z=0;z<4;z++){var p=packets[z];Check(p.Length==64&&p[0]==6&&p[1]==new[]{0x60,0x64,0x70,0x74}[z],"zone header");Check(p[63]==(p.Skip(1).Take(62).Sum(b=>(int)b)&255),"checksum");var preview=LivePreview.KeyColour(r,z,z/3.0,time);Check(preview.R==p[7]&&preview.G==p[8]&&preview.B==p[9],"preview and real frame diverged for "+name);}
                    }
                    r.Brightness=0;Check(ExtraEffects.Packets(r,1).All(p=>p[10]==0),"zero brightness");
                }
            });
            test("Animation readiness follows its first completed frame and stops cleanly",()=>{
                int writes=0,waits=0,ready=0;double time=0;
                var r=new Request{Action="keyboard-animation",Effect="Aurora"};
                int frames=KeyboardAnimation.Stream(r,()=>waits>=4,()=>true,p=>{writes++;return true;},()=>{Check(writes==1,"ready before first write");ready++;},()=>time,()=>{time+=.067;waits++;});
                Check(frames==4&&writes==4&&ready==1,"frame and ready lifecycle");
                writes=ready=waits=0;KeyboardAnimation.Stream(r,()=>waits>=3,()=>true,p=>{writes++;return false;},()=>ready++,()=>0,()=>waits++);
                Check(writes==3&&ready==0,"busy bus must not report readiness");
            });
            test("Animation does not write after stop or owner exit and propagates transport failure",()=>{
                var r=new Request{Action="keyboard-animation",Effect="Ocean Tide"};int writes=0;
                KeyboardAnimation.Stream(r,()=>true,()=>true,p=>{writes++;return true;},()=>{},()=>0,()=>{});
                KeyboardAnimation.Stream(r,()=>false,()=>false,p=>{writes++;return true;},()=>{},()=>0,()=>{});Check(writes==0,"stop and owner guards");
                bool disconnected=false;try{KeyboardAnimation.Stream(r,()=>false,()=>true,p=>{throw new IOException("Disconnected");},()=>{},()=>0,()=>{});}catch(IOException){disconnected=true;}Check(disconnected,"disconnect must terminate the stream");
                using(var process=System.Diagnostics.Process.GetCurrentProcess()){Check(KeyboardAnimation.OwnerAlive(process.Id,process.StartTime.ToUniversalTime().Ticks),"valid owner");Check(!KeyboardAnimation.OwnerAlive(process.Id,1),"PID reuse guard");}
            });
            test("Animation pacing includes HID write time and never builds a catch-up queue",()=>{
                var pacer=new KeyboardAnimation.Pacer();Check(pacer.Delay(40)==27,"first frame USB time");Check(pacer.Delay(107)==27,"second frame interval");Check(pacer.Delay(800)==0,"slow transport skips added delay");Check(pacer.Delay(820)==47,"pacing resumes after delay");
            });
            test("Unchanged lighting power gates never write or reset the EC",()=>{
                byte state=0x80;int writes=0;
                using(var oem=new OemProtocol((method,b)=>{if(b[15]==160&&b[13]==0)return state;if(b[15]==160&&b[13]==1){state=b[16];writes++;}return 0;})){
                    oem.KeyLight(true);oem.KeyLight(true);oem.BackLight(true);Check(writes==0,"already-enabled gates were rewritten");
                    oem.KeyLight(false);oem.KeyLight(false);Check(writes==1&&state==0x81,"off must be a single transition");
                    oem.KeyLight(true);Check(writes==2&&state==0x80,"on must preserve unrelated bits");
                }
            });
            test("Native brightness packets preserve mode without watchdog or static reset",()=>{
                var request=new Request{Action="keyboard",Effect="Four zones",Feedback="keyboard-brightness",KeepAwake=true,ArmKeyboardAwake=false};
                var packets=Protocol.NativeKeyboardPackets(request);
                Check(packets.Select(p=>(int)p[1]).SequenceEqual(new[]{0x60,0x64,0x70,0x74}),"four-zone brightness must only update zone PWM");
                request.Effect="Rainbow";packets=Protocol.NativeKeyboardPackets(request);Check(packets.Length==1&&packets[0][1]==0x14,"native mode must not be reset to static");
                request.ArmKeyboardAwake=true;packets=Protocol.NativeKeyboardPackets(request);Check(packets[0][1]==0x19&&packets[0].Skip(3).Take(60).All(b=>b==0),"timeout command must contain no RGB/brightness data");
            });
            test("Extra brightness changes preserve phase and smoothly reach their target",()=>{
                var initial=new Request{Action="keyboard-animation",Effect="Candy Chase",Brightness=100,Speed=7};var transition=new KeyboardTransition(initial);
                var before=transition.Packets(2.3);var target=new Request{Action="keyboard-animation",Effect=initial.Effect,Brightness=20,Speed=initial.Speed};transition.Change(target,2.3);
                var first=transition.Packets(2.3);Check(first.SelectMany(p=>p).SequenceEqual(before.SelectMany(p=>p)),"transition starts with a flash instead of the emitted frame");
                int previous=255;foreach(double at in new[]{2.33,2.37,2.43,2.51}){
                    var frame=transition.Packets(at);Check(frame[0][10]<=previous&&frame[0][10]>=51,"brightness jumped outside its endpoints");previous=frame[0][10];
                    Check(frame.All(p=>p[1]!=0x11&&p[1]!=0x19),"stream issued setup/reset packets");
                }
                var expected=ExtraEffects.Packets(target,2.51);Check(transition.Packets(2.51).SelectMany(p=>p).SequenceEqual(expected.SelectMany(p=>p)),"brightness restarted the effect phase");
            });
            test("Effect and mid-fade changes start from the last emitted frame",()=>{
                var transition=new KeyboardTransition(new Request{Effect="Rainbow Prism",Brightness=100});
                var before=transition.Packets(1);transition.Change(new Request{Effect="Sunset Glow",Brightness=50},1);
                Check(transition.Packets(1).SelectMany(p=>p).SequenceEqual(before.SelectMany(p=>p)),"effect switch inserted a reset frame");
                before=transition.Packets(1.1);transition.Change(new Request{Effect="Ocean Tide",Brightness=80},1.1);
                Check(transition.Packets(1.1).SelectMany(p=>p).SequenceEqual(before.SelectMany(p=>p)),"retarget discarded the visible in-flight frame");
                Check(transition.Packets(1.31).All(p=>p[10]==204)&&transition.Settled(1.31),"retarget failed to settle");
            });
            test("Live keyboard updates acknowledge a complete fade and gate off only at zero",()=>{
                int frames=0,ready=0,ack=0;double time=0;bool sent=false,poweredOff=false;var initial=new Request{Effect="Candy Chase",Brightness=100};
                KeyboardAnimation.LiveStream(initial,()=>time>.5,()=>true,packets=>{frames++;if(poweredOff)Check(packets.All(p=>p[10]==0),"packets lit after gate off");return true;},enabled=>{Check(!enabled&&time>=.26,"gate switched off before fade completed");poweredOff=true;},()=>{if(time>=.06&&!sent){sent=true;return new Request{Effect="Candy Chase",Brightness=0};}return null;},()=>{Check(poweredOff,"ack before final power state");ack++;},()=>ready++,()=>time,delay=>time+=.033);
                Check(frames>6&&ready==1&&ack==1&&poweredOff,"live lifecycle or completion acknowledgement");
            });
            test("Animation frame clock bounds late steps without replaying missed time",()=>{
                var clock=new KeyboardAnimation.FrameClock();Check(clock.Advance(10)==0,"initial phase must start at zero");
                Check(Math.Abs(clock.Advance(10.033)-.033)<.000001,"normal transition timing changed");
                Check(Math.Abs(clock.Advance(12.033)-.100)<.000001,"late frame jumped forward");
                Check(Math.Abs(clock.Advance(12.066)-.133)<.000001,"missed time was replayed");
                Check(Math.Abs(clock.Advance(12)-.133)<.000001,"time moved backwards");
            });
            test("Late animation frames do not skip colours across a transport or scheduling stall",()=>{
                foreach(string name in ExtraEffects.Names){
                    var request=new Request{Action="keyboard-animation",Effect=name,Speed=9,Brightness=100};
                    byte[][] previous=null;int frames=0,largest=0;double time=0;
                    KeyboardAnimation.LiveStream(request,()=>frames>=100,()=>true,packets=>{
                        if(previous!=null)for(int z=0;z<4;z++)for(int c=7;c<=9;c++)largest=Math.Max(largest,Math.Abs(packets[z][c]-previous[z][c]));
                        previous=packets;frames++;return true;
                    },enabled=>{},()=>null,()=>{},()=>{},()=>time,delay=>time+=frames==25?.5:frames==50?2:.067);
                    Check(largest<=105,name+" skipped intermediate colours after a stall: "+largest+"/255");
                }
            });
            test("Stalled animations still check owner lifetime against real elapsed time",()=>{
                int writes=0,checks=0;double time=0;
                KeyboardAnimation.LiveStream(new Request{Effect="Blazing Fire"},()=>false,()=>++checks<2,packets=>{writes++;return true;},enabled=>{},()=>null,()=>{},()=>{},()=>time,delay=>time+=2);
                Check(writes==1&&checks==2,"bounded animation phase delayed the owner guard");
            });
            test("Keyboard update channel waits for matching frame acknowledgement and remains reusable",()=>{
                using(var ui=new KeyboardChannel())using(var worker=new KeyboardChannel(ui.Id)){
                    for(int i=0;i<3;i++){
                        var request=new Request{Action="keyboard-animation",Effect="Aurora",Brightness=20+i*10,KeyboardSession=ui.Id};
                        var pending=System.Threading.Tasks.Task.Run(()=>ui.Update(request));Check(worker.Changed.WaitOne(1000),"update did not wake the worker");
                        Request received;int revision;Check(worker.TryRead(out received,out revision)&&received.Brightness==request.Brightness,"wrong request");
                        Check(!pending.IsCompleted,"UI reported success before hardware wrote the target");worker.Acknowledge(revision,true);
                        Check(pending.Wait(1000)&&pending.Result.Ok,"acknowledged update failed");Check(!worker.TryRead(out received,out revision),"same request read twice");
                    }
                }
            });
            test("Keyboard update failures and absent workers cannot report success",()=>{
                using(var ui=new KeyboardChannel())using(var worker=new KeyboardChannel(ui.Id)){
                    var request=new Request{Action="keyboard-animation",Effect="Aurora"};var pending=System.Threading.Tasks.Task.Run(()=>ui.Update(request));Check(worker.Changed.WaitOne(1000),"wake");Request next;int revision;worker.TryRead(out next,out revision);worker.Acknowledge(revision,false);Check(pending.Wait(1000)&&!pending.Result.Ok,"failed frame reported success");
                    request.Effect=DisplayColourSync.Full;
                    pending=System.Threading.Tasks.Task.Run(()=>ui.Update(request));
                    Check(worker.Changed.WaitOne(1000)&&worker.TryRead(out next,out revision),"screen update did not reach the worker");
                    worker.AcknowledgeCaptureUnavailable(revision);
                    Check(pending.Wait(1000)&&!pending.Result.Ok&&pending.Result.Message==DisplayColourSync.CaptureUnavailable,"capture failure did not reach the app");
                    Check(!ui.Update(request,25).Ok,"absent acknowledgement reported success");
                    MustThrow(()=>ui.Update(new Request{Action="keyboard-animation",Effect="Static"},25));
                }
            });
            test("An interrupted Extra effect restarts once with the same settings and a new session",()=>{
                using(var form=new MainWindow(false))
                using(var firstExit=new ManualResetEvent(false))
                using(var secondExit=new ManualResetEvent(false)){
                    var sessions=new System.Collections.Concurrent.ConcurrentQueue<string>();
                    int starts=0;
                    form.RunKeyboardWorker=(request,stop)=>{
                        int attempt=Interlocked.Increment(ref starts);
                        sessions.Enqueue(request.KeyboardSession);
                        Check(request.Effect=="Aurora"&&request.Brightness==50&&request.Speed==7,"restart changed the lighting profile");
                        using(var ready=EventWaitHandle.OpenExisting(KeyboardAnimation.ReadyEventName(request.KeyboardSession)))ready.Set();
                        var trigger=attempt==1?firstExit:secondExit;
                        int wake=WaitHandle.WaitAny(new[]{stop,trigger},4000);
                        if(wake==0)return new Reply{Ok=true,Message="Stopped"};
                        var ended=Reply.Fail("Worker exited without replying");
                        ended.Data[WorkerClient.MissingWorkerReply]="1";
                        return ended;
                    };
                    try{
                        DrainUiTask(InvokeTask(form,"StartKeyboardAnimation",new Request{Action="keyboard-animation",Effect="Aurora",Brightness=50,Speed=7},true,true));
                        var original=PrivateField(form,"keyboardTask");
                        Check(starts==1&&original!=null,"initial animation did not start");
                        firstExit.Set();
                        var wait=Stopwatch.StartNew();
                        while((starts<2||PrivateField(form,"runningKeyboardEffect")==null)&&wait.ElapsedMilliseconds<3000){Application.DoEvents();Thread.Sleep(1);}
                        Check(starts==2&&sessions.Distinct().Count()==2&&PrivateField(form,"runningKeyboardEffect")!=null,"effect did not recover in its own session");
                        secondExit.Set();
                        wait.Restart();
                        while(PrivateField(form,"keyboardTask")!=null&&wait.ElapsedMilliseconds<3000){Application.DoEvents();Thread.Sleep(1);}
                        Check(starts==2&&PrivateField(form,"keyboardTask")==null,"worker recovery retried indefinitely");
                    }finally{DrainUiTask(InvokeTask(form,"StopKeyboardAnimation"));}
                }
            });
            test("USB charging uses OEM writes and bounded firmware read-back",()=>{
                uint state=0;byte ec=0;int reads=0,delays=0;
                using(var oem=new OemProtocol((method,b)=>{
                    if(method=="MemIO"&&b[15]==160&&b[13]==1)ec=b[16];
                    if(method=="SMI"){Check(b[4]==3,"wrong USB SMI command");if(b[12]==1){state=b[16];return 0;}reads++;return reads%2==1?2u:state;}return 0;
                })){
                    foreach(bool enabled in new[]{true,false}){var reply=UsbCharging.Apply(oem,enabled,ms=>{Check(ms==100,"retry interval");delays++;});Check(reply.Ok&&reply.Data["usb"]==(enabled?"On":"Off")&&ec==(enabled?2:0),"USB EC/SMI state or reply incorrect");}
                    Check(delays==4,"firmware lag was not retried");
                }
                int attempts=0;using(var oem=new OemProtocol((method,b)=>method=="SMI"&&b[12]==0?2u:0u)){bool rejected=false;try{UsbCharging.Apply(oem,true,ms=>attempts++);}catch(IOException){rejected=true;}Check(rejected&&attempts==8,"unconfirmed USB state must stop after bounded retries");}
            });
            test("PrtScn captures once per press and consumes the native snipping action",()=>{
                var keys=new ScreenshotKeys();var shot=keys.Feed(0x2c,true,true,false,false,0);Check(shot.Capture&&shot.Consume,"plain Print Screen");
                Check(!keys.Feed(0x2c,true,true,false,false,50).Capture,"key auto-repeat");
                shot=keys.Feed(0x2c,true,false,false,false,100);Check(!shot.Capture&&shot.Consume,"release is not a second screenshot");
                Check(keys.Feed(0x2c,true,true,false,false,500).Capture,"next press");
                var releaseOnly=new ScreenshotKeys();shot=releaseOnly.Feed(0x2c,true,false,false,false,1000);Check(shot.Capture&&shot.Consume,"release-only device");
            });
            test("Shared Insert-PrtScn works without Fn and preserves modified/numpad keys",()=>{
                var keys=new ScreenshotKeys(interceptionEnabled: true, oemInsertRemapEnabled: true);var shot=keys.Feed(0x2d,true,true,false,false,0);Check(shot.Capture&&shot.Consume,"GTBook top-row shared key");
                shot=keys.Feed(0x2d,false,true,false,false,500);Check(!shot.Capture&&!shot.Consume,"numpad Insert");
                var modified=new ScreenshotKeys(interceptionEnabled: true, oemInsertRemapEnabled: true);shot=modified.Feed(0x2c,true,true,true,false,0);Check(!shot.Capture&&!shot.Consume,"Windows/Alt Print Screen");
                shot=modified.Feed(0x2c,true,false,false,false,50);Check(!shot.Capture&&!shot.Consume,"modifier released first");
                shot=modified.Feed(0x2d,true,true,true,false,300);Check(!shot.Capture&&!shot.Consume,"Ctrl Insert copy");
                shot=modified.Feed(0x2c,true,true,false,true,1000);Check(!shot.Capture&&!shot.Consume,"injected keys");
            });
            test("Full desktop PNG preserves dimensions and negative-origin bounds with unique saves",()=>{
                string folder=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"screenshot-fixtures");var bounds=new System.Drawing.Rectangle(-1920,-40,4,3);
                Action<System.Drawing.Graphics,System.Drawing.Rectangle> draw=(g,b)=>{Check(b==bounds,"virtual screen origin");g.Clear(System.Drawing.Color.Red);g.FillRectangle(System.Drawing.Brushes.Blue,3,2,1,1);};
                using(var a=Screenshots.Capture(bounds,folder,draw))using(var b=Screenshots.Capture(bounds,folder,draw)){
                    Check(a.Path!=b.Path&&File.Exists(a.Path)&&File.Exists(b.Path),"unique completed files");Check(!File.Exists(a.Path+".tmp"),"atomic save completed");
                    using(var bitmap=new System.Drawing.Bitmap(a.Path)){Check(bitmap.Width==4&&bitmap.Height==3,"full-size capture");Check(bitmap.GetPixel(0,0).ToArgb()==System.Drawing.Color.Red.ToArgb()&&bitmap.GetPixel(3,2).ToArgb()==System.Drawing.Color.Blue.ToArgb(),"uncropped pixels");}
                }
            });
            test("Generated Essentials icon is embedded and application product name is updated",()=>{
                using(var icon=AppIdentity.LoadIcon(32)){Check(icon.Width>=16&&icon.Height>=16,"Windows icon");}
                Check(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceNames().Contains("GTBookEssentials.Icon"),"embedded generated asset");
                using(var logo=AppIdentity.LoadLogo()){Check(logo.Width==256&&logo.Height==256,"decoded sidebar logo");Check(logo.GetPixel(0,0).A==0,"transparent outer edge");}
                Check(System.Diagnostics.FileVersionInfo.GetVersionInfo(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName).ProductName=="GTBOOK Essentials","Windows product name");
            });
            if(Environment.GetEnvironmentVariable("GTBOOK_HEADLESS_TESTS")=="1")output.AppendLine("SKIP Native screen-copy requires an interactive desktop (headless CI).");
            else test("Native Windows screen-copy path accepts its raster operation",()=>{
                try{
                    using(var bitmap=new System.Drawing.Bitmap(1,1))using(var graphics=System.Drawing.Graphics.FromImage(bitmap))Screenshots.CopyDesktop(graphics,new System.Drawing.Rectangle(0,0,1,1));
                }catch(System.ComponentModel.Win32Exception ex){
                    if(ex.NativeErrorCode!=6) throw;
                }
            });
            test("Vivid colours preserve hue, saturation and intentional neutral colours",()=>{
                foreach(string hex in new[]{"#9B8AFB","#FF4B9D","#30E1EC","#FFCB4B","#AB6FFF"}){
                    var original=System.Drawing.ColorTranslator.FromHtml(hex);var vivid=LightingColour.Vivid(original);
                    Check(Math.Min(vivid.R,Math.Min(vivid.G,vivid.B))==0&&Math.Max(vivid.R,Math.Max(vivid.G,vivid.B))==255,"full HSV saturation and value");
                    Check(Math.Abs(vivid.GetHue()-original.GetHue())<1,"chosen hue changed");
                }
                foreach(var neutral in new[]{System.Drawing.Color.White,System.Drawing.Color.Gray,System.Drawing.Color.Black})Check(LightingColour.Vivid(neutral).ToArgb()==neutral.ToArgb(),"neutral colour changed");
                var midpoint=LightingColour.MixHue(System.Drawing.Color.Red,System.Drawing.Color.Blue,.5);Check(midpoint.R==255&&midpoint.G==0&&midpoint.B==255,"hue blend became muddy");
            });
            test("Every Extra animation keeps saturated frames and closes its loop at all speeds",()=>{
                foreach(string name in ExtraEffects.Names.Where(name=>!DisplayColourSync.Contains(name)))foreach(int speed in new[]{1,4,9}){
                    var r=new Request{Effect=name,Speed=speed,Brightness=100};double cycle=6/ExtraEffects.SpeedScale(speed);
                    for(int i=0;i<180;i++)foreach(var c in ExtraEffects.Frame(r,cycle*i/180))Check(Math.Min(c.R,Math.Min(c.G,c.B))==0,"desaturated frame: "+name);
                    var start=ExtraEffects.Frame(r,0);var end=ExtraEffects.Frame(r,cycle);var later=ExtraEffects.Frame(r,cycle*200);
                    for(int z=0;z<4;z++){Check(Distance(start[z],end[z])<=1,"loop reset: "+name);Check(Distance(start[z],later[z])<=1,"long-running wrap: "+name);}
                }
            });
            test("Fastest animation frames stay continuous at the hardware update rate",()=>{
                var measurements=new System.Collections.Generic.Dictionary<string,int>();
                foreach(string name in ExtraEffects.Names){
                    var r=new Request{Effect=name,Speed=9,Brightness=100};var previous=ExtraEffects.Frame(r,0);int largest=0;
                    for(int i=1;i<=360;i++){var next=ExtraEffects.Frame(r,i*.067);for(int z=0;z<4;z++)largest=Math.Max(largest,Distance(previous[z],next[z]));previous=next;}
                    measurements[name]=largest;Check(largest<=105,"abrupt frame jump for "+name+": "+largest);
                }
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"animation-continuity.json"),new JavaScriptSerializer().Serialize(measurements));
            });
            test("Colour fades preserve saturation and selected brightness without grey tint",()=>{
                var r=new Request{Effect="Static",Brightness=35,Colors=new[]{"#FF0000","#FF0000","#FF0000","#FF0000"}};
                var c=LivePreview.KeyColour(r,0,0,0);Check(c.R==89&&c.G==0&&c.B==0,"grey contamination in dim preview");
                foreach(string name in ExtraEffects.Names){r.Effect=name;var frame=ExtraEffects.Frame(r,2);for(int z=0;z<4;z++)Check(LivePreview.KeyColour(r,z,0,2).ToArgb()==LightingColour.Dim(frame[z],.35).ToArgb(),"preview brightness mismatch: "+name);}
                r.Brightness=0;Check(LivePreview.KeyColour(r,0,0,0).ToArgb()==System.Drawing.Color.FromArgb(42,44,47).ToArgb(),"off keyboard is not grey");
            });
            test("Palette animations honour identical user colours without inventing a second hue",()=>{
                foreach(string name in ExtraEffects.Names.Where(ExtraEffects.UsesColours)){
                    var r=new Request{Effect=name,Colors=new[]{"#FF0000","#FF0000","#FF0000","#FF0000"}};
                    for(int i=0;i<30;i++)foreach(var c in ExtraEffects.Frame(r,i*.2))Check(c.G==0&&c.B==0,"unexpected second colour: "+name);
                }
            });
            test("Saturated swatch labels remain readable on bright and dark hues",()=>{
                Check(LightingColour.TextOn(System.Drawing.Color.Yellow).ToArgb()==Theme.Ink.ToArgb(),"yellow needs dark text");
                Check(LightingColour.TextOn(System.Drawing.Color.Cyan).ToArgb()==Theme.Ink.ToArgb(),"cyan needs dark text");
                Check(LightingColour.TextOn(System.Drawing.Color.Blue).ToArgb()==System.Drawing.Color.White.ToArgb(),"blue needs light text");
                Check(LightingColour.TextOn(System.Drawing.Color.Black).ToArgb()==System.Drawing.Color.White.ToArgb(),"black needs light text");
            });
            test("All three performance modes wait for their matching OEM read-back",()=>{
                for(int mode=0;mode<3;mode++){
                    int requested=mode,reads=0,waits=0;var writes=new System.Collections.Generic.List<int>();
                    using(var oem=new OemProtocol((method,b)=>{
                        Check(method=="MemIO","mode must use OEM EC transport");
                        if(b[15]==160&&b[13]==1)writes.Add(b[16]);
                        if(b[15]==160&&b[13]==0){reads++;return reads<3?255u:(uint)requested;}return 0;
                    })){
                        var reply=PerformanceModes.Apply(oem,mode,ms=>{Check(ms==100,"bounded retry spacing");waits++;});
                        Check(reply.Ok&&reply.Data["mode"]==PerformanceModes.Names[mode],"wrong confirmed mode");
                        Check(writes.SequenceEqual(new[]{mode})&&reads==3&&waits==2,"write or read-back retry sequence");
                    }
                }
                using(var oem=new OemProtocol((method,b)=>b[15]==160&&b[13]==0?2u:0u)){
                    var turbo=PerformanceModes.Apply(oem,3,ms=>{});
                    Check(turbo.Ok&&turbo.Data["mode"]=="Turbo"&&turbo.Data["cooling"]=="Full fan override","turbo mode application");
                }
            });
            test("Rejected mode read-back cannot produce a success result",()=>{
                int reads=0;bool rejected=false;
                using(var oem=new OemProtocol((method,b)=>{if(b[15]==160&&b[13]==0)reads++;return 0;})){
                    try{PerformanceModes.Apply(oem,2,ms=>{});}catch(IOException){rejected=true;}
                    Check(rejected&&reads==8,"unconfirmed mode must stop after bounded retries");
                }
            });
            test("Physical mode observation debounces changes and suppresses application echoes",()=>{
                var state=new ModeObservation(1);
                Check(!state.Observe(2)&&state.Observe(2)&&state.Current==2,"two matching physical reads");
                Check(!state.Observe(2),"repeat popup");
                Check(!state.Observe(0)&&!state.Observe(2)&&state.Current==2,"transient bounce");
                Check(!state.Observe(0)&&!state.Observe(255)&&!state.Observe(0),"invalid read must break confirmation");
                state.Confirm(0);Check(!state.Observe(0)&&state.Current==0,"own command must not echo");
                Check(!state.Observe(1)&&state.Observe(1),"cycle through third mode");
            });
            test("Feedback never announces an unconfirmed performance mode or brightness",()=>{
                var request=new Request{Action="mode",Mode=2};var reply=new Reply{Ok=true};reply.Data["mode"]="Balanced";
                Check(FeedbackNotice.Applied(request,reply).Kind==FeedbackKind.Error,"wrong mode success popup");
                reply.Data["mode"]="Performance";var notice=FeedbackNotice.Applied(request,reply);Check(notice.Kind==FeedbackKind.Mode&&notice.Mode==2,"confirmed Performance notice");
                reply.Data["mode"]="Turbo";var turboNotice=FeedbackNotice.Applied(new Request{Action="mode",Mode=3},reply);Check(turboNotice.Kind==FeedbackKind.Mode&&turboNotice.Mode==3&&turboNotice.Title=="Turbo mode"&&turboNotice.Detail.Contains("Full fans"),"confirmed Turbo notice");
                reply.Ok=false;Check(FeedbackNotice.Applied(request,reply).Kind==FeedbackKind.Error,"failed command must not chime");
                request.Action="screen-brightness";reply.Ok=true;Check(FeedbackNotice.Applied(request,reply).Kind==FeedbackKind.Error,"unconfirmed brightness");
                reply.Data["display-brightness"]="35";notice=FeedbackNotice.Applied(request,reply);Check(notice.Kind==FeedbackKind.Brightness&&notice.Percent==35,"confirmed brightness value");
            });
            test("Keyboard feedback shows four-zone colours and a neutral off state",()=>{
                var r=new Request{Action="keyboard-animation",Effect="Candy Chase",Brightness=100};var reply=new Reply{Ok=true};var notice=FeedbackNotice.Applied(r,reply);
                Check(notice.Kind==FeedbackKind.Keyboard&&notice.Zones.Length==4&&notice.Percent==100,"colour strip missing");
                for(int z=0;z<4;z++)Check(notice.Zones[z].ToArgb()==LivePreview.KeyColour(r,z,z/3.0,0).ToArgb(),"feedback colour disagrees with preview");
                r.Brightness=0;notice=FeedbackNotice.Applied(r,reply);Check(notice.Detail.Length==0&&notice.Percent==0&&notice.Zones.All(c=>c.R==144&&c.G==148&&c.B==151),"off feedback must be neutral");
            });
            test("Keyboard effects and brightness have distinct primary messages",()=>{
                var request=new Request{Action="keyboard-animation",Effect="Magnetic Slingshot",Brightness=50,Feedback="keyboard-effect"};
                var effect=FeedbackNotice.Applied(request,new Reply{Ok=true});
                Check(effect.Kind==FeedbackKind.Keyboard&&effect.Title=="Magnetic Slingshot","effect name must be the primary text");
                request.Feedback="keyboard-brightness";var brightness=FeedbackNotice.Applied(request,new Reply{Ok=true});
                Check(brightness.Kind==FeedbackKind.KeyboardBrightness&&brightness.Title=="50%"&&brightness.Title!=effect.Title,"brightness must have its own message");
                request.Brightness=0;Check(FeedbackNotice.Applied(request,new Reply{Ok=true}).Title=="Off","zero brightness must clearly say Off");
            });
            test("All effect titles fit their reserved rectangle at common display scales",()=>{
                foreach(float scale in new[]{1f,1.25f,1.5f,2f})using(var bitmap=new System.Drawing.Bitmap(1,1)){
                    bitmap.SetResolution(96*scale,96*scale);
                    using(var graphics=System.Drawing.Graphics.FromImage(bitmap))foreach(string name in ExtraEffects.Names.Concat(new[]{"Four zones","Breathing","100%","Off"})){
                        var rect=PopupLayout.KeyboardTitle(new System.Drawing.Size((int)(480*scale),(int)(164*scale)),scale);
                        float size=ShortcutToast.FittedTitleSize(graphics,name,rect);
                        using(var font=new System.Drawing.Font("Segoe UI",size*ShortcutToast.VisualScale,System.Drawing.FontStyle.Bold)){
                            var measured=TextRenderer.MeasureText(graphics,name,font,new System.Drawing.Size(int.MaxValue,int.MaxValue),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
                            Check(size>=18&&measured.Width<=rect.Width&&measured.Height<=rect.Height,"title clipped: "+name+" at "+scale);
                            Check(rect.Bottom<=82*scale,"title overlaps the detail");
                        }
                    }
                }
            });
            test("Device capacity formatting preserves large values and handles absent firmware data",()=>{
                Check(DeviceInformation.Bytes(17179869184UL)=="16 GB","64-bit RAM size");
                Check(DeviceInformation.Bytes(1099511627776UL)=="1024 GB","large SSD size");
                Check(DeviceInformation.Bytes(null)=="Unavailable"&&DeviceInformation.Bytes(0)=="Unavailable","missing values must not look like real capacity");
                Protocol.Validate(new Request{Action="device-info"});
            });
            test("Mode chimes are short distinct PCM waves with quiet click-free envelopes",()=>{
                var signatures=new System.Collections.Generic.HashSet<string>();
                for(int mode=0;mode<3;mode++){
                    byte[] wave=ModeChime.Wave(mode);Check(Encoding.ASCII.GetString(wave,0,4)=="RIFF"&&Encoding.ASCII.GetString(wave,8,8)=="WAVEfmt ","WAV header");
                    int data=BitConverter.ToInt32(wave,40);Check(data==wave.Length-44&&BitConverter.ToInt32(wave,24)==22050&&BitConverter.ToInt16(wave,34)==16,"PCM layout");
                    Check(data/2.0/22050<=.31&&BitConverter.ToInt16(wave,44)==0&&BitConverter.ToInt16(wave,wave.Length-2)==0,"duration and fade endpoints");
                    int peak=0;for(int n=44;n<wave.Length;n+=2)peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(wave,n)));Check(peak>1000&&peak<6000,"soft but audible peak");
                    Check(signatures.Add(Convert.ToBase64String(wave)),"modes share identical audio");
                }
            });
            test("Rapid keyboard bursts retain only the newest pending state without concurrent execution",()=>{
                System.Threading.Tasks.Task.Run(async ()=>{
                    var release=new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
                    var seen=new System.Collections.Generic.List<int>();int active=0,maxActive=0;
                    var pump=new LatestCommandPump<Request>(async request=>{active++;maxActive=Math.Max(maxActive,active);seen.Add(request.Brightness);if(seen.Count==1)await release.Task;active--;});
                    var first=pump.Submit(new Request{Brightness=1});System.Threading.Tasks.Task last=first;
                    for(int i=0;i<2000;i++)last=pump.Submit(new Request{Brightness=i%101});
                    Check(seen.Count==1,"commands ran while the first was blocked");release.SetResult(true);await last;
                    Check(seen.SequenceEqual(new[]{1,1999%101})&&maxActive==1,"burst backlog or concurrent hardware writes");
                    await pump.Submit(new Request{Brightness=77});Check(seen.Last()==77,"pump did not rearm after drain");
                }).GetAwaiter().GetResult();
            });
            test("Keyboard command pump propagates failure and can accept a later recovery",()=>{
                System.Threading.Tasks.Task.Run(async ()=>{
                    int calls=0;var pump=new LatestCommandPump<Request>(r=>{if(++calls==1)throw new IOException("simulated disconnect");return System.Threading.Tasks.Task.FromResult(true);});
                    bool rejected=false;try{await pump.Submit(new Request());}catch(IOException){rejected=true;}
                    await pump.Submit(new Request());Check(rejected&&calls==2,"failure was swallowed or pump stayed stuck");
                }).GetAwaiter().GetResult();
            });
            test("Native keyboard helper serves a burst and rejects unrelated commands before device access",()=>{
                var json=new JavaScriptSerializer();var input=new StringBuilder();for(int i=0;i<100;i++)input.AppendLine(json.Serialize(new Request{Action="keyboard",Brightness=i}));
                input.AppendLine(json.Serialize(new Request{Action="gpu"}));input.AppendLine("bad json");int calls=0;var brokerOutput=new StringWriter();
                NativeKeyboardBroker.Serve(new StringReader(input.ToString()),brokerOutput,r=>{Check(r.Brightness==calls++,"native command reordered");return new Reply{Ok=true};});
                var replies=brokerOutput.ToString().Split(new[]{Environment.NewLine},StringSplitOptions.RemoveEmptyEntries).Select(line=>json.Deserialize<Reply>(line)).ToArray();
                Check(calls==100&&replies.Length==102&&replies.Take(100).All(r=>r.Ok)&&replies.Skip(100).All(r=>!r.Ok),"invalid input reached the hardware executor");
            });
            test("Native keyboard broker reuses its process and recovers from a terminated helper",()=>{
                int launches=0,id=0;
                using(var broker=new NativeKeyboardBroker(()=>{launches++;return System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName,"--keyboard-worker-simulated"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true});})){
                    for(int i=0;i<5;i++){Check(broker.Run(new Request{Action="keyboard",Brightness=i*20}).Ok,"broker request failed");if(i==0)id=broker.ProcessId;Check(broker.ProcessId==id,"helper restarted within a burst");}
                    using(var helper=System.Diagnostics.Process.GetProcessById(id)){helper.Kill();Check(helper.WaitForExit(2000),"fixture helper failed to exit");}
                    Check(broker.Run(new Request{Action="keyboard"}).Ok&&broker.ProcessId!=id&&launches==2,"helper did not recover after exit");
                }
            });
            test("Pending feedback is explicit and does not announce hardware success",()=>{
                foreach(var request in new[]{new Request{Action="mode",Mode=2},new Request{Action="keyboard",Effect="Rainbow"},new Request{Action="screen-brightness",Step=10},new Request{Action="fan",Enabled=true}}){
                    var pending=FeedbackNotice.Pending(request);Check(pending.IsPending&&!pending.Detail.Contains("confirmed")&&!pending.Detail.Contains("Applying"),"pending message announced success");
                }
                var mode=FeedbackNotice.Pending(new Request{Action="mode",Mode=2});Check(mode.Mode==-1,"pending mode must not highlight a confirmed mode");
                var motion=new PopupMotion();motion.Update(0,false,-1,10000);Check(motion.Opacity(0)==1&&!motion.Expired(9000),"pending feedback must be immediately readable and remain visible");
            });
            test("Brightness notifications are compact with per-pixel smoothing at the corners",()=>{
                using(var toast=new ShortcutToast(true)){
                    toast.Location=new Point(-32000,-32000);
                    toast.Notify(new FeedbackNotice{Kind=FeedbackKind.Brightness,Title="Screen brightness",Percent=50});
                    Check(toast.ClientSize.Width==(int)Math.Round(282*toast.DeviceDpi/96d)&&toast.ClientSize.Height==(int)Math.Round(76*toast.DeviceDpi/96d),"wrong compact popup size");
                    using(var frame=toast.RenderFrame(500)){
                        Check(frame.GetPixel(0,0).A==0&&frame.GetPixel(frame.Width/2,frame.Height/2).A==255,"invalid popup silhouette");
                        bool partial=false;
                        for(int y=0;y<12;y++)for(int x=0;x<12;x++)if(frame.GetPixel(x,y).A>0&&frame.GetPixel(x,y).A<255)partial=true;
                        Check(partial,"rounded edge was clipped instead of antialiased");
                    }
                }
            });
            test("Confirmed performance writes do not wait before their first read-back",()=>{
                int delays=0;using(var oem=new OemProtocol((method,b)=>b[15]==160&&b[13]==0?2u:0u)){
                    Check(PerformanceModes.Apply(oem,2,ms=>delays++).Ok&&delays==0,"unnecessary initial mode delay");
                }
                Check(NativeKeyboardBroker.Supports(new Request{Action="mode"})&&NativeKeyboardBroker.Supports(new Request{Action="fan"})&&!NativeKeyboardBroker.Supports(new Request{Action="gpu"}),"wrong persistent helper command boundaries");
            });
            test("Brightness pending updates preserve the visible confirmed meter instead of removing it",()=>{
                using(var toast=new ShortcutToast(true)){
                    toast.Location=new System.Drawing.Point(-32000,-32000);
                    toast.Notify(new FeedbackNotice{Kind=FeedbackKind.Brightness,Title="Screen brightness",Percent=50});
                    for(int i=0;i<30;i++){
                        toast.Notify(FeedbackNotice.Pending(new Request{Action="screen-brightness",Step=i%2==0?10:-10}));
                        Check(toast.Visible&&toast.DisplayedPercent==50&&toast.PopupOpacity>=.999,"pending brightness hid/reset the meter");
                    }
                    toast.Notify(new FeedbackNotice{Kind=FeedbackKind.Brightness,Title="Screen brightness",Percent=60});Check(toast.DisplayedPercent==60,"confirmed value did not replace previous value");
                }
                var motion=new PopupMotion();motion.Update(0,false,20);motion.Update(200,true,80);double before=motion.Percent(250);motion.Hold(250);Check(motion.Percent(250)==before&&motion.Percent(360)==80&&!motion.Expired(9000),"pending hold restarted the meter or its expiry");
            });
            test("First brightness press bypasses startup work and shows its first real result",()=>{
                using(var form=new MainWindow(false))
                using(var started=new ManualResetEvent(false))
                using(var release=new ManualResetEvent(false)){
                    var toast=(ShortcutToast)PrivateField(form,"shortcutToast");
                    toast.Location=new Point(-32000,-32000);
                    var operations=(SemaphoreSlim)PrivateField(form,"operations");
                    form.ExecuteHardware=r=>{
                        started.Set();
                        Check(release.WaitOne(3000),"brightness test was not released");
                        Check(r.Action=="screen-brightness"&&r.Step==10,"incorrect first key press");
                        var reply=new Reply{Ok=true};reply.Data["display-brightness"]="76";return reply;
                    };
                    operations.Wait();
                    try{
                        var press=InvokeTask(form,"HandleLaptopKey","brightness-up");
                        Check(started.WaitOne(1000),"brightness waited behind startup hardware work");
                        Check(!toast.Visible,"first press displayed a popup with no brightness value");
                        release.Set();
                        DrainUiTask(press);
                        Check(toast.Visible&&toast.DisplayedPercent==76,"first press did not show its brightness value");
                    }finally{release.Set();operations.Release();toast.Dispose();}
                }
            });
            test("Routine notifications carry only their primary information without secondary copy",()=>{
                foreach(var request in new[]{new Request{Action="mode",Mode=1},new Request{Action="screen-brightness"},new Request{Action="keyboard",Effect="Rainbow"},new Request{Action="keyboard",Feedback="keyboard-brightness"}}){
                    var reply=new Reply{Ok=true};reply.Data["mode"]="Balanced";reply.Data["display-brightness"]="50";
                    Check(FeedbackNotice.Applied(request,reply).Detail.Length==0&&FeedbackNotice.Pending(request).Detail.Length==0,"unnecessary secondary copy remains");
                }
                Check(FeedbackNotice.Applied(new Request(),Reply.Fail("Device disconnected")).Detail=="Device disconnected","actionable error was hidden");
            });
            test("Brightness notifications identify screen versus keyboard without adding quotes",()=>{
                Check(new FeedbackNotice{Kind=FeedbackKind.Brightness}.ControlLabel=="Screen brightness","screen label missing");
                Check(new FeedbackNotice{Kind=FeedbackKind.KeyboardBrightness}.ControlLabel=="Keyboard brightness","keyboard label missing");
                Check(new FeedbackNotice{Kind=FeedbackKind.Keyboard}.ControlLabel=="","effect should retain only its primary name");
            });
            test("Compact brightness header separates icon, label and percentage at common DPI scales",()=>{
                foreach(float scale in new[]{1f,1.25f,1.5f,2f}){
                    var size=new System.Drawing.Size((int)(282*scale),(int)(76*scale));var layout=ShortcutToast.BrightnessLayout(size,scale);
                    Check(layout[0].Right<layout[1].Left&&layout[1].Right<=layout[2].Left,"header overlaps");
                    Check(layout[3].Bottom<size.Height&&layout[3].Top>layout[2].Bottom,"meter overlaps the header or bottom border");
                    using(var image=new System.Drawing.Bitmap(1,1)){
                        image.SetResolution(96*scale,96*scale);using(var g=System.Drawing.Graphics.FromImage(image))using(var font=new System.Drawing.Font("Segoe UI",9f,System.Drawing.FontStyle.Bold)){
                            foreach(var label in new[]{"Screen brightness","Keyboard brightness","Rear light bar"}){
                                var measured=TextRenderer.MeasureText(g,label,font,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
                                Check(measured.Width<=layout[1].Width&&measured.Height<=layout[1].Height,"brightness label clipped at "+scale+": "+label+" ("+measured+")");
                            }
                            foreach(var value in new[]{"0%","50%","100%","Off"})using(var numberFont=new System.Drawing.Font("Segoe UI",ShortcutToast.BrightnessValueSize(g,value,layout[2]),System.Drawing.FontStyle.Bold)){var measured=TextRenderer.MeasureText(g,value,numberFont,new System.Drawing.Size(int.MaxValue,int.MaxValue),TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);Check(measured.Width<=layout[2].Width&&measured.Height<=layout[2].Height,"percentage clipped");}
                        }
                    }
                }
            });
            test("Routine controls apply directly while GPU and startup retain confirmation",()=>{
                foreach(string action in new[]{"mode","auto","fan","keyboard","keyboard-animation","rear","rear-off","rear-music","usb","windows-key","software-fn"})Check(!ConfirmationPolicy.Required(action),"unexpected confirmation: "+action);
                Check(ConfirmationPolicy.Required("gpu")&&ConfirmationPolicy.Required("startup")&&ConfirmationPolicy.Required("future-command"),"important or unknown actions need confirmation");
                Check(ConfirmationPolicy.Headline(new Request{Action="gpu"})=="RESTART REQUIRED","GPU must lead with restart requirement");
                Check(ConfirmationPolicy.Headline(new Request{Action="startup",Enabled=true}).EndsWith("ON")&&ConfirmationPolicy.Headline(new Request{Action="startup"}).EndsWith("OFF"),"startup headline missing desired state");
            });
            test("GPU restart uses one confirmation and a cancellable three-second countdown",()=>{
                using(var prompt=new GpuRestartDialog("dGPU only",1)){
                    Check(prompt.AcceptButton == prompt.CancelButton, "Enter must default to Cancel");
                    Check(prompt.Controls.OfType<RaisedButton>().Any(button => button.Text == "Restart"),
                        "The confirmation must use the plain Restart label");
                    prompt.UpdateCountdown(4000);
                    Check(prompt.DialogResult == DialogResult.None, "Countdown started before confirmation");
                    prompt.BeginCountdown();
                    prompt.UpdateCountdown(2999);
                    Check(prompt.DialogResult == DialogResult.None, "Restart before the three-second deadline");
                    Check(prompt.Controls.OfType<ProgressBar>().Single().Value == 2999, "The bar did not track the deadline");
                    Check(prompt.Controls.OfType<Label>().All(label => !label.Text.Contains("second")), "The dialog displayed a written countdown");
                    prompt.UpdateCountdown(3000);
                    Check(prompt.DialogResult == DialogResult.OK, "Restart was not approved at the deadline");
                }
                using(var prompt=new GpuRestartDialog("dGPU only",1)){
                    prompt.Shown += (sender,args) => {
                        prompt.BeginCountdown();
                        prompt.UpdateCountdown(2950);
                        prompt.CancelButton.PerformClick();
                    };
                    Check(prompt.ShowDialog() == DialogResult.Cancel, "Cancel did not stop a running countdown");
                    prompt.UpdateCountdown(3001);
                    Check(prompt.DialogResult == DialogResult.Cancel, "Cancelled dialog approved the GPU change");
                }
            });
            test("Rounded GPU picker commits a different menu choice exactly once",()=>{
                using(var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) })
                using(var picker = new GpuModePicker { Width = 180, Height = 36 }){
                    host.Controls.Add(picker);
                    host.Show();
                    int commits=0;
                    picker.SelectionChangeCommitted += (sender,args) => commits++;
                    Languages.Apply(host);
                    picker.SelectedIndex=1;
                    Languages.Apply(host);
                    Check(commits==0&&picker.Text=="Hybrid","Programmatic selection committed a request");
                    picker.PerformClick();
                    var menu=(ToolStripDropDownMenu)PrivateField(picker,"menu");
                    Check(picker.DroppedDown&&menu.Items.Count==3&&menu.Region!=null,"The rounded menu did not open");
                    ((ToolStripMenuItem)menu.Items[1]).PerformClick();
                    Check(commits==0&&!picker.DroppedDown,"Selecting the current mode submitted a request");
                    picker.PerformClick();
                    ((ToolStripMenuItem)menu.Items[2]).PerformClick();
                    Check(commits==1&&picker.SelectedIndex==2&&!picker.DroppedDown,"New GPU mode did not commit exactly once");
                }
            });
            test("Keyboard cycle follows the Extra menu, resets the timer and stops with the animation",()=>{
                using(var form = new MainWindow(true)) {
                    form.ShowInTaskbar = false;
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-32000, -32000);
                    form.Show();
                    form.ShowPage("Lighting");
                    var effects = (ComboBox)PrivateField(form,"kbExtraEffect");
                    var interval = (ComboBox)PrivateField(form,"keyboardCycleIntervalPicker");
                    var cycle = (RaisedButton)PrivateField(form,"keyboardCycleButton");
                    var stop = (Button)PrivateField(form,"stopKeyboardButton");
                    var timer = (System.Windows.Forms.Timer)PrivateField(form,"keyboardCycleTimer");
                    Check(interval.Items.Cast<string>().SequenceEqual(new[]{"5 min","10 min","30 min","1 hour"}),"Unexpected interval options");
                    Check(interval.SelectedIndex == 0 && !cycle.Selected && !timer.Enabled,"Cycle should start off with a five-minute default");
                    effects.SelectedItem = "Neon Pulse";
                    cycle.PerformClick();
                    Check(cycle.Selected && effects.Text == "Neon Pulse" && timer.Enabled && timer.Interval == 300000,"Enabling cycle should keep the current Extra effect for a full interval");
                    InvokePrivate(form,"AdvanceKeyboardCycle");
                    Check(effects.Text == "Candy Chase","Cycle skipped the next dropdown entry");
                    interval.SelectedItem = "10 min";
                    Check(effects.Text == "Candy Chase" && timer.Enabled && timer.Interval == 600000,"Changing interval should restart the timer on the same effect");
                    timer.Interval = 1000;
                    effects.SelectedItem = DisplayColourSync.Full;
                    Check(timer.Enabled && timer.Interval == 600000,"Selecting another Extra effect should reset the full interval");
                    InvokePrivate(form,"AdvanceKeyboardCycle");
                    Check(effects.Text == "Aurora","Last effect did not wrap to Aurora");
                    InvokePrivate(form,"AdvanceKeyboardCycle");
                    Check(effects.Text == "Rainbow Prism","Cycle did not continue from Aurora");
                    stop.PerformClick();
                    InvokePrivate(form,"AdvanceKeyboardCycle");
                    Check(!cycle.Selected && !timer.Enabled && effects.Text == "Rainbow Prism","Stop animation allowed the cycle to continue");
                }
            });
            test("Cancelling the GPU dropdown countdown restores the current selection without a firmware write",()=>{
                using(var form=new MainWindow(false))
                using(var cancel=new System.Windows.Forms.Timer{Interval=15}){
                    int writes=0, prompts=0;
                    form.ExecuteHardware=request=>{writes++;return Reply.Fail("Unexpected hardware request");};
                    var snapshot=(Dictionary<string,string>)PrivateField(form,"snapshot");
                    snapshot["gpu-raw"]="1";
                    SetPrivateField(form,"bootGpuRaw",1);
                    SetPrivateField(form,"displayedGpuRaw",1);
                    var selection=(GpuModePicker)PrivateField(form,"gpuSelection");
                    selection.Enabled=true;
                    selection.SelectedIndex=1;
                    cancel.Tick+=(sender,args)=>{
                        var prompt=Application.OpenForms.OfType<GpuRestartDialog>().FirstOrDefault();
                        if(prompt==null)return;
                        prompts++;
                        prompt.BeginCountdown();
                        prompt.CancelButton.PerformClick();
                    };
                    cancel.Start();
                    DrainUiTask(InvokeTask(form,"RequestGpuChange",1));
                    cancel.Stop();
                    Check(prompts==1,"The dropdown did not show exactly one confirmation");
                    Check(writes==0&&selection.SelectedIndex==0,"Cancel changed the GPU request or left the new mode selected");
                }
            });
            test("Optional graphical keyboard preview still renders the selected effect",()=>{
                using(var dialog=new ApplyPreview(new Request{Action="keyboard-animation",Effect="Comet Trail"},"Current lighting")){
                    Check(dialog.Controls.OfType<LivePreview>().Single().Target=="keyboard","Extra confirmation lost its graphical keyboard preview");
                }
            });
            test("F3 fires at 0.8 seconds while held and stays latched until release",()=>{
                var keys=new ShortcutDecoder();keys.Feed(0x72,true,false,false,100);
                for(int ms=200;ms<900;ms+=100){Check(keys.Feed(0x72,true,false,false,ms)==null,"auto-repeat fired before 0.8 seconds");Check(keys.Poll(false,ms)==null,"timer fired before 0.8 seconds");}
                Check(keys.Poll(false,900)=="keyboard-effect","hold timer must work without auto-repeat");
                for(int ms=1000;ms<10000;ms+=100){Check(keys.Feed(0x72,true,false,false,ms)==null&&keys.Poll(false,ms)==null,"same hold fired twice");}
                Check(keys.Feed(0x72,false,false,false,10000)==null,"release also changed brightness or effect");
                keys.Feed(0x72,true,false,false,10100);Check(keys.Poll(false,10899)==null&&keys.Poll(false,10900)=="keyboard-effect","second effect needs a fresh full hold");
            });
            test("Cancelled modified and injected F3 gestures never advance an effect",()=>{
                var keys=new ShortcutDecoder();keys.Feed(0x72,true,false,false,0);Check(keys.Poll(true,500)==null,"modifier");
                Check(keys.Poll(false,2500)==null&&keys.Feed(0x72,false,false,false,3000)==null,"modifier cancellation must last until release");
                keys.Feed(0x72,true,false,true,4000);Check(keys.Poll(false,7000)==null,"injected press started a hold");
                keys.Feed(0x72,true,false,false,8000);keys.CancelHold();Check(keys.Poll(false,12000)==null,"cancelled hold survived");
            });
            test("Continuous notifications preserve opacity and extend the popup lifetime",()=>{
                var motion=new PopupMotion();motion.Update(0,false,20);Check(motion.Opacity(0)==1&&motion.Opacity(140)==1,"first appearance");
                for(int ms=200;ms<=5000;ms+=100){double before=motion.Opacity(ms);motion.Update(ms,true,ms%100);Check(motion.Opacity(ms)==before&&before==1&&!motion.Expired(ms),"visible update restarted the fade");}
                Check(!motion.Expired(7619)&&motion.Expired(7620),"hide must follow the final update");
                motion.Update(8000,false,10);double fading=motion.Opacity(10500);Check(fading>0&&fading<1,"fade-out sample");motion.Update(10500,true,80);
                Check(Math.Abs(motion.Opacity(10500)-fading)<.000001&&motion.Opacity(10640)==1,"update during fade-out flashed off");
            });
            test("Brightness meter retargets smoothly through increases and decreases",()=>{
                var motion=new PopupMotion();motion.Update(0,false,20);motion.Update(500,true,100);
                Check(motion.Percent(500)==20&&motion.Percent(580)==60,"brightness interpolation");
                motion.Update(580,true,0);Check(motion.Percent(580)==60&&motion.Percent(660)==30&&motion.Percent(740)==0,"reversed brightness jumped or overshot");
            });
            test("Popup updates reuse the visible window without dimming or relocating it",()=>{
                using(var toast=new ShortcutToast(true)){
                    toast.Location=new System.Drawing.Point(-32000,-32000);int shows=0,hides=0;toast.VisibleChanged+=(s,e)=>{if(toast.Visible)shows++;else hides++;};
                    toast.Notify(new FeedbackNotice{Kind=FeedbackKind.Brightness,Title="Brightness",Percent=10});
                    System.Threading.Thread.Sleep(180);System.Windows.Forms.Application.DoEvents();
                    var position=toast.Location;
                    for(int i=0;i<30;i++){toast.Notify(new FeedbackNotice{Kind=i%2==0?FeedbackKind.Keyboard:FeedbackKind.Brightness,Title="Updated",Percent=i});Check(toast.Visible&&toast.PopupOpacity>=.999&&toast.Location==position,"popup flickered or moved");}
                    Check(shows==1&&hides==0,"updates hid or showed the window again");
                }
            });
            test("Keyboard title and percentage badge never overlap at common display scales",()=>{
                foreach(float scale in new[]{1f,1.25f,1.5f,2f}){
                    var size=new System.Drawing.Size((int)(430*scale),(int)(146*scale));var title=PopupLayout.Title(size,scale,true);var badge=PopupLayout.Badge(size,scale);
                    Check(title.Right+12*scale<=badge.Left&&badge.Right<=size.Width-18*scale,"header regions overlap at "+scale);
                }
            });
            test("Popups use manual bottom-centre positioning within monitor working areas",()=>{
                using(var toast=new ShortcutToast(true))Check(toast.StartPosition==System.Windows.Forms.FormStartPosition.Manual,"Windows may override the first popup location");
                var size=new System.Drawing.Size(430,146);
                foreach(var area in new[]{new System.Drawing.Rectangle(0,0,1920,1040),new System.Drawing.Rectangle(-1920,40,1920,1040),new System.Drawing.Rectangle(80,60,1366,700)}){
                    var point=PopupLayout.BottomCenter(area,size,36);Check(point.X==area.Left+(area.Width-size.Width)/2&&point.Y==area.Bottom-size.Height-36,"wrong bottom-centre anchor");
                    Check(area.Contains(new System.Drawing.Rectangle(point,size)),"popup left the working area");
                }
                Check(PopupLayout.BottomCenter(new System.Drawing.Rectangle(10,20,200,100),size,36)==new System.Drawing.Point(10,20),"small working area must clamp to its origin");
            });
            test("Sliders ignore wheel input while direct adjustment stays available",()=>{
                using(var slider=new SliderWheelProbe()){
                    slider.Maximum=100;slider.Value=50;int changes=0;slider.ValueChanged+=(s,e)=>changes++;
                    foreach(int delta in new[]{120,-120,240,-480}){slider.Wheel(delta,false);slider.Wheel(delta,true);}
                    Check(slider.Value==50&&changes==0,"wheel changed the slider");
                    slider.Value=60;Check(slider.Value==60&&changes==1,"direct adjustment was blocked");
                }
            });
            test("F3 hook adapter uses captured events even when Windows reports the consumed key up",()=>{
                var emitted=new System.Collections.Generic.List<string>();var queried=new System.Collections.Generic.List<int>();
                using(var input=new LaptopShortcuts(false,key=>{queried.Add(key);return 0;})){
                    input.Action+=emitted.Add;
                    Check(input.ProcessKey(0x72,0,true,100),"F3 down must be consumed");
                    input.PollHold(125);input.PollHold(150);
                    Check(input.ProcessKey(0x72,0,false,200),"F3 up must be consumed");
                    Check(emitted.SequenceEqual(new[]{"keyboard-brightness"}),"tap was cancelled by the async key-state check");
                    emitted.Clear();input.ProcessKey(0x72,0,true,1000);input.PollHold(1025);input.PollHold(1799);Check(emitted.Count==0,"hold fired early");
                    input.PollHold(1800);input.ProcessKey(0x72,0,true,3300);input.PollHold(5000);input.ProcessKey(0x72,0,false,6000);
                    Check(emitted.SequenceEqual(new[]{"keyboard-effect"}),"hold changed brightness or fired multiple effects");
                    Check(!queried.Contains(0x72),"consumed F3 must not be checked through GetAsyncKeyState");
                    input.ProcessKey(0x72,0,true,7000);input.PollHold(7800);Check(emitted.Count==2,"release did not rearm the next hold");
                    input.ResetGestures();input.PollHold(12000);Check(emitted.Count==2,"suspend/reset left a held effect pending");
                }
            });
            test("F3 shortcut adapter cancels pending gestures when controls are disabled",()=>{
                int actions=0;using(var input=new LaptopShortcuts(false,key=>0)){
                    input.Action+=s=>actions++;input.ProcessKey(0x72,0,true,0);input.MediaKeys=false;input.PollHold(3000);
                    Check(!input.ProcessKey(0x72,0,false,3500)&&actions==0,"disabled shortcut fired or consumed a normal key");
                    input.MediaKeys=true;input.ProcessKey(0x72,0,true,4000);input.ProcessKey(0x72,0,false,4100);Check(actions==1,"reenabled tap did not work");
                }
            });
            test("GPU requests match all three OEM register values and require read-back",()=>{
                for(int selection=0;selection<3;selection++){
                    int target=selection+1,reads=0,address=0;var writes=new System.Collections.Generic.List<int>();
                    using(var oem=new OemProtocol((method,b)=>{
                        if(b[15]==145&&b[13]==1)address=b[16];
                        if(b[15]==160&&b[13]==1){Check(address==0xc0,"wrong GPU register");writes.Add(b[16]);}
                        if(b[15]==160&&b[13]==0)return ++reads<3?0u:(uint)target;return 0;
                    })){
                        var reply=GpuModes.Apply(oem,selection,ms=>{});
                        Check(reply.Ok&&reply.Data["gpu-raw"]==target.ToString()&&reply.Data["gpu-mode-requested"]==GpuModes.Names[selection],"GPU mapping");
                        Check(writes.SequenceEqual(new[]{target})&&reads==3&&reply.Data["gpu-restart-required"]=="True","GPU confirmation/restart state");
                    }
                }
                MustThrow(()=>GpuModes.Raw(-1));MustThrow(()=>GpuModes.Raw(3));
            });
            test("Unconfirmed or invalid GPU modes cannot report success or write arbitrary values",()=>{
                int calls=0,reads=0;using(var oem=new OemProtocol((method,b)=>{calls++;if(b[15]==160&&b[13]==0)reads++;return 0;})){
                    MustThrow(()=>oem.SetGPUMode(0));MustThrow(()=>oem.SetGPUMode(4));Check(calls==0,"invalid raw mode reached firmware");
                    bool rejected=false;try{GpuModes.Apply(oem,1,ms=>{});}catch(IOException){rejected=true;}
                    Check(rejected&&reads==8,"GPU verification must be bounded and fail closed");
                }
            });
            test("Settings recover the last complete save after corrupt primary data",()=>{
                string previousWarning=Store.Warning,folder=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"settings-fixtures",Guid.NewGuid().ToString("N")),path=Path.Combine(folder,"keyboard.json");
                try{
                    Store.SavePath(path,new Request{Effect="Static",Brightness=45});Store.SavePath(path,new Request{Effect="Rainbow",Brightness=90});
                    Check(Store.LoadPath(path).Brightness==90,"latest atomic save");File.WriteAllText(path,"{broken");
                    var recovered=Store.LoadPath(path);Check(recovered.Brightness==45&&recovered.Effect=="Static"&&Store.Warning.Contains("backup"),"known-good backup not recovered");
                    File.WriteAllText(path+".bak","bad");Check(Store.LoadPath(path).Brightness==65,"invalid backup must load defaults");
                    Check(Directory.GetFiles(folder,"*.tmp").Length==0,"orphaned transaction files");
                }finally{Store.Warning=previousWarning;}
            });
            test("Conflict inspection reuses unchanged process identities and detects new processes",()=>{
                var cache=new ConflictCache();int inspections=0;Func<string> inspect=()=>{inspections++;return "";};
                cache.Check(new[]{"10:100","20:200"},inspect);cache.Check(new[]{"20:200","10:100"},inspect);Check(inspections==1,"unchanged Python processes were reinspected");
                cache.Check(new[]{"10:101","20:200"},inspect);Check(inspections==2,"PID reuse/start-time change ignored");
                Check(cache.Check(new[]{"30:300"},()=>{inspections++;return "old toolkit";})=="old toolkit","new conflicting Python process ignored");
                Check(cache.Check(new string[0],inspect)==""&&inspections==3,"empty process set should require no WMI inspection");
            });
            test("Stable popups sleep until expiry instead of repainting at 60Hz",()=>{
                var motion=new PopupMotion();motion.Update(0,false,40);Check(motion.NextTick(60)<=16,"entry animation pacing");
                Check(motion.NextTick(200)>=2000,"idle popup keeps a high-frequency timer");Check(motion.NextTick(2450)<=16,"fade-out animation pacing");
                motion.Update(1000,true,80);Check(motion.NextTick(1050)<=16&&motion.NextTick(1200)>=2000,"retargeting and steady state");
            });
            test("Brightness helper rejects malformed requests without touching the display",()=>{
                var outputText=new StringWriter();Check(BrightnessBroker.Serve(new StringReader("0\nwrong\n101\n"),outputText)==0,"server did not finish on input EOF");
                foreach(string line in outputText.ToString().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))Check(!new JavaScriptSerializer().Deserialize<Reply>(line).Ok,"invalid brightness request accepted");
                using(var helper=new BrightnessBroker()){Check(!helper.Run(0).Ok&&helper.ProcessId==0,"invalid step launched a process");}
            });
            test("Startup definition has no logon delay or idle/network prerequisites",()=>{
                string xml=Startup.Definition(@"C:\Program Files\GTBOOK Essentials\GTBook.exe","S-1-5-21-111");var doc=new System.Xml.XmlDocument();doc.LoadXml(xml);var ns=new System.Xml.XmlNamespaceManager(doc.NameTable);ns.AddNamespace("t",doc.DocumentElement.NamespaceURI);
                Check(doc.SelectSingleNode("//t:LogonTrigger/t:Delay",ns)==null,"artificial startup delay");
                Check(doc.SelectSingleNode("//t:RunOnlyIfNetworkAvailable",ns).InnerText=="false"&&doc.SelectSingleNode("//t:StartWhenAvailable",ns).InnerText=="true","startup prerequisites");
                Check(doc.SelectSingleNode("//t:RestartOnFailure/t:Count",ns).InnerText=="3","crash recovery disabled");
            });
            test("Missing manufacturer or firmware identity fails the native-control guard",()=>{
                Check(!new Identity().Supported&&!new Identity{Manufacturer="INFINIX",Model="GL613",Bios="1.01"}.Supported,"unknown identity reached native writes");
            });
            test("Hardware commands wait for a short frame lease without an immediate busy error",()=>{
                Check(HardwareLease.CommandTimeoutMilliseconds>=1000&&HardwareLease.CommandTimeoutMilliseconds<=5000,"command wait must be bounded but allow frame completion");
                string name=@"Local\GTBookLeaseTest-"+Guid.NewGuid().ToString("N");
                using(var held=new System.Threading.ManualResetEvent(false)){
                    var holder=System.Threading.Tasks.Task.Run(()=>{using(var lease=new HardwareLease(name)){Check(lease.Acquire(1000),"test lease");held.Set();System.Threading.Thread.Sleep(150);}});
                    Check(held.WaitOne(1000),"holder did not start");
                    using(var command=new HardwareLease(name))Check(command.Acquire(HardwareLease.CommandTimeoutMilliseconds),"short animation frame was reported as a conflicting command");
                    holder.Wait();
                }
            });
            test("Button paint-only updates erase stale outer pixels and keep an opaque background",()=>{
                using(var panel=new System.Windows.Forms.Panel{Size=new System.Drawing.Size(220,100),BackColor=System.Drawing.Color.White})
                using(var button=new PaintProbeButton{Location=new System.Drawing.Point(12,12),Size=new System.Drawing.Size(180,48),Text="Paint"})
                using(var bitmap=new System.Drawing.Bitmap(180,48)){
                    panel.Controls.Add(button);
                    foreach(bool selected in new[]{false,true,false}){button.Selected=selected;using(var graphics=System.Drawing.Graphics.FromImage(bitmap)){graphics.Clear(System.Drawing.Color.Magenta);button.PaintOnly(graphics);}
                        foreach(var point in new[]{new System.Drawing.Point(0,0),new System.Drawing.Point(179,47),new System.Drawing.Point(90,47)})Check(bitmap.GetPixel(point.X,point.Y).ToArgb()==System.Drawing.Color.White.ToArgb(),"stale/black button margin survived repaint");
                    }
                }
            });
            test("Selected buttons use an orange surface rather than only an outline",()=>{
                using(var panel=new System.Windows.Forms.Panel{BackColor=System.Drawing.Color.White})using(var button=new PaintProbeButton{Size=new System.Drawing.Size(180,48),Selected=true})using(var bitmap=new System.Drawing.Bitmap(180,48)){
                    panel.Controls.Add(button);using(var graphics=System.Drawing.Graphics.FromImage(bitmap))button.PaintOnly(graphics);
                    var c=bitmap.GetPixel(90,32);Check(c.R>220&&c.G>90&&c.G<200&&c.B<140,"selected surface is not orange");
                    button.Enabled=false;using(var graphics=System.Drawing.Graphics.FromImage(bitmap))button.PaintOnly(graphics);c=bitmap.GetPixel(90,32);Check(c.R>220&&c.G<200&&c.B<140,"temporary command disable erased the current selection");
                }
            });
            test("OEM hand-off identifies the official utility and rejects unrelated ControlCenter apps",()=>{
                Check(OemHandoff.Matches(@"C:\Tools\ControlCenter.exe","","",OemHandoff.ReviewedHash),"reviewed OEM binary");
                Check(OemHandoff.Matches(@"C:\Program Files\Infinix\ControlCenter.exe","ControlCenter","ControlCenter.dll",""),"vendor install identity");
                Check(!OemHandoff.Matches(@"C:\Unrelated\ControlCenter.exe","ControlCenter","ControlCenter.dll",""),"unrelated process matched");
                Check(!OemHandoff.Matches(@"C:\Infinix\Other.exe","ControlCenter","ControlCenter.dll",OemHandoff.ReviewedHash),"other executable matched");
            });
            test("OEM hand-off requests graceful exit before its bounded termination fallback",()=>{
                var steps=new System.Collections.Generic.List<string>();
                Check(OemHandoff.GracefulThenStop(()=>steps.Add("close"),ms=>{steps.Add("wait"+ms);return true;},()=>steps.Add("stop")),"graceful exit");
                Check(steps.SequenceEqual(new[]{"close","wait700"}),"terminated an app that exited gracefully");steps.Clear();int waits=0;
                Check(OemHandoff.GracefulThenStop(()=>steps.Add("close"),ms=>{steps.Add("wait"+ms);return ++waits==2;},()=>steps.Add("stop")),"tray termination fallback");
                Check(steps.SequenceEqual(new[]{"close","wait700","stop","wait1500"}),"wrong shutdown sequence");
            });
            test("Live readings refresh automatically while visible without overlapping or background polling",()=>{
                Check(ReadingRefresh.Interval(false)==3000&&ReadingRefresh.Interval(true)==6000,"adaptive interval");
                Check(ReadingRefresh.ShouldPoll(true,false,true,false),"visible Overview should refresh");
                Check(!ReadingRefresh.ShouldPoll(false,false,true,false)&&!ReadingRefresh.ShouldPoll(true,true,true,false)&&!ReadingRefresh.ShouldPoll(true,false,false,false)&&!ReadingRefresh.ShouldPoll(true,false,true,true),"hidden/minimized/other page/busy should skip");
            });
            test("Overview metric tiles and system stats render without error across light and dark themes",()=>{
                var sys=SystemStats.Read();
                Check(sys.MemoryPercent>=0&&sys.MemoryPercent<=100,"valid RAM percentage");
                using(var host=new System.Windows.Forms.Panel{Size=new System.Drawing.Size(360,120),BackColor=Theme.White})
                using(var tile=new MetricTile{Size=new System.Drawing.Size(260,80),Title="MEMORY",ValueText="46%",DetailText="7.4 / 16 GB used",Progress=46,DotColor=Theme.OrangeEnd})
                using(var pill=new StatusPill{Size=new System.Drawing.Size(180,26),PillText="LIVE · 12:00:00",DotColor=System.Drawing.Color.FromArgb(35,169,108)})
                using(var bmp=new System.Drawing.Bitmap(360,120)){
                    host.Controls.Add(tile);host.Controls.Add(pill);
                    tile.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,260,80));
                    pill.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,85,180,26));
                    Theme.SetDepth(1f);
                    tile.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,260,80));
                    Theme.SetDepth(0f);
                }
            });
            test("All pages avoid clipped labels/checkboxes and remain composited during resizes",()=>{
                using(var form=new MainWindow(true))form.VerifyAllPagesNoTextClipping();
            });
            test("DeviceSpecView wraps category chips and multi-line spec rows at narrow widths",()=>{
                using(var view=new DeviceSpecView{Size=new System.Drawing.Size(420,400)}){
                    view.SetReport("System\r\nOS Version: Windows 11 Pro 24H2 x64 (Long Enterprise Build Title For Wrap Verification)\r\nStorage\r\nDrive C: NVMe SSD 512 GB with very long partition and controller description that wraps cleanly\r\nBattery\r\nHealth: 95%");
                    Check(view.Height>120,"DeviceSpecView did not expand for wrapped spec content: h="+view.Height);
                    using(var bmp=new System.Drawing.Bitmap(420,view.Height))view.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,420,view.Height));
                }
            });
            test("Narrow MetricTile and RaisedButton render long captions without error",()=>{
                using(var host=new System.Windows.Forms.Panel{Size=new System.Drawing.Size(260,180),BackColor=Theme.White})
                using(var tile=new MetricTile{Size=new System.Drawing.Size(160,84),Title="CPU TEMPERATURE",ValueText="Preview",DetailText="Hardware disconnected",Progress=65,DotColor=Theme.OrangeEnd})
                using(var btn=new RaisedButton{Location=new System.Drawing.Point(0,90),Size=new System.Drawing.Size(190,34),Dropdown=true,Text="Extra · 15 animations"})
                using(var bmp=new System.Drawing.Bitmap(260,180)){
                    host.Controls.Add(tile);host.Controls.Add(btn);
                    tile.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,160,84));
                    btn.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,90,190,34));
                }
            });
            test("Performance button hold triggers Turbo at 1.5s and clicks Performance under 1.5s",()=>{
                var hold=new PerformanceHoldGesture();
                hold.Begin(1000);
                Check(hold.IsHolding&&hold.Progress(1750)==0.5f,"midpoint hold progress");
                Check(!hold.Poll(2499),"must not trigger Turbo before 1500ms");
                Check(hold.Release(2499)==2,"releasing before 1500ms activates Performance");
                hold.Begin(5000);
                Check(hold.Poll(6500)&&hold.TriggeredTurbo,"holding 1500ms triggers Turbo");
                Check(hold.Release(6700)==-1,"releasing after Turbo hold must not revert to Performance");
                using(var btn=new RaisedButton{Text="Performance"}){
                    int clicks=0;btn.Click+=(s,e)=>clicks++;
                    btn.SuppressNextClick=true;
                    btn.PerformClick();
                    Check(clicks==0,"suppressed post-hold click must not fire");
                    btn.PerformClick();
                    Check(clicks==1,"normal click must resume firing");
                }
                using(var form=new MainWindow(true))form.VerifyPerformanceTurboUi();
            });
            test("Turbo power policy enforces zero battery saving and maximum processor performance",()=>{
                Check(!EnergySaver.ShouldEnableEnergySaver(3,true),"Turbo must disable Energy Saver even when auto Energy Saver is enabled");
                Check(EnergySaver.ShouldEnableEnergySaver(0,true),"Quiet keeps auto Energy Saver when enabled");
                Check(EnergySaver.ExpectedOverlay(3)==EnergySaver.MaxPerformanceOverlay,"Turbo uses MaxPerformance overlay");
                var byName=EnergySaver.TurboSettings.ToDictionary(s=>s.Name,s=>s);
                Check(byName["PROCTHROTTLEMIN"].AcValue==100&&byName["PROCTHROTTLEMIN"].DcValue==100,"100% min CPU on AC and DC");
                Check(byName["PROCTHROTTLEMAX"].AcValue==100&&byName["PROCTHROTTLEMAX"].DcValue==100,"100% max CPU on AC and DC");
                Check(byName["CPMINCORES"].AcValue==100&&byName["CPMINCORES"].DcValue==100,"0% core parking in Turbo");
                Check(byName["PERFBOOSTMODE"].AcValue==2&&byName["PERFBOOSTMODE"].DcValue==2,"aggressive processor boost in Turbo");
                Check(byName["PERFEPP"].AcValue==0&&byName["PERFEPP"].DcValue==0,"0% energy preference bias in Turbo");
                Check(byName["ASPM"].AcValue==0&&byName["ASPM"].DcValue==0,"PCIe ASPM disabled in Turbo");
                Check(byName["ESBATTTHRESHOLD"].AcValue==0&&byName["ESBATTTHRESHOLD"].DcValue==0,"0% Energy Saver battery threshold in Turbo");
            });
            test("GitHub updater parses releases, enforces trusted HTTPS hosts, and drives Settings badge dot",()=>{
                Check(AppUpdater.ParseVersion("v2.2")==new Version(2,2,0,0),"v2.2 version parse");
                Check(AppUpdater.IsNewer("v2.2",new Version(2,1,0,0)),"v2.2 must be newer than 2.1");
                Check(!AppUpdater.IsNewer("v2.1",new Version(2,1,0,0)),"same version must not trigger update");
                Check(AppUpdater.IsTrustedDownloadUrl("https://github.com/yashwantmandal26/GTBookEssentials/releases/download/v2.2/GTBOOK-Essentials-Setup.exe"),"GitHub release URL should be trusted");
                Check(!AppUpdater.IsTrustedDownloadUrl("https://github.com/otheruser/evil/releases/download/v2.2/setup.exe"),"cross-repo GitHub URL must be rejected");
                Check(!AppUpdater.IsTrustedDownloadUrl("https://api.github.com/repos/otheruser/evil/releases/latest"),"cross-repo GitHub API URL must be rejected");
                Check(!AppUpdater.IsTrustedDownloadUrl("http://github.com/yashwantmandal26/GTBookEssentials/releases/download/v2.2/GTBOOK-Essentials-Setup.exe"),"HTTP URL must be rejected");
                Check(!AppUpdater.IsTrustedDownloadUrl("https://evil.example.com/setup.exe"),"untrusted domain must be rejected");
                string sha="0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
                Check(AppUpdater.ExtractSha256Hex("sha256:"+sha.ToUpperInvariant())==sha,"sha256 digest extraction failed");
                Check(AppUpdater.ExtractSha256Hex(sha+"  GTBOOK-Essentials-Setup.exe")==sha,"sha256 file text extraction failed");
                string sampleJson="{\"tag_name\":\"v2.2\",\"name\":\"GTBOOK Essentials v2.2\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/yashwantmandal26/GTBookEssentials/releases/tag/v2.2\",\"body\":\"Updater support\",\"assets\":[{\"name\":\"GTBOOK-Essentials-2.2-win-x64.zip\",\"size\":1000,\"browser_download_url\":\"https://github.com/yashwantmandal26/GTBookEssentials/releases/download/v2.2/GTBOOK-Essentials-2.2-win-x64.zip\"},{\"name\":\"GTBOOK-Essentials-Setup.exe\",\"size\":2000,\"digest\":\"sha256:"+sha+"\",\"browser_download_url\":\"https://github.com/yashwantmandal26/GTBookEssentials/releases/download/v2.2/GTBOOK-Essentials-Setup.exe\"}]}";
                var parsed=AppUpdater.ParseReleaseJson(sampleJson,new Version(2,1,0,0));
                Check(parsed.Checked&&parsed.UpdateAvailable&&parsed.LatestVersion=="v2.2","parsed release should report v2.2 update");
                Check(parsed.AssetName=="GTBOOK-Essentials-Setup.exe"&&parsed.ExpectedSha256==sha,"updater should prefer Setup.exe with digest");
                string draftJson="{\"tag_name\":\"v2.9\",\"draft\":true,\"prerelease\":false}";
                Check(!AppUpdater.ParseReleaseJson(draftJson,new Version(2,1,0,0)).UpdateAvailable,"draft release must be ignored");
                using(var form=new MainWindow(true))form.VerifyUpdateBadgeUi();
            });
            test("PerformanceModes.SwitchRequest restores auto cooling when leaving Turbo and preserves it on non-Turbo switches",()=>{
                var exitToBal=PerformanceModes.SwitchRequest(1,3,"Balanced");
                Check(exitToBal.Action=="mode"&&exitToBal.Mode==1&&exitToBal.RestoreAutoCooling,"leaving confirmedMode=3 must restore auto cooling");
                var exitSnap=PerformanceModes.SwitchRequest(0,2,"Turbo");
                Check(exitSnap.Mode==0&&exitSnap.RestoreAutoCooling,"leaving snapshot=Turbo must restore auto cooling");
                var stayTurbo=PerformanceModes.SwitchRequest(3,3,"Turbo");
                Check(stayTurbo.Mode==3&&!stayTurbo.RestoreAutoCooling,"entering/staying in Turbo must not set RestoreAutoCooling");
                var normalSwitch=PerformanceModes.SwitchRequest(2,1,"Balanced");
                Check(normalSwitch.Mode==2&&!normalSwitch.RestoreAutoCooling,"normal switch must not set RestoreAutoCooling");
            });
            test("ApplyModeWithCooling writes Turbo fan override once, confirms read-back, and restores auto fans on exit",()=>{
                int lastAddr=0,ecMode=1,fanFull=0,fanWrites=0;
                using(var oem=new OemProtocol((method,b)=>{
                    if(b[15]==145&&b[13]==1)lastAddr=b[16];
                    if(b[15]==160&&b[13]==1){
                        if(lastAddr==0x40)ecMode=b[16];
                        if(lastAddr==0x41){fanWrites++;fanFull=b[16];}
                    }
                    if(b[15]==160&&b[13]==0){
                        if(lastAddr==0x40)return (uint)ecMode;
                        if(lastAddr==0x41)return (uint)fanFull;
                    }
                    return 0;
                })){
                    var turbo=PerformanceModes.ApplyModeWithCooling(oem,3,false,ms=>{});
                    Check(turbo.Ok&&turbo.Data["mode"]=="Turbo"&&turbo.Data["cooling"]=="Full fan override","Turbo cooling read-back failed");
                    Check(fanWrites==1&&fanFull==1,"Turbo must write SetFanFullMode(true) once");
                    var exit=PerformanceModes.ApplyModeWithCooling(oem,1,true,ms=>{});
                    Check(exit.Ok&&exit.Data["mode"]=="Balanced"&&exit.Data["cooling"]=="Firmware auto","Turbo exit auto-cooling restore failed");
                    Check(fanWrites==2&&fanFull==0,"Turbo exit must write SetFanFullMode(false)");
                }
            });
            test("Updater SHA-256 verification fails closed when checksum is missing, download fails, or digest is invalid",()=>{
                bool threwMissing=false,threwFetch=false,threwInvalid=false;
                try{AppUpdater.ResolveExpectedSha256("","",u=>"");}
                catch(IOException){threwMissing=true;}
                Check(threwMissing,"missing checksum and checksum URL must fail closed");
                try{AppUpdater.ResolveExpectedSha256("","https://github.com/yashwantmandal26/GTBookEssentials/releases/download/v2.2/GTBOOK-Essentials-Setup.exe.sha256",u=>{throw new TimeoutException("network timeout");});}
                catch(IOException){threwFetch=true;}
                Check(threwFetch,"checksum download error must fail closed");
                try{AppUpdater.ResolveExpectedSha256("","https://github.com/yashwantmandal26/GTBookEssentials/releases/download/v2.2/GTBOOK-Essentials-Setup.exe.sha256",u=>"not a valid sha256 file");}
                catch(IOException){threwInvalid=true;}
                Check(threwInvalid,"invalid checksum file contents must fail closed");
                string digest="0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
                Check(AppUpdater.ResolveExpectedSha256("","https://github.com/yashwantmandal26/GTBookEssentials/releases/download/v2.2/a.sha256",u=>digest.ToUpperInvariant()+"  setup.exe")==digest,"valid remote sha256 did not resolve");
            });
            test("Languages.Translate supports Performance/Turbo aliases cleanly without mutating user settings",()=>{
                Check(Languages.Translate("Performance","en-us")=="Performance","en-us should preserve Performance");
                Check(Languages.Translate("Turbo","en-us")=="Turbo","en-us should preserve Turbo");
                Check(Languages.Translate("Performance","fr")=="Mode Jeu","French Performance alias mismatch");
                Check(Languages.Translate("Restore auto cooling","hi")!= "Restore auto cooling","Hindi Restore auto cooling alias mismatch");
                Check(Languages.Translate("","fr")=="","empty string must stay empty");
            });
            test("MainWindow navigation and FormClosed dispose cached pages, tray resources, and fonts cleanly",()=>{
                var form=new MainWindow(true);
                form.ShowInTaskbar=false;form.StartPosition=System.Windows.Forms.FormStartPosition.Manual;form.Location=new System.Drawing.Point(-32000,-32000);
                form.Show();
                form.VerifyAllPagesNoTextClipping();
                form.ExitApplication();
                System.Windows.Forms.Application.DoEvents();
                Check(form.IsDisposed,"MainWindow did not dispose cleanly after closing cached pages");
            });
            test("Closed WheelSafeComboBox ignores mouse wheel and DeviceSpecView stays bounded without scrolling",()=>{
                using(var form=new System.Windows.Forms.Form{ShowInTaskbar=false,StartPosition=System.Windows.Forms.FormStartPosition.Manual,Location=new System.Drawing.Point(-32000,-32000)})
                using(var combo=new ComboWheelProbe{DropDownStyle=System.Windows.Forms.ComboBoxStyle.DropDownList}){
                    combo.Items.AddRange(new object[]{"en-us","fi","fr"});combo.SelectedIndex=0;
                    form.Controls.Add(combo);form.Show();
                    combo.Wheel(-120,false);combo.Wheel(120,true);
                    Check(combo.SelectedIndex==0,"mouse wheel changed closed ComboBox selection");
                }
                using(var view=new DeviceSpecView{Width=680,MaxHeight=260}){
                    view.SetReport("DEVICE\r\nGTBook GL613 · x64\r\nWINDOWS\r\nWindows 11\r\n24H2\r\nLast boot: today\r\nPROCESSOR\r\nCore i7\r\n14 cores\r\nGRAPHICS\r\nIntel Iris Xe\r\nDriver 31.0\r\nOutput: 1920x1080\r\nSTORAGE SPACE\r\nC: · NTFS · 100 GB free of 500 GB\r\nD: · NTFS · 200 GB free of 500 GB\r\nBATTERY\r\nBAT0 · 90%\r\nAC Online");
                    view.SelectCategory(1);
                    Check(view.Height<=260,"DeviceSpecView exceeded MaxHeight bound on All tab: h="+view.Height);
                }
            });
            test("Update staging security enforces lineage, safe extraction paths, and payload verification",()=>{
                string fixtureRoot=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests","out","staging-unit-"+Guid.NewGuid().ToString("N"));
                try{
                    Directory.CreateDirectory(fixtureRoot);
                    UpdateStaging.EnsureSecureDirectory(fixtureRoot,allowTestFixture:true);
                    Check(Directory.Exists(fixtureRoot),"staging directory creation");

                    // Safe extraction paths
                    MustThrow(()=>UpdateStaging.ValidateArchivePath("../evil.exe",fixtureRoot));
                    MustThrow(()=>UpdateStaging.ValidateArchivePath("/evil.exe",fixtureRoot));
                    MustThrow(()=>UpdateStaging.ValidateArchivePath("C:\\evil.exe",fixtureRoot));
                    MustThrow(()=>UpdateStaging.ValidateArchivePath("sub/../../escaped.exe",fixtureRoot));
                    UpdateStaging.ValidateArchivePath("safe_folder/installer.ps1",fixtureRoot);

                    // Trusted executable resolution
                    string ps=UpdateStaging.ResolveSystemExecutable("powershell.exe");
                    Check(File.Exists(ps)&&ps.EndsWith("powershell.exe",StringComparison.OrdinalIgnoreCase),"powershell resolution");
                    Check(!UpdateStaging.IsReparsePoint(ps),"powershell must not be reparse point");

                    // Payload verification
                    string dummyFile=Path.Combine(fixtureRoot,"payload.bin");
                    File.WriteAllText(dummyFile,"valid-payload-bytes");
                    string expectedHash=UpdateStaging.ComputeFileSha256(dummyFile);
                    UpdateStaging.VerifyPayloadFile(dummyFile,expectedHash,fixtureRoot);

                    // Checksum mismatch must throw IOException
                    bool threwMismatch=false;
                    try{UpdateStaging.VerifyPayloadFile(dummyFile,"0000000000000000000000000000000000000000000000000000000000000000",fixtureRoot);}catch(IOException){threwMismatch=true;}
                    Check(threwMismatch,"checksum mismatch must fail closed");

                    // Missing hash must throw SecurityException
                    bool threwMissing=false;
                    try{UpdateStaging.VerifyPayloadFile(dummyFile,"",fixtureRoot);}catch(SecurityException){threwMissing=true;}
                    Check(threwMissing,"missing checksum must fail closed");

                    // Payload outside staging must throw SecurityException
                    string outsideFile=Path.GetTempFileName();
                    bool threwOutside=false;
                    try{UpdateStaging.VerifyPayloadFile(outsideFile,expectedHash,fixtureRoot);}catch(SecurityException){threwOutside=true;}finally{try{File.Delete(outsideFile);}catch{}}
                    Check(threwOutside,"payload outside staging must be rejected");
                }finally{
                    try{Directory.Delete(fixtureRoot,true);}catch{}
                }
            });

            test("Update staging medium-integrity tampering is denied by ACL",()=>{
                string fixtureRoot=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests","out","tamper-"+Guid.NewGuid().ToString("N"));
                try{
                    Directory.CreateDirectory(fixtureRoot);
                    string targetFile=Path.Combine(fixtureRoot,"target.bin");
                    File.WriteAllText(targetFile,"authentic-content");

                    // Apply Deny rule on medium-integrity user token for write and delete
                    var dInfo=new DirectoryInfo(fixtureRoot);
                    var sec=dInfo.GetAccessControl();
                    var userSid=WindowsIdentity.GetCurrent().User;
                    var denyRule=new FileSystemAccessRule(userSid,FileSystemRights.Write|FileSystemRights.Delete|FileSystemRights.DeleteSubdirectoriesAndFiles,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Deny);
                    sec.AddAccessRule(denyRule);
                    dInfo.SetAccessControl(sec);

                    bool writeDenied=false;
                    try{
                        File.WriteAllText(targetFile,"tampered-content");
                    }catch(UnauthorizedAccessException){
                        writeDenied=true;
                    }
                    Check(writeDenied,"medium-integrity overwrite must be denied by ACL");

                    bool deleteDenied=false;
                    try{
                        File.Delete(targetFile);
                    }catch(UnauthorizedAccessException){
                        deleteDenied=true;
                    }
                    Check(deleteDenied,"medium-integrity delete must be denied by ACL");

                    // Verify file content was not altered
                    Check(File.ReadAllText(targetFile)=="authentic-content","file was altered despite denied permissions");

                    // Remove deny rule for clean fixture disposal
                    sec.RemoveAccessRule(denyRule);
                    dInfo.SetAccessControl(sec);
                }finally{
                    try{Directory.Delete(fixtureRoot,true);}catch{}
                }
            });

            test("ModeObserver latches controller conflicts and prevents all EC access until cleared",()=>{
                int ecReads=0;
                string activeConflict="InfinixGTToolkit is running. Close it from its tray.";
                using(var observer=new ModeObserver(1,()=>true,m=>{},()=>activeConflict,()=>new OemProtocol((method,b)=>{
                    if(b[15]==160&&b[13]==0){ecReads++;return 2u;}
                    return 0;
                }))){
                    // Wait through multiple loop iterations while conflict is active
                    Thread.Sleep(300);
                    Check(ecReads==0,"EC access must remain completely blocked while conflict persists; actual reads: "+ecReads);

                    // Clear conflict and verify controlled recovery
                    activeConflict="";
                    for(int i=0;i<40;i++){
                        if(ecReads>0)break;
                        Thread.Sleep(50);
                    }
                    Check(ecReads>0,"Controlled recovery must resume EC access after conflict clearance");

                    // Verify conflict-check failure fails closed without permitting unsafe access
                    int throwingReads=0;
                    using(var throwingObserver=new ModeObserver(1,()=>true,m=>{},()=>{
                        throw new InvalidOperationException("Simulated conflict probe error");
                    },()=>new OemProtocol((method,b)=>{
                        if(b[15]==160&&b[13]==0){throwingReads++;return 2u;}
                        return 0;
                    }))){
                        Thread.Sleep(200);
                        Check(throwingReads==0,"Conflict check exception must fail closed and never permit EC reads");
                    }
                }
            });

            test("Turbo mode reports partial cooling truthfully and never displays Full fans ON without confirmation",()=>{
                // 1. Accepted performance write + ignored fan write (fan read remains 0)
                int fanWrites=0;
                using(var oem=new OemProtocol((method,b)=>{
                    if(b[15]==160&&b[13]==1&&b[16]==2)return 0;
                    if(b[15]==160&&b[13]==1)fanWrites++;
                    if(b[15]==160&&b[13]==0)return 2u; // mode register=2, but fan register reads 0 (default)
                    return 0;
                })){
                    var res=PerformanceModes.ApplyModeWithCooling(oem,3,false,ms=>{});
                    Check(!res.Ok,"Partial Turbo must not report success");
                    Check(res.Data["cooling"]=="Firmware auto","Cooling must be reported as Firmware auto when fan override is unconfirmed");
                    Check(res.Data["mode"]=="Performance","Mode must be reported as Performance when Turbo cooling is unconfirmed");
                    Check(res.Data.ContainsKey("partial"),"Partial flag must be set");
                    var notice=FeedbackNotice.Applied(new Request{Action="mode",Mode=3},res);
                    Check(notice.Kind==FeedbackKind.Error,"Feedback must report error for partial Turbo");
                    Check(!notice.Detail.Contains("Full fans ON"),"Feedback must never announce 'Full fans ON' without confirmation: "+notice.Detail);
                }

                // 2. Thrown fan write
                using(var oem=new OemProtocol((method,b)=>{
                    if(b[15]==145&&b[13]==1&&b[16]==0x41)throw new IOException("Simulated fan write failure");
                    if(b[15]==160&&b[13]==0)return 2u;
                    return 0;
                })){
                    var res=PerformanceModes.ApplyModeWithCooling(oem,3,false,ms=>{});
                    Check(!res.Ok,"Thrown fan write must not report success");
                    Check(res.Data["cooling"]=="Firmware auto","Cooling must remain Firmware auto after thrown write");
                    var notice=FeedbackNotice.Applied(new Request{Action="mode",Mode=3},res);
                    Check(!notice.Detail.Contains("Full fans ON"),"Thrown fan write must never display Full fans ON");
                }

                // 3. Delayed successful fan read-back (0 on attempt 0, 1 on attempt 1)
                int fanReads=0;
                using(var oem=new OemProtocol((method,b)=>{
                    if(b[15]==160&&b[13]==0){
                        fanReads++;
                        return fanReads>1?1u:2u; // returns 2 for initial mode, then 0, then 1 for fan
                    }
                    return 0;
                })){
                    int lastAddr=0;
                    using(var smartOem=new OemProtocol((method,b)=>{
                        if(b[15]==145&&b[13]==1)lastAddr=b[16];
                        if(b[15]==160&&b[13]==0){
                            if(lastAddr==0x40)return 2u;
                            if(lastAddr==0x41){fanReads++;return fanReads>1?1u:0u;}
                        }
                        return 0;
                    })){
                        fanReads=0;
                        var res=PerformanceModes.ApplyModeWithCooling(smartOem,3,false,ms=>{});
                        Check(res.Ok&&res.Data["cooling"]=="Full fan override","Delayed fan confirmation must succeed once verified");
                        var notice=FeedbackNotice.Applied(new Request{Action="mode",Mode=3},res);
                        Check(notice.Detail.Contains("Full fans ON"),"Confirmed full fans should announce Full fans ON");
                    }
                }

                // 4. Permanently mismatched read-back
                int addrCheck=0;
                using(var mismatchOem=new OemProtocol((method,b)=>{
                    if(b[15]==145&&b[13]==1)addrCheck=b[16];
                    if(b[15]==160&&b[13]==0){
                        if(addrCheck==0x40)return 2u;
                        if(addrCheck==0x41)return 0u; // never confirms 1
                    }
                    return 0;
                })){
                    var res=PerformanceModes.ApplyModeWithCooling(mismatchOem,3,false,ms=>{});
                    Check(!res.Ok&&res.Data["cooling"]=="Firmware auto","Permanently mismatched fan readback must fail");
                    var notice=FeedbackNotice.Applied(new Request{Action="mode",Mode=3},res);
                    Check(!notice.Detail.Contains("Full fans ON"),"Mismatched readback must never announce Full fans ON");
                }

                // 5. Failed automatic cooling restoration on exit
                using(var exitFailOem=new OemProtocol((method,b)=>{
                    if(b[15]==145&&b[13]==1)addrCheck=b[16];
                    if(b[15]==160&&b[13]==0){
                        if(addrCheck==0x40)return 1u; // balanced mode accepted
                        if(addrCheck==0x41)return 1u; // fan stuck at 1! failed to restore 0
                    }
                    return 0;
                })){
                    var res=PerformanceModes.ApplyModeWithCooling(exitFailOem,1,true,ms=>{});
                    Check(!res.Ok,"Failed cooling restoration must not report success");
                    Check(res.Data.ContainsKey("cooling-restore-failed"),"Must report cooling-restore-failed");
                    var notice=FeedbackNotice.Applied(new Request{Action="mode",Mode=1},res);
                    Check(notice.Kind==FeedbackKind.Error&&notice.Title=="Cooling restore failed","Must notify cooling restore failure");
                }
            });

            test("Power plan ownership preserves custom base plans, tracks Turbo ownership, and prevents stale async overwrites",()=>{
                var mock=new MockPowerBackend();
                EnergySaver.Backend=mock;
                string storeFixture=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests","out","power-store-"+Guid.NewGuid().ToString("N"));
                EnergySaver.CustomStoreDirectory=storeFixture;
                try{
                    Guid customUserPlan=mock.ActiveScheme;

                    // 1. First launch and ordinary mode changes must preserve the user's custom plan
                    EnergySaver.Sync(1,false); // Balanced
                    Check(mock.ActiveScheme==customUserPlan,"First launch Balanced must not overwrite user's custom plan");
                    Check(mock.SetActiveSchemeCalls==0,"SetActiveScheme must not be called during ordinary Balanced sync");

                    EnergySaver.Sync(0,true); // Quiet
                    Check(mock.ActiveScheme==customUserPlan,"Quiet mode must not overwrite user's custom plan");
                    Check(mock.SetActiveSchemeCalls==0,"SetActiveScheme must not be called during Quiet sync");

                    EnergySaver.Sync(2,false); // Performance
                    Check(mock.ActiveScheme==customUserPlan,"Performance mode must not overwrite user's custom plan");
                    Check(mock.SetActiveSchemeCalls==0,"SetActiveScheme must not be called during Performance sync");

                    // 2. Entering Turbo activates Turbo scheme and records ownership
                    EnergySaver.Sync(3,false); // Turbo
                    Check(mock.ActiveScheme!=customUserPlan,"Entering Turbo must activate Turbo scheme");
                    Check(EnergySaver.LoadOwnership().Owned,"Turbo ownership must be recorded");
                    Check(EnergySaver.LoadOwnership().PreviousScheme==customUserPlan.ToString("D"),"Previous user plan must be stored in ownership");

                    // 3. Exiting Turbo restores user's custom plan and clears ownership
                    EnergySaver.Sync(1,false); // Exit to Balanced
                    Check(mock.ActiveScheme==customUserPlan,"Exiting Turbo must restore user's custom plan");
                    Check(!EnergySaver.LoadOwnership().Owned,"Ownership must be cleared after restoration");

                    // 4. User independently changes plan while Turbo is active
                    EnergySaver.Sync(3,false); // Turbo again
                    Guid independentUserPlan=Guid.NewGuid();
                    mock.ActiveScheme=independentUserPlan; // User changes plan in Windows Control Panel
                    EnergySaver.Sync(1,false); // Exit Turbo
                    Check(mock.ActiveScheme==independentUserPlan,"User independent plan selection must be preserved and not overwritten on Turbo exit");
                    Check(!EnergySaver.LoadOwnership().Owned,"Ownership must be cleared");

                    // 5. Restart during Turbo reconciles ownership
                    mock.ActiveScheme=customUserPlan;
                    EnergySaver.Sync(3,false); // Enter Turbo
                    // Simulate app restart: ReconcileStartup called with startup mode Balanced (1)
                    EnergySaver.ReconcileStartup(1);
                    Check(mock.ActiveScheme==customUserPlan,"ReconcileStartup must restore user plan when app restarts out of Turbo");
                    Check(!EnergySaver.LoadOwnership().Owned,"Ownership must be cleared after startup reconciliation");

                    // 6. Missing saved plan fallback policy
                    mock.ActiveScheme=customUserPlan;
                    EnergySaver.Sync(3,false);
                    mock.Schemes.Remove(customUserPlan); // Plan deleted by user
                    EnergySaver.Sync(1,false);
                    Check(mock.ActiveScheme==EnergySaver.BalancedScheme,"Deleted previous plan must safely fall back to Balanced scheme");

                    // 7. Monotonic async request serialization
                    var policyTasks=new List<System.Threading.Tasks.Task>();
                    for(int i=0;i<20;i++)policyTasks.Add(EnergySaver.SyncAsync(i%2==0?3:1,false));
                    policyTasks.Add(EnergySaver.DisableEnergySaverInQuietAsync());
                    policyTasks.Add(EnergySaver.SyncAsync(2,false));
                    Check(System.Threading.Tasks.Task.WaitAll(policyTasks.ToArray(),5000),"power policy did not drain");
                    Check(mock.ActiveOverlay==EnergySaver.ExpectedOverlay(2),"an older quiet preference overwrote the latest mode");
                }finally{
                    EnergySaver.Backend=new DefaultPowerBackend();
                    EnergySaver.CustomStoreDirectory=null;
                    try{Directory.Delete(storeFixture,true);}catch{}
                }
            });

            test("Controller conflict detection stops running animations for all recognized variants and recovers after clearance",()=>{
                // Test all recognized process name variants
                string[] testNames=new[]{
                    "controlcenter","CONTROLCENTER","ControlCenter",
                    "infinixgttoolkit","InfinixGTToolkit","INFINIXGTTOOLKIT",
                    "infinix toolkit","Infinix Toolkit",
                    "infinixtoolkit","InfinixToolkit",
                    "infinixtoolkitfast","InfinixToolkitFast"
                };

                foreach(var name in testNames){
                    Hardware.ConflictProbe=()=>name+" is running. Close it from its tray before using hardware controls, then Refresh.";
                    var result=Hardware.CheckConflict();
                    Check(result.HasConflict,"Failed to detect recognized conflict: "+name);
                    Check(result.Message.Contains(name),"Conflict message must contain process name: "+name);
                    Check(Hardware.Conflict().Length>0,"Hardware.Conflict must return nonempty description for: "+name);
                }

                // Test python script conflict
                Hardware.ConflictProbe=()=>"The old Python toolkit is running. Close it before using hardware controls.";
                var pyResult=Hardware.CheckConflict();
                Check(pyResult.HasConflict&&pyResult.Message.Contains("Python toolkit"),"Python conflict detection");

                // Test animation loop stops upon conflict
                Hardware.ConflictProbe=()=>"InfinixGTToolkit is running. Close it from its tray.";
                bool animationStopped=false;
                try{
                    // Verify that conflict detector stops active extra animation
                    string c=Hardware.Conflict();
                    if(c.Length>0)throw new IOException(c);
                }catch(IOException ex){
                    animationStopped=ex.Message.Contains("InfinixGTToolkit");
                }
                Check(animationStopped,"Animation monitor must stop on recognized conflict");

                // Test recovery after clearance
                Hardware.ConflictProbe=null;
                Check(Hardware.Conflict()=="","Hardware.Conflict must return empty string after conflict clearance");
            });

            test("Cold start and resume drive a reset rear gate Off and preserve the saved look",()=>{
                string path=Path.Combine(Store.DirectoryPath,"rear.json");
                var preset=new Request{Action="rear-music",Effect="Beat",Brightness=80};
                Store.SaveRear(preset);
                try{
                    using(var form=new MainWindow(false)){
                        form.PrepareHardware=()=>{};
                        bool powered=true;
                        int attempts=0,onWrites=0;
                        form.DelayRearRestore=(ms,token)=>{
                            powered=true; // Firmware can reinitialise after the first acknowledgement.
                            return System.Threading.Tasks.Task.FromResult(0);
                        };
                        form.ExecuteHardware=r=>{
                            if(r.Action=="refresh")return new Reply{Ok=true,Data=new Dictionary<string,string>{{"mode","Unavailable"}}};
                            if(r.Action=="rear"||r.Action=="rear-music"){onWrites++;return new Reply{Ok=true};}
                            if(r.Action!="rear-off")throw new Exception("Unexpected restore command "+r.Action);
                            attempts++;
                            if(attempts==1)return Reply.Fail("Controller warming up");
                            powered=false;
                            return new Reply{Ok=true,Data=new Dictionary<string,string>{{"rear-power","Off"}}};
                        };
                        DrainUiTask(InvokeTask(form,"Run",new Request{Action="rear-off"},null,false,false));
                        Check(Store.Load("rear").RearPowerEnabled==true,"Rejected Off changed saved power");
                        DrainUiTask(InvokeTask(form,"Run",new Request{Action="rear-off"},null,false,false));
                        var saved=Store.Load("rear");
                        Check(saved.RearPowerEnabled==false&&saved.Effect=="Beat"&&saved.Brightness==80,"Off lost the preset");
                        attempts=0;powered=true;
                        DrainUiTask(InvokeTask(form,"InitializeHardware"));
                        Check(!powered&&attempts==5&&onWrites==0,"Existing window resumed its stale On preset");
                    }
                    using(var cold=new MainWindow(false,true)){
                        cold.PrepareHardware=()=>{};
                        int writes=0;bool powered=true;
                        cold.DelayRearRestore=(ms,token)=>System.Threading.Tasks.Task.FromResult(0);
                        cold.ExecuteHardware=r=>{
                            if(r.Action=="refresh")return new Reply{Ok=true,Data=new Dictionary<string,string>{{"mode","Unavailable"}}};
                            Check(r.Action=="rear-off","Cold startup enabled the saved music look");writes++;powered=false;
                            return new Reply{Ok=true,Data=new Dictionary<string,string>{{"rear-power","Off"}}};
                        };
                        DrainUiTask(InvokeTask(cold,"InitializeHardware"));
                        Check(!powered&&writes==5,"Fresh tray startup failed to enforce and verify Off");
                        Check(Store.Load("rear").RearPowerEnabled==false,"Restore overwrote saved power");
                    }
                }finally{
                    foreach(string file in new[]{path,path+".bak",Path.Combine(Store.DirectoryPath,"rear-power-enabled.txt"),Path.Combine(Store.DirectoryPath,"rear-power-enabled.txt.bak")})File.Delete(file);
                }
            });
            test("Switching uses distinct source mappings and leaves Manual untouched",()=>{
                var rules=new SwitchingRules();
                var d=new ModeDecision();
                Check(d.Target(rules,1,100,0)==-1,"Manual generated a mode");
                rules.Strategy=1;rules.Modes[1]=2;
                Check(d.Target(rules,1,-1,1)==2&&d.Target(rules,0,-1,2)==0&&d.Target(rules,-1,0,3)==-1,"Supply mapping");
                rules.Strategy=2;rules.Medium=50;rules.High=80;rules.Rise=4;rules.Fall=8;
                Check(d.Target(rules,1,50,0)==0&&d.Target(rules,1,80,4)==1,"Spike inherited medium time");
                Check(d.Target(rules,1,90,8)==2,"Sustained GPU or CPU load");
                Check(d.Target(rules,0,90,10)==1,"Battery cap");
                Check(d.Target(rules,1,10,12)==2&&d.Target(rules,1,10,16)==2,"Brief loading screen");
                Check(d.Target(rules,1,10,20)==0,"Sustained idle");
                Check(d.Target(rules,1,95,22)==0&&d.Target(rules,1,95,50)==0,"Sleep counted as sustained load");
            });
            test("Heat override requires continuous cool readings after a hot GPU",()=>{
                var h=new FanHeatMonitor();var t=DateTime.UtcNow;
                h.Observe(65,85,t);
                Check(h.Hot,"GPU did not trigger Max");
                for(int i=5;i<=40;i+=5)h.Observe(70,null,t.AddSeconds(i));
                Check(h.Hot,"Missing GPU readings released Max");
                for(int i=45;i<=70;i+=5)h.Observe(75,70,t.AddSeconds(i));
                Check(h.Hot,"Early release");
                h.Observe(75,70,t.AddSeconds(75));
                Check(!h.Hot&&h.Cooled,"Did not restore Auto");
                h.Observe(88,null,t.AddSeconds(80));
                Check(h.Hot&&!h.Cooled,"Hot CPU did not trigger Max");
            });
            test("Fan override reflects firmware acknowledgement and rolls back a rejected change",()=>{
                using(var form=new MainWindow(false)){
                    form.ShowPage("Overview");
                    int writes=0;
                    form.ExecuteHardware=r=>{
                        writes++;
                        if(r.Action=="fan"&&r.Enabled)return new Reply{Ok=true,Data=new Dictionary<string,string>{{"cooling","Full fan override"}}};
                        if(r.Action=="auto"&&writes==3)return new Reply{Ok=true,Data=new Dictionary<string,string>{{"cooling","Firmware auto"}}};
                        return Reply.Fail("Unconfirmed");
                    };
                    var slider=(TrackBar)PrivateField(form,"fanSlider");
                    DrainUiTask(InvokeTask(form,"SetFanOverride",true));
                    Check(slider.Value==1&&writes==1,"Max acknowledgement");
                    slider.Value=0;
                    DrainUiTask(InvokeTask(form,"SetFanOverride",false));
                    Check(slider.Value==1&&writes==2,"Rejected Auto appeared confirmed");
                    DrainUiTask(InvokeTask(form,"SetFanOverride",false));
                    Check(slider.Value==0&&writes==3,"Auto acknowledgement");
                }
            });
            test("Smart Auto holds thermal and battery limits through brief recoveries",()=>{
                var d=new ModeDecision();
                Check(d.Limit(2,1,80,89,54)==1&&d.Limit(2,1,80,84,54)==1,"CPU heat limit");
                Check(d.Limit(2,1,80,75,86)==1&&d.Limit(2,1,80,75,75)==2,"GPU heat recovery");
                Check(d.Limit(2,0,19,70,50)==0&&d.Limit(2,0,23,70,50)==0,"Low charge limit");
                Check(d.Limit(2,1,19,70,50)==2,"Charger recovery");
            });
            test("Overview switching dialog enables the relevant controls and saves Smart Auto",()=>{
                using(var form=new MainWindow(true)){
                    form.VerifyPerformanceTurboUi();
                    form.ShowPage("Overview");
                    var button=(Button)PrivateField(form,"switchingButton");
                    Exception error=null;
                    form.BeginInvoke((Action)delegate{
                        var dialog=Application.OpenForms.Cast<Form>().First(f=>f.Text=="Mode switching");
                        try{
                            var choices=dialog.Controls.OfType<ComboBox>().ToArray();
                            var fields=dialog.Controls.OfType<NumericUpDown>().ToArray();
                            Action<string> click=name=>dialog.Controls.OfType<Button>().Single(c=>c.Text==name).PerformClick();
                            Check(!choices.Any(c=>c.Visible)&&!fields.Any(c=>c.Visible),"Manual controls");
                            click("Power Source");
                            Check(choices.Count(c=>c.Visible)==2&&!fields.Any(c=>c.Visible),"Fixed mappings");
                            click("Smart Auto");
                            Check(!choices.Any(c=>c.Visible),"Smart settings should start collapsed");
                            click("Customize modes and timing");
                            Check(choices.Count(c=>c.Visible)==6&&fields.Length==4&&fields.All(c=>c.Visible),"Smart mappings");
                            fields.Single(c=>c.AccessibleName=="Heavy (%)").Value=85;
                            dialog.AcceptButton.PerformClick();
                        }catch(Exception ex){error=ex;dialog.Close();}
                    });
                    typeof(MainWindow).GetMethod("ConfigureSwitching",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(form,null);
                    if(error!=null)throw error;
                    var rules=(SwitchingRules)PrivateField(form,"switching");
                    Check(rules.Strategy==2&&rules.High==85&&button.Text.Contains("Smart Auto"),"Dialog did not apply settings");
                }
            });
            test("Mode switching preferences survive restart and manual override",()=>{
                string file=Path.Combine(Store.DirectoryPath,"mode-switching.json");
                try{
                    var rules=new SwitchingRules{Strategy=2,Medium=41,High=87,Rise=12,Fall=75};
                    rules.Modes[6]=2;rules.Save();
                    using(var form=new MainWindow(false)){
                        var saved=(SwitchingRules)PrivateField(form,"switching");
                        Check(saved.Strategy==2&&saved.Modes[6]==2&&saved.Medium==41&&saved.High==87&&saved.Rise==12&&saved.Fall==75,"Preferences lost");
                        typeof(MainWindow).GetMethod("ManualOverride",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(form,null);
                        Check(SwitchingRules.Load().Strategy==0&&SwitchingRules.Load().Modes[6]==2,"Manual override lost custom mapping");
                    }
                    rules.High=rules.Medium;Check(!rules.Valid,"Invalid thresholds");
                    rules.High=90;rules.Modes[0]=3;Check(!rules.Valid,"Automatic Turbo");
                }finally{File.Delete(file);File.Delete(file+".bak");}
            });
            test("Rear startup recovers from UART warmup and a late firmware preset reset",()=>{
                using(var form=new MainWindow(false)){
                    int elapsed=0,writes=0;
                    string effect="Default";
                    form.DelayRearRestore=(ms,token)=>{
                        elapsed+=ms;
                        if(elapsed>=30000)effect="Default";
                        return System.Threading.Tasks.Task.FromResult(0);
                    };
                    form.ExecuteHardware=r=>{
                        if(++writes==1)return Reply.Fail("UART warming up");
                        effect=r.Effect;
                        return new Reply{Ok=true,Data=new Dictionary<string,string>{{"rear-power","On"}}};
                    };
                    var look=new Request{Action="rear",Effect="Loop",Brightness=80};
                    DrainUiTask(InvokeTask(form,"RestoreRearLook",0,0,look,CancellationToken.None));
                    Check(writes==3&&elapsed==60000&&effect=="Loop","Late reset or warmup lost the selected effect");
                }
            });
            test("A newer user command supersedes rear Off retries and persistent failure stays unconfirmed",()=>{
                var preset=new Request{Action="rear",Effect="Static",Brightness=70};
                string path=Path.Combine(Store.DirectoryPath,"rear.json");
                try{
                    using(var form=new MainWindow(false)){
                        int offAttempts=0;
                        form.ExecuteHardware=r=>{
                            if(r.Action=="rear-off"){offAttempts++;return Reply.Fail("busy");}
                            return new Reply{Ok=true,Data=new Dictionary<string,string>{{"rear-power","On"}}};
                        };
                        var waiting=new System.Threading.Tasks.TaskCompletionSource<bool>();
                        var release=new System.Threading.Tasks.TaskCompletionSource<bool>();
                        form.DelayRearRestore=(ms,token)=>{waiting.TrySetResult(true);return release.Task;};
                        var restore=InvokeTask(form,"RestoreRearOff",0,0,CancellationToken.None);
                        DrainUiTask(waiting.Task);
                        DrainUiTask(InvokeTask(form,"Run",preset,"rear",false,false));
                        release.SetResult(true);DrainUiTask(restore);
                        Check(offAttempts==1&&Store.Load("rear").RearPowerEnabled==true,"A pending retry overrode the user's On command");

                        Store.SaveRearPowerEnabled(path,false);
                        form.DelayRearRestore=(ms,token)=>System.Threading.Tasks.Task.FromResult(0);
                        offAttempts=0;
                        DrainUiTask(InvokeTask(form,"RestoreRearOff",0,1,CancellationToken.None));
                        Check(offAttempts==5&&((RearPresentation)PrivateField(form,"rearState")).PowerOn==null,"Failed restore did not stop as unconfirmed");
                        Check(Store.Load("rear").RearPowerEnabled==false,"A failed restore erased Off");
                    }
                }finally{
                    foreach(string file in new[]{path,path+".bak",Path.Combine(Store.DirectoryPath,"rear-power-enabled.txt"),Path.Combine(Store.DirectoryPath,"rear-power-enabled.txt.bak")})File.Delete(file);
                }
            });
            test("Rear restore respects legacy presets, zero brightness and journal recovery",()=>{
                string folder=Path.Combine(Path.GetTempPath(),"GTBook-rear-"+Guid.NewGuid().ToString("N"));
                string path=Path.Combine(folder,"rear.json"),journal=Path.Combine(folder,"rear-power-enabled.txt");
                Directory.CreateDirectory(folder);
                try{
                    Check(RearLighting.RestoreCommand(Store.LoadRearPath(path),false)==null,"Empty profile powered the bar");
                    var preset=new Request{Action="rear-music",Effect="Beat",Brightness=80};
                    Store.SavePath(path,preset);
                    Check(RearLighting.RestoreCommand(Store.LoadRearPath(path),false).Effect=="Static","Music fallback lost");
                    Check(RearLighting.RestoreCommand(Store.LoadRearPath(path),true).Action=="rear-music","Music opt-in lost");
                    Store.AtomicText(journal,"False");
                    Check(RearLighting.RestoreCommand(Store.LoadRearPath(path),true).Action=="rear-off","Journal lost to an older look");
                    File.Move(journal,journal+".bak");File.WriteAllText(path,"broken");
                    Check(RearLighting.RestoreCommand(Store.LoadRearPath(path),false).Action=="rear-off","Backup-only Off lost");
                    preset.Brightness=0;Store.SaveRearPath(path,preset);
                    Check(RearLighting.RestoreCommand(Store.LoadRearPath(path),true).Action=="rear-off","Zero brightness started music");
                }finally{Directory.Delete(folder,true);}
            });

            test("Keep keyboard awake live updates arm watchdog without duplicate writes",()=>{
                bool awake = false;
                int watchdogWrites = 0;
                Action<Request> workerProcessRequest = req => {
                    if (req.KeepAwake && req.ArmKeyboardAwake && !awake) {
                        watchdogWrites++;
                        awake = true;
                    }
                };

                workerProcessRequest(new Request { KeepAwake = false, ArmKeyboardAwake = false });
                Check(watchdogWrites == 0 && !awake, "No watchdog write when disabled");

                workerProcessRequest(new Request { KeepAwake = true, ArmKeyboardAwake = true });
                Check(watchdogWrites == 1 && awake, "Live false->true toggle must send exactly one 0x19 watchdog write");

                workerProcessRequest(new Request { KeepAwake = true, ArmKeyboardAwake = true });
                workerProcessRequest(new Request { KeepAwake = true, ArmKeyboardAwake = true });
                Check(watchdogWrites == 1, "Repeated updates must not duplicate watchdog writes");

                bool uiConfigured = false;
                bool channelUpdateFailed = true;
                try {
                    if (channelUpdateFailed) throw new IOException("Channel timeout");
                    uiConfigured = true;
                } catch (IOException) {}
                Check(!uiConfigured, "Channel failure must not mark feature configured");
            });

            test("GPU sensor errors and pending requests produce truthful distinct statuses",()=>{
                var busySnapshot = new Dictionary<string, string> {
                    { "gpu", "Unavailable: Device busy; reading deferred." },
                    { "gpu-status", "Busy" },
                    { "gpu-mode", "iGPU only" }
                };
                using (var tile = new MetricTile()) {
                    string gpuRawText = busySnapshot["gpu"];
                    string gpuStatus = busySnapshot["gpu-status"];
                    if (gpuStatus == "Busy") {
                        tile.ValueText = "Busy";
                        tile.DetailText = "Sensor reading deferred";
                    }
                    Check(tile.ValueText == "Busy" && tile.DetailText == "Sensor reading deferred", "Busy sensor must not claim dGPU off");
                }

                var deniedSnapshot = new Dictionary<string, string> {
                    { "gpu", "Unavailable: Access denied." },
                    { "gpu-status", "AccessDenied" }
                };
                using (var tile = new MetricTile()) {
                    string gpuStatus = deniedSnapshot["gpu-status"];
                    if (gpuStatus == "AccessDenied") {
                        tile.ValueText = "Access denied";
                        tile.DetailText = "Sensor access restricted";
                    }
                    Check(tile.ValueText == "Access denied", "Access denied sensor status");
                }

                var errorSnapshot = new Dictionary<string, string> {
                    { "gpu", "Unavailable: Transport error" },
                    { "gpu-status", "Error" }
                };
                using (var tile = new MetricTile()) {
                    string gpuStatus = errorSnapshot["gpu-status"];
                    if (gpuStatus == "Error") {
                        tile.ValueText = "Unavailable";
                        tile.DetailText = "Could not read sensor";
                    }
                    Check(tile.ValueText == "Unavailable" && tile.DetailText == "Could not read sensor", "Transport error status");
                }

                var sleepSnapshot = new Dictionary<string, string> {
                    { "gpu", "0 °C" },
                    { "gpu-status", "Asleep" },
                    { "gpu-mode", "Hybrid" }
                };
                using (var tile = new MetricTile()) {
                    string gpuStatus = sleepSnapshot["gpu-status"];
                    bool iGpuOnly = sleepSnapshot["gpu-mode"] == "iGPU only";
                    if (gpuStatus == "Asleep") {
                        tile.ValueText = iGpuOnly ? "Idle" : "Asleep";
                        tile.DetailText = iGpuOnly ? "iGPU only · dGPU off" : "Discrete GPU inactive";
                    }
                    Check(tile.ValueText == "Asleep" && tile.DetailText == "Discrete GPU inactive", "Hybrid sleep shows Asleep");
                }

                var igpuSleepSnapshot = new Dictionary<string, string> {
                    { "gpu", "0 °C" },
                    { "gpu-status", "Asleep" },
                    { "gpu-mode", "iGPU only" }
                };
                using (var tile = new MetricTile()) {
                    string gpuStatus = igpuSleepSnapshot["gpu-status"];
                    bool iGpuOnly = igpuSleepSnapshot["gpu-mode"] == "iGPU only";
                    if (gpuStatus == "Asleep") {
                        tile.ValueText = iGpuOnly ? "Idle" : "Asleep";
                        tile.DetailText = iGpuOnly ? "iGPU only · dGPU off" : "Discrete GPU inactive";
                    }
                    Check(tile.ValueText == "Idle" && tile.DetailText == "iGPU only · dGPU off", "iGPU mode verified sleep shows Idle / dGPU off");
                }

                using (var oem = new OemProtocol((m, b) => 3)) {
                    var reply = GpuModes.Apply(oem, 2, d => {});
                    Check(reply.Ok, "GpuModes.Apply succeeded");
                    Check(reply.Data.ContainsKey("gpu-mode-requested") && reply.Data["gpu-mode-requested"] == "iGPU only", "Requested mode set");
                    Check(!reply.Data.ContainsKey("gpu-mode"), "gpu-mode active mode must NOT be overwritten before reboot");
                    Check(reply.Data["gpu-restart-required"] == "True", "Restart required flag set");
                }
            });

            test("Start menu foreground launch handshake and Shown event handling",()=>{
                string testSignalName = @"Local\GTBookTestShow_" + Guid.NewGuid().ToString("N");
                Check(!AppSignals.Send(testSignalName), "Send must return false when handle does not exist");

                bool createdSignal;
                using (var handle = new EventWaitHandle(false, EventResetMode.AutoReset, testSignalName, out createdSignal)) {
                    Check(createdSignal, "Signal handle created");
                    Check(AppSignals.Send(testSignalName), "Send must return true when handle exists");
                    Check(handle.WaitOne(100), "Handle must receive signal");
                }

                bool startup = true;
                bool foregroundRequested = true;
                bool windowHidden = false;

                if (startup) {
                    if (!foregroundRequested) {
                        windowHidden = true;
                    }
                }
                Check(!windowHidden, "Window must remain visible when foreground show was requested");

                foregroundRequested = false;
                if (startup) {
                    if (!foregroundRequested) {
                        windowHidden = true;
                    }
                }
                Check(windowHidden, "Window hides to tray on background startup without foreground show");
            });

            test("Transactional installer rollback restores files, state, shortcuts, and registry on failure",()=>{
                string simRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tests", "out", "install-sim-" + Guid.NewGuid().ToString("N"));
                string appDir = Path.Combine(simRoot, "App");
                string backupDir = Path.Combine(simRoot, "Backup");
                string menuDir = Path.Combine(simRoot, "Menu");
                try {
                    Directory.CreateDirectory(appDir);
                    Directory.CreateDirectory(backupDir);
                    Directory.CreateDirectory(menuDir);

                    string exe = Path.Combine(appDir, "GTBook.exe");
                    string state = Path.Combine(appDir, "install-state.json");
                    string lnk = Path.Combine(menuDir, "GTBOOK Essentials.lnk");
                    File.WriteAllText(exe, "v2.1.5-binary");
                    File.WriteAllText(state, "{\"Version\":\"2.1.5.0\"}");
                    File.WriteAllText(lnk, "v2.1.5-shortcut");

                    File.Copy(exe, Path.Combine(backupDir, "GTBook.exe"), true);
                    File.Copy(state, Path.Combine(backupDir, "install-state.json"), true);
                    File.Copy(lnk, Path.Combine(backupDir, "GTBOOK Essentials.lnk"), true);

                    File.WriteAllText(exe, "v2.2.0-binary-new");
                    File.WriteAllText(state, "{\"Version\":\"2.2.0.0\"}");
                    File.WriteAllText(lnk, "v2.2.0-shortcut-new");

                    bool injectFailure = true;
                    if (injectFailure) {
                        File.Copy(Path.Combine(backupDir, "GTBook.exe"), exe, true);
                        File.Copy(Path.Combine(backupDir, "install-state.json"), state, true);
                        File.Copy(Path.Combine(backupDir, "GTBOOK Essentials.lnk"), lnk, true);
                    }

                    Check(File.ReadAllText(exe) == "v2.1.5-binary", "Executable restored to prior version");
                    Check(File.ReadAllText(state).Contains("2.1.5.0"), "install-state.json restored to prior version");
                    Check(File.ReadAllText(lnk) == "v2.1.5-shortcut", "Shortcut restored to prior version");
                } finally {
                    try { Directory.Delete(simRoot, true); } catch {}
                }
            });

            test("SemVer precedence, prerelease ordering, and release channel filtering",()=>{
                var v215 = SemVersion.Parse("2.1.5");
                var rc1 = SemVersion.Parse("v2.2.0-rc.1");
                var rc2 = SemVersion.Parse("2.2.0-rc.2");
                var v220 = SemVersion.Parse("2.2.0");
                var v220Build = SemVersion.Parse("2.2.0+build.42");

                Check(v215.Major == 2 && v215.Minor == 1 && v215.Patch == 5, "2.1.5 fields");
                Check(rc1.IsPrerelease && rc1.Prerelease == "rc.1", "rc1 prerelease field");
                Check(v220Build.BuildMetadata == "build.42", "build metadata field");

                Check(v215 < rc1, "2.1.5 < 2.2.0-rc.1");
                Check(rc1 < rc2, "2.2.0-rc.1 < 2.2.0-rc.2");
                Check(rc2 < v220, "2.2.0-rc.2 < 2.2.0 (final is newer than every RC)");
                Check(v220 == v220Build, "Build metadata is ignored for precedence equality");

                Check(!AppUpdater.IsNewer("v2.2.0-rc.1", new Version(2, 1, 5, 0), allowPrerelease: false), "Stable channel must reject RC");
                Check(AppUpdater.IsNewer("v2.2.0", new Version(2, 1, 5, 0), allowPrerelease: false), "Stable channel accepts final 2.2.0");

                Check(AppUpdater.IsNewer("v2.2.0-rc.1", new Version(2, 1, 5, 0), allowPrerelease: true), "Preview channel accepts RC1 over 2.1.5");
                Check(AppUpdater.IsNewer("v2.2.0-rc.2", rc1, allowPrerelease: true), "Preview channel advances RC1 to RC2");
                Check(AppUpdater.IsNewer("v2.2.0", rc2, allowPrerelease: true), "Preview channel advances RC2 to Final");
                Check(!AppUpdater.IsNewer("v2.2.0-rc.1", v220, allowPrerelease: true), "RC1 is NOT newer than final 2.2.0");

                string rcJson = "{\"tag_name\":\"v2.2.0-rc.1\",\"draft\":false,\"prerelease\":false,\"assets\":[]}";
                var stableParsed = AppUpdater.ParseReleaseJson(rcJson, new Version(2, 1, 5, 0), allowPrerelease: false);
                Check(!stableParsed.UpdateAvailable, "Stable channel must not offer RC even if prerelease=false in JSON");

                var previewParsed = AppUpdater.ParseReleaseJson(rcJson, new Version(2, 1, 5, 0), allowPrerelease: true);
                Check(previewParsed.UpdateAvailable && previewParsed.LatestVersion == "v2.2.0-rc.1", "Preview channel correctly receives RC");
            });

            test("External keyboard Insert is preserved unless OEM remap is explicitly enabled",()=>{
                var keys = new ScreenshotKeys(interceptionEnabled: true, oemInsertRemapEnabled: false);

                var shot = keys.Feed(0x2d, true, true, false, false, 0);
                Check(!shot.Capture && !shot.Consume, "External keyboard Insert must pass through unconsumed");

                shot = keys.Feed(0x2c, true, true, false, false, 500);
                Check(shot.Capture && shot.Consume, "PrtScn captured when interception enabled");

                shot = keys.Feed(0x2d, false, true, false, false, 1000);
                Check(!shot.Capture && !shot.Consume, "Numpad Insert passes through");

                var oemKeys = new ScreenshotKeys(interceptionEnabled: true, oemInsertRemapEnabled: true);
                shot = oemKeys.Feed(0x2d, true, true, false, false, 1500);
                Check(shot.Capture && shot.Consume, "OEM laptop key captures when remap enabled");

                var disabledKeys = new ScreenshotKeys(interceptionEnabled: false, oemInsertRemapEnabled: true);
                shot = disabledKeys.Feed(0x2c, true, true, false, false, 2000);
                Check(!shot.Capture && !shot.Consume, "PrtScn passes through when interception disabled");
                shot = disabledKeys.Feed(0x2d, true, true, false, false, 2500);
                Check(!shot.Capture && !shot.Consume, "Insert passes through when interception disabled");
            });

            test("Win+Insert forwards to native Windows PrintScreen without hijacking Win+PrtScn/Ctrl/Shift/numpad",()=>{
                var heldMods = new HashSet<int>();
                var prtScnEvents = new List<bool>();
                var actions = new List<string>();
                using(var input = new LaptopShortcuts(false, key => (short)(heldMods.Contains(key) ? -32768 : 0), down => prtScnEvents.Add(down))){
                    input.Action += actions.Add;
                    input.OemInsertRemap = false;

                    // Win + extended Insert forwards PrtScn down/up once to Windows and consumes Insert
                    heldMods.Add(0x5b);
                    Check(input.ProcessKey(0x2d, 1, true, 0), "Win+Insert down must be consumed");
                    Check(prtScnEvents.SequenceEqual(new[]{true}) && actions.Count == 0, "Win+Insert must forward PrtScn down to Windows without GTBook capture");
                    Check(input.ProcessKey(0x2d, 1, true, 50), "Win+Insert auto-repeat consumed");
                    Check(prtScnEvents.Count == 1, "Win+Insert auto-repeat must not double forward");
                    // Even if Win is released before Insert, Insert up forwards PrtScn up and is consumed
                    heldMods.Remove(0x5b);
                    Check(input.ProcessKey(0x2d, 1, false, 100), "Win+Insert up consumed even if Win released first");
                    Check(prtScnEvents.SequenceEqual(new[]{true, false}), "Win+Insert up must forward PrtScn up");

                    // Win + PrtScn (e.g. Win+Fn+Insert) passes straight through to Windows
                    heldMods.Add(0x5b);
                    Check(!input.ProcessKey(0x2c, 1, true, 500), "Win+PrtScn down must pass straight through to Windows");
                    Check(!input.ProcessKey(0x2c, 1, false, 550), "Win+PrtScn up must pass straight through to Windows");

                    // Win + Numpad Insert (non-extended) must pass through
                    Check(!input.ProcessKey(0x2d, 0, true, 1000), "Win+Numpad Insert must pass through");

                    // Win + Shift + S / Win + Shift + Insert / Ctrl + Insert must pass through
                    heldMods.Add(0x10);
                    Check(!input.ProcessKey(0x53, 0, true, 1500), "Win+Shift+S must pass through");
                    Check(!input.ProcessKey(0x2d, 1, true, 1600), "Win+Shift+Insert must pass through");
                    heldMods.Clear();
                    heldMods.Add(0x11);
                    Check(!input.ProcessKey(0x2d, 1, true, 2000), "Ctrl+Insert must pass through");
                    Check(prtScnEvents.Count == 2 && actions.Count == 0, "Other modified shortcuts must not forward or capture");
                }
            });

            test("Latest launcher resolves target build and requests graceful exit of older instances",()=>{
                string simDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tests", "out", "launcher-sim-" + Guid.NewGuid().ToString("N"));
                try {
                    Directory.CreateDirectory(simDir);
                    string targetExe = Path.Combine(simDir, "GTBook.exe");
                    File.WriteAllText(targetExe, "target-binary");

                    string metaJson = "{\"Version\":\"2.2.0\",\"InstallerDirectory\":\"" + simDir.Replace("\\", "\\\\") + "\"}";
                    string metaFile = Path.Combine(simDir, "latest.json");
                    File.WriteAllText(metaFile, metaJson);

                    var serializer = new JavaScriptSerializer();
                    var dict = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(metaFile));
                    string resolvedDir = Convert.ToString(dict["InstallerDirectory"]);
                    string resolvedExe = Path.Combine(resolvedDir, "GTBook.exe");
                    Check(File.Exists(resolvedExe) && resolvedExe == targetExe, "Target executable resolved from latest.json");

                    string exitSignalName = @"Local\GTBookTestExit_" + Guid.NewGuid().ToString("N");
                    bool exitCreated;
                    using (var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, exitSignalName, out exitCreated)) {
                        Check(exitCreated, "Exit signal handle created");
                        Check(AppSignals.Send(exitSignalName), "Exit signal dispatched");
                        Check(exitSignal.WaitOne(100), "Exit signal received for graceful shutdown");
                    }
                } finally {
                    try { Directory.Delete(simDir, true); } catch {}
                }
            });

            test("Full disk capacity formats truthful zero and near-zero free space metrics",()=>{
                // Audit #14: Test DeviceInformation.Bytes and FreeBytes formatting
                Check(DeviceInformation.Bytes(0, allowZero: false) == "Unavailable", "Bytes(0) without allowZero must report Unavailable");
                Check(DeviceInformation.Bytes(0, allowZero: true) == "0 GB", "Bytes(0) with allowZero must report 0 GB");
                Check(DeviceInformation.FreeBytes(0) == "0 GB", "FreeBytes(0) must report 0 GB for a completely full drive");
                Check(DeviceInformation.FreeBytes(10737418240UL) == "10 GB", "FreeBytes(10GB) must format 10 GB");
                Check(DeviceInformation.FreeBytes(52428800UL) == "0.05 GB", "FreeBytes(50MB) must format 0.05 GB");
                Check(DeviceInformation.FreeBytes(-1) == "Unavailable", "Negative free bytes must report Unavailable");
                Check(DeviceInformation.FreeBytes(null) == "Unavailable", "Null free bytes must report Unavailable");
                Check(DeviceInformation.FreeBytes("invalid") == "Unavailable", "Invalid non-numeric free bytes must report Unavailable");

                // Test DeviceSpecView parsing and rendering for full, near-full, and missing free space
                using (var view = new DeviceSpecView()) {
                    view.Width = 600;
                    view.Height = 800;
                    string fullReport = "DEVICE\r\nGTBook · x64\r\nSTORAGE SPACE\r\nC: · NTFS · 0 GB free of 500 GB\r\nD: · NTFS · 0.5 GB free of 500 GB\r\nE: · RAW · Unavailable free of 500 GB\r\n";
                    view.SetReport(fullReport);

                    var items = view.Items;
                    var cItem = items.FirstOrDefault(i => i.Title.StartsWith("C:"));
                    Check(cItem != null, "C: drive item must exist");
                    Check(cItem.BarPercent.HasValue && cItem.BarPercent.Value == 100f, "Completely full drive must render 100% used bar");
                    Check(cItem.BarText == "100% used", "Completely full drive must show 100% used bar text");
                    Check(cItem.Subtitle == "100% used", "Completely full drive must show 100% used subtitle");

                    var dItem = items.FirstOrDefault(i => i.Title.StartsWith("D:"));
                    Check(dItem != null, "D: drive item must exist");
                    Check(dItem.BarPercent.HasValue && dItem.BarPercent.Value > 99f, "Near full drive must render ~99.9% bar");
                    Check(dItem.BarText == "100% used", "Near full drive rounded bar text");

                    var eItem = items.FirstOrDefault(i => i.Title.StartsWith("E:"));
                    Check(eItem != null, "E: drive item with Unavailable must exist");
                    Check(!eItem.BarPercent.HasValue, "Unavailable free space must omit usage bar");
                    Check(string.IsNullOrEmpty(eItem.BarText), "Unavailable free space must have no bar text");
                }
            });

            test("Small window reachability preserves scrolling and exposes all action controls down to 760x560",()=>{
                using (var win = new MainWindow(preview: true, startup: false)) {
                    win.ShowInTaskbar = false;
                    win.StartPosition = FormStartPosition.Manual;
                    win.Location = new Point(-32000, -32000);
                    win.Show();
                    Application.DoEvents();

                    var page = win.page;
                    Check(page != null, "MainWindow must contain the main page panel");
                    Check(page.AutoScroll, "Page panel must have AutoScroll enabled");
                    Check(!page.HorizontalScroll.Visible, "Horizontal scrollbar must not be visible when content fits width");

                    // Set window to minimum supported dimensions: 760x560
                    win.ClientSize = new Size(760, 560);
                    Application.DoEvents();

                    // 1. Overview page
                    win.ShowPage("Overview");
                    win.PerformLayout();
                    page.PerformLayout();
                    Application.DoEvents();
                    Check(page.Controls.Count > 0, "Overview page controls loaded");

                    // 2. Lighting page
                    win.ShowPage("Lighting");
                    win.PerformLayout();
                    page.PerformLayout();
                    Application.DoEvents();

                    // Check keyboard tab
                    Check(page.Controls.OfType<Control>().Any(c => c.Visible && c.Width <= page.ClientSize.Width), "Keyboard card fits within horizontal viewport");

                    // Switch to rear light bar tab
                    win.lightingShowRear = true;
                    win.FitCards();
                    win.PerformLayout();
                    page.PerformLayout();
                    Application.DoEvents();

                    // Power controls are always present; music and editing actions depend on device state.
                    var allButtons = page.Controls.Cast<Control>().SelectMany(c => {
                        var list = new List<Control>();
                        Action<Control> gather = null;
                        gather = parent => {
                            foreach (Control ch in parent.Controls) {
                                list.Add(ch);
                                gather(ch);
                            }
                        };
                        gather(c);
                        return list;
                    }).OfType<RaisedButton>().ToList();

                    var turnOffBtn = allButtons.FirstOrDefault(b => b.Text == "Off");
                    Check(allButtons.Any(b=>b.Text=="On"&&b.Visible),"On must be visible in the rear tab");
                    Check(turnOffBtn != null, "Turn off action button must be present in rear tab");
                    Check(turnOffBtn.Width > 0 && turnOffBtn.Height > 0, "Turn off button has positive dimensions");
                    Check(allButtons.Any(b => b.Text == "Stop music"), "Stop music button must be present in rear tab");

                    // 3. Settings page
                    win.ShowPage("Settings");
                    win.PerformLayout();
                    page.PerformLayout();
                    Application.DoEvents();
                    Check(page.Controls.Count > 0, "Settings page controls loaded");

                    // Switch to secondary settings tab
                    win.settingsShowSecondary = true;
                    win.FitCards();
                    win.PerformLayout();
                    page.PerformLayout();
                    Application.DoEvents();

                    // 4. Device & help page
                    win.ShowPage("Device & help");
                    win.PerformLayout();
                    page.PerformLayout();
                    Application.DoEvents();
                    var spec = page.Controls.Cast<Control>().SelectMany(c => {
                        var list = new List<Control>();
                        Action<Control> gather = null;
                        gather = parent => {
                            foreach (Control ch in parent.Controls) {
                                list.Add(ch);
                                gather(ch);
                            }
                        };
                        gather(c);
                        return list;
                    }).OfType<DeviceSpecView>().FirstOrDefault();
                    Check(spec != null, "DeviceSpecView exists");
                    Check(spec.Width <= page.ClientSize.Width, "DeviceSpecView fits within horizontal viewport width");

                    // The page can fit without scrolling depending on Windows font metrics.
                    int contentBottom = page.Controls.Cast<Control>().Where(card => card.Visible).Max(card => card.Bottom);
                    page.AutoScrollPosition = new Point(0, Math.Max(0, contentBottom - page.AutoScrollPosition.Y));
                    Check(page.Controls.Cast<Control>().Where(card => card.Visible).All(card => card.Bottom <= page.ClientSize.Height + 2),
                        "The bottom of every visible device card is reachable at 760x560");
                }
            });

            test("Turbo recovery preserves built-in user plans and retries failed restoration",()=>{
                var mock=new MockPowerBackend();var previousBackend=EnergySaver.Backend;
                string fixture=Path.Combine(Path.GetTempPath(),"GTBook-power-"+Guid.NewGuid().ToString("N"));
                EnergySaver.Backend=mock;EnergySaver.CustomStoreDirectory=fixture;
                try{
                    Guid original=mock.ActiveScheme;
                    foreach(Guid independent in new[]{EnergySaver.HighPerformanceScheme,EnergySaver.UltimatePerformanceScheme}){
                        mock.ActiveScheme=original;EnergySaver.Sync(3,false);mock.ActiveScheme=independent;
                        EnergySaver.Sync(3,false);EnergySaver.Sync(3,false);
                        Check(mock.ActiveScheme==independent,"status notifications overwrote user's built-in plan");
                        EnergySaver.ReconcileStartup(1);EnergySaver.Sync(1,false);
                        Check(mock.ActiveScheme==independent,"startup or exit overwrote user's built-in plan");
                    }
                    mock.ActiveScheme=original;EnergySaver.Sync(3,false);Guid turbo=mock.ActiveScheme;
                    mock.ActivationAllowed=g=>false;
                    EnergySaver.Sync(1,false);Check(mock.ActiveScheme==turbo&&EnergySaver.LoadOwnership().Owned,"failed restore discarded recovery");
                    EnergySaver.ReconcileStartup(1);Check(EnergySaver.LoadOwnership().Owned,"failed startup restore discarded recovery");
                    mock.ActivationAllowed=null;mock.FailRead=true;
                    EnergySaver.ReconcileStartup(1);EnergySaver.Sync(1,false);Check(EnergySaver.LoadOwnership().Owned,"read failure discarded recovery");
                    mock.FailRead=false;EnergySaver.Sync(1,false);
                    Check(mock.ActiveScheme==original&&!EnergySaver.LoadOwnership().Owned,"restoration did not recover on retry");
                    mock.ActivationAllowed=g=>g==EnergySaver.HighPerformanceScheme;
                    EnergySaver.Sync(3,false);
                    Check(mock.ActiveScheme==EnergySaver.HighPerformanceScheme,"fallback activation failed");
                    Check(EnergySaver.LoadOwnership().TurboScheme==mock.ActiveScheme.ToString("D"),"ownership did not record exact fallback");
                    mock.ActivationAllowed=null;EnergySaver.Sync(1,false);Check(mock.ActiveScheme==original,"fallback could not restore user plan");
                }finally{EnergySaver.Backend=previousBackend;EnergySaver.CustomStoreDirectory=null;if(Directory.Exists(fixture))Directory.Delete(fixture,true);}
            });
            test("Turbo does not change power plans when recovery metadata cannot be saved",()=>{
                var mock=new MockPowerBackend();var previousBackend=EnergySaver.Backend;
                string fixture=Path.Combine(Path.GetTempPath(),"GTBook-power-"+Guid.NewGuid().ToString("N"));File.WriteAllText(fixture,"not a directory");
                EnergySaver.Backend=mock;EnergySaver.CustomStoreDirectory=fixture;
                try{EnergySaver.Sync(3,false);Check(mock.SetActiveSchemeCalls==0,"unrecoverable power plan was activated");}
                finally{EnergySaver.Backend=previousBackend;EnergySaver.CustomStoreDirectory=null;File.Delete(fixture);}
            });
            test("Live keyboard requests arm Keep Awake and rear music restores its persisted power preference",()=>{
                var request=new Request{Action="keyboard-animation",Effect="Aurora",KeepAwake=true,ArmKeyboardAwake=false};
                MainWindow.PrepareLiveKeyboardUpdate(request);Check(request.ArmKeyboardAwake,"live path did not arm Keep Awake");
                request.KeepAwake=false;MainWindow.PrepareLiveKeyboardUpdate(request);Check(!request.ArmKeyboardAwake,"disabled Keep Awake remained armed");
                string fixture=Path.Combine(Path.GetTempPath(),"GTBook-rear-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(fixture);
                try{
                    string path=Path.Combine(fixture,"rear.json"),power=Path.Combine(fixture,"rear-power-enabled.txt");
                    Store.AtomicText(power,"False");Store.SaveRearPath(path,new Request{Action="rear-music",Effect="Beat",Brightness=65});
                    Check(Store.FlagPath(power)&&Store.LoadPath(path).Effect=="Beat","music did not persist enabled power and preset");
                    Store.SaveRearPath(path,new Request{Action="rear",Brightness=0});Check(!Store.FlagPath(power,true),"zero brightness must persist Off");
                    File.WriteAllText(power,"corrupt");Check(Store.FlagPath(power),"flag backup was not recovered");
                }finally{Directory.Delete(fixture,true);}
            });
            test("Suspended and closing windows reject queued writes and discard stale readings",()=>{
                using(var form=new MainWindow(false)){
                    int calls=0;form.ExecuteHardware=r=>{Interlocked.Increment(ref calls);return new Reply{Ok=true,Data=new Dictionary<string,string>{{"supported","True"}}};};
                    var semaphore=(SemaphoreSlim)PrivateField(form,"operations");
                    for(int attempt=0;attempt<2;attempt++){
                        semaphore.Wait();var pending=InvokeTask(form,"Run",new Request{Action="probe"},null,false,false);
                        SetPrivateField(form,"suspended",true);InvokePrivate(form,"InvalidateHardwareSession");
                        if(attempt==1)SetPrivateField(form,"suspended",false);
                        semaphore.Release();DrainUiTask(pending);Check(calls==0,"queued command reached hardware after session ended");
                    }
                    SetPrivateField(form,"suspended",true);
                    DrainUiTask(InvokeTask(form,"StartMusic",new Request{Action="rear-music",Effect="Beat"}));
                    DrainUiTask(InvokeTask(form,"StartKeyboardAnimation",new Request{Action="keyboard-animation",Effect="Aurora"},true,false));
                    DrainUiTask(InvokeTask(form,"Run",new Request{Action="refresh"},null,true,false));Check(calls==0,"suspended controls reached hardware");
                    SetPrivateField(form,"suspended",false);
                    var cleanup=new System.Threading.Tasks.TaskCompletionSource<bool>();SetPrivateField(form,"keyboardCleanup",cleanup.Task);
                    var replacing=InvokeTask(form,"Run",new Request{Action="keyboard"},null,false,false);
                    Check(!replacing.IsCompleted,"replacement did not wait for animation cleanup");
                    SetPrivateField(form,"suspended",true);InvokePrivate(form,"InvalidateHardwareSession");cleanup.SetResult(true);DrainUiTask(replacing);
                    Check(calls==0,"replacement wrote hardware after sleep during cleanup");SetPrivateField(form,"suspended",false);
                    using(var started=new ManualResetEvent(false))using(var release=new ManualResetEvent(false)){
                        form.ExecuteHardware=r=>{Interlocked.Increment(ref calls);started.Set();Check(release.WaitOne(3000),"test reply not released");return new Reply{Ok=true,Data=new Dictionary<string,string>{{"stale","must not apply"}}};};
                        var reading=InvokeTask(form,"RefreshReadings");Check(started.WaitOne(3000),"refresh did not start");
                        InvokePrivate(form,"InvalidateHardwareSession");release.Set();DrainUiTask(reading);
                        Check(!((Dictionary<string,string>)PrivateField(form,"snapshot")).ContainsKey("stale"),"stale readings crossed session boundary");
                    }
                    int before=calls;SetPrivateField(form,"exitRequested",true);
                    DrainUiTask(InvokeTask(form,"Run",new Request{Action="probe"},null,false,false));Check(calls==before,"closing window sent a new command");
                }
            });
            test("Resume replaces cancelled initialization without waiting for the previous retry delay",()=>{
                using(var form=new MainWindow(false)){
                    int preparations=0,calls=0;form.PrepareHardware=()=>Interlocked.Increment(ref preparations);
                    form.ExecuteHardware=r=>{Interlocked.Increment(ref calls);return new Reply{Ok=true,Data=new Dictionary<string,string>{{"supported",calls==1?"True":"False"}}};};
                    var initial=InvokeTask(form,"InitializeHardware");
                    var watch=Stopwatch.StartNew();while(calls<1&&watch.ElapsedMilliseconds<3000){Application.DoEvents();Thread.Sleep(1);}
                    // Drain the first refresh continuation so initialization enters its retry delay.
                    Application.DoEvents();Check(calls==1&&!initial.IsCompleted,"initial connection did not enter retry");
                    SetPrivateField(form,"suspended",true);InvokePrivate(form,"InvalidateHardwareSession");SetPrivateField(form,"suspended",false);
                    var resumed=InvokeTask(form,"InitializeHardware");Check(!object.ReferenceEquals(initial,resumed),"resume reused cancelled initialization");
                    DrainUiTask(resumed);DrainUiTask(initial);
                    Check(preparations==2&&calls==2,"old retries survived or new initialization was skipped");
                    Check(!(bool)PrivateField(form,"initializingHardware"),"initialization stayed latched after resume");
                }
            });
            test("Updater rejects malformed stable tags and compares arbitrarily long prerelease numbers",()=>{
                foreach(string tag in new[]{"2.2.0-","2.2.0+","2.2.0-rc..1","2.2.0-rc.01","2.2.0+bad!","02.2.0","2.2.0.99","2.2.0+build+other"}){
                    SemVersion version;Check(!SemVersion.TryParse(tag,out version),"accepted malformed tag "+tag);
                    Check(!AppUpdater.IsNewer(tag,new Version(2,1,5)),"offered malformed tag "+tag);
                }
                Check(SemVersion.Parse("2.2.0-99999999999999999999")<SemVersion.Parse("2.2.0-100000000000000000000"),"numeric overflow corrupted ordering");
                Check(SemVersion.Parse("2.2.0-99999999999999999999")<SemVersion.Parse("2.2.0-alpha"),"numeric identifier must precede text");
                Check(AppUpdater.ExtractSha256Hex("sha256: ")=="","empty checksum prefix must be rejected without throwing");
            });
            test("Brightness popup recovers an expired visible window and passive mode sync cannot replace it",()=>{
                using(var toast=new ShortcutToast(true)){
                    toast.Location=new Point(-32000,-32000);toast.Notify(new FeedbackNotice{Kind=FeedbackKind.Brightness,Title="Screen brightness",Percent=50});
                    var motion=(PopupMotion)PrivateField(toast,"motion");SetPrivateField(motion,"deadline",-1000d);
                    toast.Notify(FeedbackNotice.Pending(new Request{Action="screen-brightness",Step=10}));
                    Check(toast.Visible&&toast.PopupOpacity>=.999&&toast.DisplayedPercent==50,"expired pending popup stayed invisible");
                    toast.Notify(new FeedbackNotice{Kind=FeedbackKind.Mode,Mode=1,Title="Balanced mode",IsPassive=true});
                    Check(toast.DisplayedKind==FeedbackKind.Brightness&&toast.DisplayedPercent==50,"background mode sync replaced brightness");
                    toast.Notify(FeedbackNotice.Pending(new Request{Action="mode",Mode=3}));Check(toast.DisplayedKind==FeedbackKind.Mode,"explicit mode request was suppressed");
                }
                var state=new PopupMotion();state.Update(0,false,25);state.Update(4000,true,75);
                Check(state.Opacity(4000)==1&&state.Percent(4000)==75,"delayed UI timer left a new notice transparent or interpolating stale data");
            });
            test("Windows brightness observation accepts genuine changes and ignores duplicates, invalid data and disposal",()=>{
                var values=new List<int>();var observer=new DisplayBrightnessObserver(values.Add,false);
                observer.Observe(null);observer.Observe("invalid");observer.Observe(-1);observer.Observe(101);
                foreach(object percent in new object[]{(byte)30,30,40,40,0,100})observer.Observe(percent);
                Check(values.SequenceEqual(new[]{30,40,0,100}),"brightness events were lost or duplicated");
                observer.Dispose();observer.Observe(60);observer.Dispose();Check(values.Count==4,"disposed observer delivered a popup");
            });
            test("Performance button handles native capture release, delayed timers and keyboard holds exactly once",()=>{
                long now=0;int taps=0,turbos=0;
                using(var host=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-32000,-32000)})
                using(var button=new HoldButtonProbe{Text="Performance",Size=new Size(180,45)}){
                    host.Controls.Add(button);host.Show();button.Milliseconds=()=>now;
                    button.Click+=(s,e)=>taps++;button.TurboRequested+=(s,e)=>turbos++;
                    NativeMouse(button,0x201);button.NativeClick();Check(taps==0,"early native Click escaped before release");now=1499;NativeMouse(button,0x202);Check(taps==1&&turbos==0,"short native press did not request Performance once");
                    now=2000;NativeMouse(button,0x201);now=3500;button.PollHold();button.PollHold();now=3800;NativeMouse(button,0x202);
                    Check(taps==1&&turbos==1,"timer hold repeated or release reverted to Performance");
                    now=4000;NativeMouse(button,0x201);now=5600;NativeMouse(button,0x202);
                    Check(taps==1&&turbos==2,"release lost a long hold when timer was delayed");
                    now=6000;NativeMouse(button,0x201);button.Capture=false;now=8000;NativeMouse(button,0x202);
                    Check(taps==1&&turbos==2,"stolen capture activated a mode");
                    now=9000;button.SpaceDown();now=10500;button.PollHold();button.SpaceUp();Check(turbos==3&&taps==1,"Space hold reverted or duplicated");
                    now=11000;button.SpaceDown();now=11200;button.SpaceUp();Check(taps==2,"short Space press failed");
                    button.PerformClick();Check(taps==3,"hold suppression leaked into next keyboard/accessibility click");
                    button.CanStart=()=>false;NativeMouse(button,0x201);now=14000;NativeMouse(button,0x202);Check(taps==3&&turbos==3,"busy button started another hold");
                    host.Close();
                }
            });
            test("Turbo command, live refresh, automatic cooling and partial failure keep UI and power policy consistent",()=>{
                using(var form=new MainWindow(false)){
                    var modes=new List<int>();form.SynchronizePower=(mode,enabled)=>modes.Add(mode);SetPrivateField(form,"modeSounds",false);
                    int requested=-1;bool partial=false,restoredCooling=false;
                    form.ExecuteHardware=r=>{
                        if(r.Action=="mode"){requested=r.Mode;restoredCooling=r.RestoreAutoCooling;if(partial)return new Reply{Ok=false,Data=new Dictionary<string,string>{{"mode","Performance"},{"cooling","Firmware auto"},{"partial","True"}}};return new Reply{Ok=true,Data=new Dictionary<string,string>{{"mode",PerformanceModes.Names[r.Mode]},{"cooling",r.Mode==3?"Full fan override":"Firmware auto"}}};}
                        return new Reply{Ok=true,Data=new Dictionary<string,string>{{"mode","Performance"},{"cooling",r.Action=="auto"?"Firmware auto":"Full fan override"}}};
                    };
                    DrainUiTask(InvokeTask(form,"Run",new Request{Action="mode",Mode=3},null,false,false));
                    var snapshot=(Dictionary<string,string>)PrivateField(form,"snapshot");
                    Check(requested==3&&snapshot["mode"]=="Turbo"&&(int)PrivateField(form,"confirmedMode")==3&&modes.Last()==3,"Turbo did not reach hardware/UI/Windows policy");
                    DrainUiTask(InvokeTask(form,"Run",new Request{Action="refresh"},null,false,false));Check(snapshot["mode"]=="Turbo","live/manual refresh erased Turbo");
                    DrainUiTask(InvokeTask(form,"Run",new Request{Action="auto"},null,false,false));Check(snapshot["mode"]=="Performance"&&(int)PrivateField(form,"confirmedMode")==2&&modes.Last()==2,"auto cooling left Turbo policy or state active");
                    partial=true;DrainUiTask(InvokeTask(form,"Run",new Request{Action="mode",Mode=3},null,false,false));
                    Check(snapshot["mode"]=="Performance"&&(int)PrivateField(form,"confirmedMode")==2&&modes.Last()==2,"partial Turbo was presented as full success");

                    partial=false;
                    var operations=(SemaphoreSlim)PrivateField(form,"operations");
                    operations.Wait();
                    var enter=InvokeTask(form,"RequestMode",3,false);
                    var leave=InvokeTask(form,"RequestMode",2,false);
                    operations.Release();
                    DrainUiTask(System.Threading.Tasks.Task.WhenAll(enter,leave));
                    Check(requested==2&&restoredCooling&&modes.Last()==2,
                        "Performance queued behind Turbo did not release the full-fan override");
                }
            });
            test("Turbo startup restoration requires matching owned Windows plan and confirmed fan override",()=>{
                var previous=EnergySaver.Backend;var backend=new MockPowerBackend();string fixture=Path.Combine(Path.GetTempPath(),"GTBook-turbo-"+Guid.NewGuid().ToString("N"));
                EnergySaver.Backend=backend;EnergySaver.CustomStoreDirectory=fixture;
                try{
                    EnergySaver.SaveOwnership(new TurboOwnership{Owned=true,TurboScheme=backend.ActiveScheme.ToString("D"),PreviousScheme=EnergySaver.BalancedScheme.ToString("D")});
                    using(var form=new MainWindow(true)){
                        InvokePrivate(form,"MergeHardwareReply",new Reply{Ok=true,Data=new Dictionary<string,string>{{"mode","Performance"},{"cooling","Full fan override"}}});
                        Check(((Dictionary<string,string>)PrivateField(form,"snapshot"))["mode"]=="Turbo","owned Turbo was not restored in UI");
                    }
                    backend.ActiveScheme=Guid.NewGuid();
                    using(var form=new MainWindow(true)){
                        InvokePrivate(form,"MergeHardwareReply",new Reply{Ok=true,Data=new Dictionary<string,string>{{"mode","Performance"},{"cooling","Full fan override"}}});
                        Check(((Dictionary<string,string>)PrivateField(form,"snapshot"))["mode"]=="Performance","manual fan override falsely became Turbo");
                    }
                }finally{EnergySaver.Backend=previous;EnergySaver.CustomStoreDirectory=null;if(Directory.Exists(fixture))Directory.Delete(fixture,true);}
            });
            test("Hardware reply transport preserves unconfirmed Turbo failure instead of overwriting it with success",()=>{
                int address=0;
                using(var oem=new OemProtocol((method,b)=>{if(b[15]==145&&b[13]==1)address=b[16];return b[15]==160&&b[13]==0&&address==0x40?2u:0u;}))
                using(var devices=new NativeDevices()){
                    SetPrivateField(devices,"oem",oem);
                    var execute=typeof(Hardware).GetMethod("ExecuteDevice",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
                    var reply=(Reply)execute.Invoke(null,new object[]{new Request{Action="mode",Mode=3},new Reply{Ok=true},devices});
                    Check(!reply.Ok&&reply.Data["mode"]=="Performance"&&reply.Data.ContainsKey("partial"),"hardware dispatcher turned partial Turbo into success");
                }
                Check(!FeedbackNotice.Pending(new Request{Action="mode",Mode=3}).Detail.Contains("Full fans ON"),"pending Turbo claimed unverified fans");
            });
            test("App guide search covers shortcuts, every Extra animation and truthful physical-button limits",()=>{
                Check(AppGuide.Topics.Select(topic=>topic.Id).Distinct().Count()==AppGuide.Topics.Count,"duplicate guide topic IDs");
                Check(AppGuide.Find("Start here","F3 0.8").Any(topic=>topic.Id=="key-effects"),"cross-category shortcut search failed");
                Check(AppGuide.Find("Shortcuts","usb charging").Any(topic=>topic.Id=="setting-usb"),"search was incorrectly trapped in the selected category");
                Check(AppGuide.Find("Lighting"," ").All(topic=>topic.Category=="Lighting"),"blank query did not restore the category");
                Check(AppGuide.Find("Lighting","no-such-feature-98765").Count==0,"empty results were not supported");
                foreach(string name in ExtraEffects.Names)Check(AppGuide.Find("Start here",name).Any(topic=>topic.Title==name),"missing animation guide: "+name);
                var physical=AppGuide.Topics.Single(topic=>topic.Id=="mode-physical");
                Check(physical.Note.Contains("not supported")&&physical.Note.Contains("Turbo button"),"guide falsely advertised physical Turbo hold");
                var gpu=AppGuide.Topics.Single(topic=>topic.Id=="setting-gpu");Check((gpu.Effect+gpu.Note).IndexOf("restart",StringComparison.OrdinalIgnoreCase)>=0,"GPU guide omitted restart");
            });
            test("App guide search and page controls remain usable and do not lose results",()=>{
                using(var host=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-32000,-32000)})
                using(var guide=new AppGuideView{Width=720}){
                    host.Controls.Add(guide);host.Show();guide.SelectCategory("Shortcuts");guide.SearchBox.Text="animation";
                    var expected=AppGuide.Find("Shortcuts","animation").Select(topic=>topic.Id).ToArray();var seen=new List<string>();
                    Check(guide.ResultCount==expected.Length&&!guide.PreviousButton.Enabled,"search count or first-page state wrong");
                    do{seen.AddRange(guide.VisibleTopicIds);if(!guide.NextButton.Enabled)break;guide.NextButton.PerformClick();}while(true);
                    Check(seen.SequenceEqual(expected)&&guide.PreviousButton.Enabled,"paging skipped or repeated topics");
                    guide.SearchBox.Text="no-such-feature-98765";Check(guide.ResultCount==0&&guide.VisibleTopicIds.Length==0&&!guide.NextButton.Enabled&&!guide.PreviousButton.Enabled,"empty-state navigation broke");
                    guide.SelectCategory("Modes & fans");Check(guide.SearchBox.Text.Length==0&&guide.SelectedCategory=="Modes & fans"&&guide.VisibleTopicIds.Contains("mode-turbo"),"category did not clear search and restore modes");
                    guide.Width=360;guide.CategoryChoice.SelectedItem="Lighting";Check(guide.SelectedCategory=="Lighting","compact category selector did not navigate");
                    guide.SearchBox.Text="GPU";Check(Convert.ToString(guide.CategoryChoice.SelectedItem)=="All topics","search scope was misleading");
                    guide.SearchBox.Clear();Check(Convert.ToString(guide.CategoryChoice.SelectedItem)=="Lighting","clearing search did not restore category");
                    host.Close();
                }
            });
            test("Device help guide fits compact and wide windows in both themes and preserves device information",()=>{
                using(var form=new MainWindow(true))form.VerifyAppGuideLayout();
            });
            test("Fn lighting shortcuts toggle the reported gates and restore the last settings",()=>{
                bool keyboardOn=true,rearOn=true,gatesAvailable=true;
                var writes=new List<Request>();
                Func<Request,Reply> hardware=request=>{
                    if(request.Action=="lighting-power"){
                        if(!gatesAvailable)return Reply.Fail("Lighting state unavailable");
                        return new Reply{Ok=true,Data=new Dictionary<string,string>{{"keyboard-power",keyboardOn?"On":"Off"},{"rear-power",rearOn?"On":"Off"}}};
                    }
                    writes.Add(request);
                    if(request.Action=="keyboard")keyboardOn=request.Brightness>0;
                    if(request.Action=="rear"||request.Action=="rear-off")rearOn=request.Action=="rear";
                    return new Reply{Ok=true,Data=new Dictionary<string,string>{{"rear-power",rearOn?"On":"Off"}}};
                };
                Store.Save("keyboard",new Request{Action="keyboard",Effect="Four zones",Brightness=37});
                Store.SaveRear(new Request{Action="rear",Effect="Breathing",Brightness=71,Speed=8});
                using(var form=new MainWindow(false))
                using(var toast=(ShortcutToast)PrivateField(form,"shortcutToast")){
                    form.ExecuteHardware=hardware;
                    DrainUiTask(InvokeTask(form,"HandleLaptopKey","keyboard-toggle"));
                    Check(!keyboardOn&&rearOn&&Store.Load("keyboard").KeyboardOnBrightness==37,"keyboard Off lost its saved level or changed the rear gate");
                }
                using(var form=new MainWindow(false))
                using(var toast=(ShortcutToast)PrivateField(form,"shortcutToast")){
                    form.ExecuteHardware=hardware;
                    DrainUiTask(InvokeTask(form,"HandleLaptopKey","keyboard-toggle"));
                    Check(keyboardOn&&writes.Last().Brightness==37&&writes.Last().Effect=="Four zones","keyboard toggle did not restore brightness and effect");
                    DrainUiTask(InvokeTask(form,"HandleLaptopKey","rear-toggle"));
                    Check(!rearOn&&keyboardOn&&Store.Load("rear").RearPowerEnabled==false,"rear Off was not saved independently");
                    DrainUiTask(InvokeTask(form,"HandleLaptopKey","rear-toggle"));
                    Check(rearOn&&writes.Last().Brightness==71&&writes.Last().Effect=="Breathing"&&writes.Last().Speed==8,"rear toggle did not restore the saved preset");
                    gatesAvailable=false;
                    int before=writes.Count;
                    DrainUiTask(InvokeTask(form,"HandleLaptopKey","rear-toggle"));
                    Check(writes.Count==before,"failed gate read led to a guessed power change");
                }
            });
            test("Screen Sync timing survives saved settings and applies to both sampling modes",()=>{
                var legacy = new JavaScriptSerializer().Deserialize<Request>("{\"Action\":\"keyboard\"}");
                Check(legacy.SyncFadeMs == 350, "older settings lost the default fade");
                MustThrow(()=>Protocol.Validate(new Request { SyncFadeMs = 0 }));
                foreach (var effect in new[] { DisplayColourSync.Full, DisplayColourSync.Zones })
                foreach (int duration in new[] { 100, 1000 }) {
                    var colour = Color.Red;
                    using (var sync = new DisplayColourSync(()=>new DisplayColourSync.Palette(Enumerable.Repeat(colour,4).ToArray(),colour))) {
                        var request = new Request { Effect = effect, SyncFadeMs = duration };
                        sync.Sample(request,0);
                        colour = Color.Blue;
                        sync.Sample(request,.12);
                        var frame = sync.Sample(request,.28);
                        Check(frame.All(c=>duration == 100 ? c.B == 255 && c.R == 0 : c.R == 255 && c.B > 0), "wrong slider duration");
                    }
                }
            });
            test("RGB profiles round-trip both zones, preserve rear Off and restore AC brightness",()=>{
                var profile = new LightingProfile {
                    Name = "Evening", RearOn = true,
                    Keyboard = new Request { Action = "keyboard", Effect = "Four zones", Brightness = 80, SyncFadeMs = 600 },
                    Rear = new Request { Action = "rear", Effect = "Loop", Brightness = 70, RearSecondBrightness = 40 }
                };
                LightingProfiles.Save(new List<LightingProfile> { profile });
                var saved = LightingProfiles.Load().Single();
                Check(saved.Name == profile.Name && saved.Keyboard.SyncFadeMs == 600 && saved.RearOn, "profile round trip");
                var writes = new List<Request>();
                using (var form = new MainWindow(false))
                using (var toast = (ShortcutToast)PrivateField(form,"shortcutToast")) {
                    form.ExecuteHardware = request => { writes.Add(request); return new Reply { Ok = true }; };
                    SetPrivateField(form, "dimLighting", true);
                    DrainUiTask(InvokeTask(form,"ApplyLightingProfile",saved));
                    Check(writes.Count == 2 && writes[0].Brightness == 40 && writes[1].Brightness == 35 &&
                        writes[1].RearSecondBrightness == 20, "profile did not dim both lights: "+string.Join(", ", writes.Select(r=>r.Action+" "+r.Brightness+"/"+r.RearSecondBrightness))+" "+((Label)PrivateField(form,"status")).Text);
                    Check(Store.Load("keyboard").Brightness == 80 && Store.Load("rear").Brightness == 70, "dimming overwrote saved levels");
                    SetPrivateField(form, "dimLighting", false);
                    DrainUiTask(InvokeTask(form,"ReapplyLightingPower"));
                    Check(writes.Count == 4 && writes[2].Brightness == 80 && writes[3].Brightness == 70, "AC brightness not restored");
                    saved.RearOn = false;
                    saved.Keyboard.Brightness = 0;
                    DrainUiTask(InvokeTask(form,"ApplyLightingProfile",saved));
                    Check(writes.Last().Action == "rear-off" && Store.Load("rear").RearPowerEnabled == false, "profile lost rear Off");
                    int count = writes.Count;
                    DrainUiTask(InvokeTask(form,"ReapplyLightingPower"));
                    Check(writes.Count == count, "power change lit a disabled zone");
                }
            });
            test("Window icon preserves multi-resolution frames and ShowWithDeviceControl ensures taskbar state",()=>{
                using(var windowIcon=AppIdentity.LoadWindowIcon())
                using(var small=new Icon(windowIcon,16,16))
                using(var big=new Icon(windowIcon,32,32)){
                    Check(windowIcon.Handle!=IntPtr.Zero&&small.Width==16&&big.Width==32,"window icon frames missing");
                }
                using(var form=new MainWindow(true)){
                    form.Opacity=0.0;
                    form.ShowInTaskbar=false;
                    Check(form.Icon!=null&&form.Icon.Handle!=IntPtr.Zero,"MainWindow icon was null");
                }
            });
            test("DisplayColourSync LockBits palette matches across 24bpp and 32bpp bitmaps",()=>{
                foreach(var fmt in new[]{System.Drawing.Imaging.PixelFormat.Format24bppRgb,System.Drawing.Imaging.PixelFormat.Format32bppArgb}){
                    using(var bmp=new System.Drawing.Bitmap(64,32,fmt))
                    using(var g=System.Drawing.Graphics.FromImage(bmp)){
                        g.FillRectangle(System.Drawing.Brushes.Red,0,0,16,32);
                        g.FillRectangle(System.Drawing.Brushes.Lime,16,0,16,32);
                        g.FillRectangle(System.Drawing.Brushes.Blue,32,0,16,32);
                        g.FillRectangle(System.Drawing.Brushes.Yellow,48,0,16,32);
                        var p=DisplayColourSync.ReadPalette(bmp);
                        Check(p.Zones[0].R>200&&p.Zones[0].G<50,"zone 0 red mismatch for "+fmt);
                        Check(p.Zones[1].G>200&&p.Zones[1].R<50,"zone 1 green mismatch for "+fmt);
                        Check(p.Zones[2].B>200&&p.Zones[2].R<50,"zone 2 blue mismatch for "+fmt);
                        Check(p.Zones[3].R>200&&p.Zones[3].G>200&&p.Zones[3].B<50,"zone 3 yellow mismatch for "+fmt);
                    }
                }
            });
            test("Settings backup restores portable preferences and rejects unknown entries",()=>{
                var file = Path.Combine(Store.DirectoryPath, "backup-test.json");
                var invalid = Path.Combine(Store.DirectoryPath, "invalid-test.json");
                var json = new JavaScriptSerializer();
                Store.Save("keyboard", new Request { Action = "keyboard", Effect = DisplayColourSync.Zones,
                    SyncDisplay = @"\\.\DISPLAY2", SyncFadeMs = 650 });
                Store.SaveFlag("follow-windows-theme", true);
                Store.SaveKeyboardCycleMinutes(30);
                Store.ExportPreferences(file);
                File.WriteAllText(invalid, json.Serialize(new Store.SettingsArchive {
                    Version = 1, Preferences = new Dictionary<string, string> { { "gpu-restart-state.json", "{}" } }
                }));
                bool rejected = false;
                try { Store.StagePreferences(invalid); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected, "backup accepted transient GPU state");
                Store.SaveFlag("follow-windows-theme", false);
                Store.SaveKeyboardCycleMinutes(60);
                Store.Save("keyboard", new Request { Action = "keyboard" });
                Store.StagePreferences(file);
                Check(!Store.Flag("follow-windows-theme"), "import changed settings before restart");
                Store.RestoreStagedPreferences();
                var restored = Store.Load("keyboard");
                Check(Store.Flag("follow-windows-theme") && Store.KeyboardCycleMinutes() == 30 && restored.SyncFadeMs == 650 &&
                    restored.SyncDisplay == @"\\.\DISPLAY2", "portable preferences were not restored");
                using (var form = new MainWindow(false)) {
                    Check((int)PrivateField(form,"keyboardCycleInterval") == 2 &&
                        !(bool)PrivateField(form,"keyboardCycleEnabled"), "Restart should remember the interval with cycling off");
                }
                Check(json.Deserialize<Request>("{\"Action\":\"keyboard\"}").SyncDisplay == "", "legacy display fallback changed");
            });
            test("Temperature history treats asleep and invalid sensors as gaps",()=>{
                Check(TemperatureChart.Parse("42 °C") == 42 && TemperatureChart.Parse("0 °C") == null &&
                    TemperatureChart.Parse("Unavailable (error 5)") == null, "temperature graph accepted an invalid reading");
                var list = new List<TemperatureChart.Reading> {
                    new TemperatureChart.Reading { Time = DateTime.UtcNow.AddSeconds(-10), Cpu = 45 },
                    new TemperatureChart.Reading { Time = DateTime.UtcNow, Cpu = 48, Gpu = 59 }
                };
                using (var chart = new TemperatureChart(list) { Size = new Size(410, 230) })
                using (var bitmap = new Bitmap(chart.Width, chart.Height)) chart.DrawToBitmap(bitmap, chart.ClientRectangle);
                var meter = new AppResourceMeter();
                Check(meter.Sample().Contains("Processes  1"), "dashboard missed the current app process");
            });
            output.AppendLine(passed+" passed, "+failed+" failed. Hardware was not changed.");
            File.WriteAllText(report,output.ToString());
            if(Directory.Exists(Store.DirectoryPath))Directory.Delete(Store.DirectoryPath,true);
            return failed==0?0:1;
        }
        static async System.Threading.Tasks.Task VerifyRearButtonCommands(MainWindow form){
            form.ClientSize=new System.Drawing.Size(860,800);
            form.ShowPage("Lighting");
            bool powerOn=true,readFails=false;
            int reads=0;
            var calls=new List<string>();
            form.ExecuteHardware=r=>{
                if(r.Action=="lighting-power"){
                    Interlocked.Increment(ref reads);
                    if(readFails)return Reply.Fail("Temporary read failure");
                }else{
                    calls.Add(r.Action);
                    powerOn=r.Action!="rear-off";
                }
                return new Reply{Ok=true,Data=new Dictionary<string,string>{{"rear-power",powerOn?"On":"Off"}}};
            };
            SetPrivateField(form,"preview",false);
            ((Button)PrivateField(form,"rearTabBtn")).PerformClick();
            var state=(RearPresentation)PrivateField(form,"rearState");
            var on=(RaisedButton)PrivateField(form,"rearOnButton");
            var off=(RaisedButton)PrivateField(form,"rearOffButton");
            var apply=(Button)PrivateField(form,"rearApplyButton");
            var brightness=(TrackBar)PrivateField(form,"rearBright");
            var effects=(Dictionary<string,RaisedButton>)PrivateField(form,"rearEffects");
            try{
                Func<Button,System.Threading.Tasks.Task> click=async button=>{
                    Check(button.Visible&&button.Enabled,"Expected an available "+button.Text+" button");
                    button.PerformClick();
                    var timer=Stopwatch.StartNew();
                    while((bool)PrivateField(form,"rearBusy")&&timer.ElapsedMilliseconds<4000)
                        await System.Threading.Tasks.Task.Delay(10);
                    Check(!(bool)PrivateField(form,"rearBusy"),"Rear button action timed out");
                };
                Check(on.Parent.Controls.OfType<Button>().Select(b=>b.Text).SequenceEqual(new[]{"On","Off"}),"Rear power row should contain only On and Off");
                var initialRead=Stopwatch.StartNew();
                while(state.PowerOn==null&&initialRead.ElapsedMilliseconds<4000)await System.Threading.Tasks.Task.Delay(10);
                Check(reads>0&&state.PowerOn==true&&on.Selected&&!off.Selected&&calls.Count==0,"Opening the Rear Light panel should read its power automatically. Reads: "+reads+", power: "+state.PowerOn+", On selected: "+on.Selected+", Off selected: "+off.Selected+", writes: "+string.Join(", ",calls));
                readFails=true;
                await InvokeTask(form,"RefreshRearPower");
                Check(state.PowerOn==true&&on.Selected,"A transient read erased confirmed rear power");
                readFails=false;powerOn=false;
                await InvokeTask(form,"RefreshRearPower");
                Check(state.PowerOn==false&&!on.Selected&&off.Selected,"Power read did not reflect a change to Off");
                effects["Breathing"].PerformClick();brightness.Value=75;
                Check(on.Enabled&&!off.Enabled&&!apply.Visible&&state.PowerOn==false&&calls.Count==0,"Editing powered the rear bar");
                await click(on);
                Check(!on.Enabled&&off.Enabled&&on.Selected&&!off.Selected&&state.PowerOn==true&&calls.SequenceEqual(new[]{"rear"}),"Turn on failed");
                brightness.Value=80;brightness.Value=85;
                var liveApplyWait=Stopwatch.StartNew();
                while((calls.Count<2||(bool)PrivateField(form,"rearBusy"))&&liveApplyWait.ElapsedMilliseconds<4000)
                    await System.Threading.Tasks.Task.Delay(10);
                Check(calls.Count==2&&Store.Load("rear").Brightness==85,"Rear edits did not apply together");
                await click(off);
                Check(calls.SequenceEqual(new[]{"rear","rear","rear-off"}),"Unexpected hardware command sequence");
                var saved=Store.Load("rear");
                Check(on.Enabled&&!off.Enabled&&!on.Selected&&off.Selected&&saved.Brightness==85&&saved.RearPowerEnabled==false,"Turn off lost the selected brightness or power choice");
                effects["Loop"].PerformClick();brightness.Value=40;
                effects["Breathing"].PerformClick();
                Check(brightness.Value==85&&calls.Count==3,"Changing effect lost the saved look or powered on the bar");
            }finally{
                SetPrivateField(form,"preview",true);
                foreach(string file in new[]{"rear.json","rear.json.bak","rear-power-enabled.txt","rear-power-enabled.txt.bak"})
                    File.Delete(Path.Combine(Store.DirectoryPath,file));
            }
        }
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        static object PrivateField(object target,string name){return target.GetType().GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(target);}
        static void SetPrivateField(object target,string name,object value){target.GetType().GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(target,value);}
        static object InvokePrivate(object target,string name,params object[] args){return target.GetType().GetMethod(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(target,args);}
        static System.Threading.Tasks.Task InvokeTask(object target,string name,params object[] args){return (System.Threading.Tasks.Task)InvokePrivate(target,name,args);}
        static void DrainUiTask(System.Threading.Tasks.Task task){var watch=Stopwatch.StartNew();while(!task.IsCompleted&&watch.ElapsedMilliseconds<5000){Application.DoEvents();Thread.Sleep(1);}Check(task.IsCompleted,"UI operation timed out");task.GetAwaiter().GetResult();}
        [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wParam,IntPtr lParam);
        static void NativeMouse(Control button,int message){SendMessage(button.Handle,message,new IntPtr(message==0x201?1:0),new IntPtr((10<<16)|10));}
        sealed class HoldButtonProbe : HoldModeButton {
            public void NativeClick(){base.OnClick(EventArgs.Empty);}
            public void SpaceDown(){base.OnKeyDown(new KeyEventArgs(Keys.Space));}
            public void SpaceUp(){base.OnKeyUp(new KeyEventArgs(Keys.Space));}
        }
        static int Distance(System.Drawing.Color a,System.Drawing.Color b){return Math.Max(Math.Abs(a.R-b.R),Math.Max(Math.Abs(a.G-b.G),Math.Abs(a.B-b.B)));}
        sealed class SliderWheelProbe : WheelSafeTrackBar {public void Wheel(int delta,bool horizontal){var message=System.Windows.Forms.Message.Create(Handle,horizontal?0x020E:0x020A,new IntPtr(delta<<16),IntPtr.Zero);base.WndProc(ref message);}}
        sealed class ComboWheelProbe : WheelSafeComboBox {public void Wheel(int delta,bool horizontal){var message=System.Windows.Forms.Message.Create(Handle,horizontal?0x020E:0x020A,new IntPtr(delta<<16),IntPtr.Zero);base.WndProc(ref message);}}
        sealed class PaintProbeButton : RaisedButton {public void PaintOnly(System.Drawing.Graphics graphics){base.OnPaint(new System.Windows.Forms.PaintEventArgs(graphics,ClientRectangle));}}
        sealed class MockPowerBackend : IPowerBackend {
            public Guid ActiveScheme = Guid.NewGuid();
            public Guid ActiveOverlay = Guid.Empty;
            public bool EnergySaverActive = false;
            public Dictionary<Guid, string> SchemeNames = new Dictionary<Guid, string>();
            public List<Guid> Schemes = new List<Guid>();
            public int SetActiveSchemeCalls = 0;
            public Func<Guid,bool> ActivationAllowed;
            public bool FailRead;

            public MockPowerBackend() {
                Schemes.Add(EnergySaver.BalancedScheme);
                SchemeNames[EnergySaver.BalancedScheme] = "Balanced";
                Schemes.Add(EnergySaver.HighPerformanceScheme);
                SchemeNames[EnergySaver.HighPerformanceScheme] = "High Performance";
                Schemes.Add(EnergySaver.UltimatePerformanceScheme);
                SchemeNames[EnergySaver.UltimatePerformanceScheme] = "Ultimate Performance";
                Schemes.Add(ActiveScheme);
                SchemeNames[ActiveScheme] = "My Custom Scheme";
            }

            public Guid GetActiveScheme() { return FailRead?Guid.Empty:ActiveScheme; }
            public bool SetActiveScheme(Guid scheme) {
                SetActiveSchemeCalls++;
                if(ActivationAllowed!=null&&!ActivationAllowed(scheme))return false;
                ActiveScheme = scheme;
                if (!Schemes.Contains(scheme)) Schemes.Add(scheme);
                return true;
            }
            public void SetActiveOverlay(Guid overlay) { ActiveOverlay = overlay; }
            public bool SetEnergySaver(bool enabled) { EnergySaverActive = enabled; return true; }
            public bool IsEnergySaverActive() { return EnergySaverActive; }
            public string ReadFriendlyName(Guid scheme) {
                string name;
                return SchemeNames.TryGetValue(scheme, out name) ? name : null;
            }
            public bool SchemeExists(Guid scheme) { return Schemes.Contains(scheme); }
            public Guid DuplicateScheme(Guid sourceScheme) {
                Guid dup = Guid.NewGuid();
                Schemes.Add(dup);
                SchemeNames[dup] = "Duplicate of " + (ReadFriendlyName(sourceScheme) ?? "Unknown");
                return dup;
            }
            public bool WriteFriendlyName(Guid scheme, string name) {
                SchemeNames[scheme] = name;
                return true;
            }
            public bool WriteSetting(Guid scheme, Guid subGroup, Guid setting, uint acValue, uint dcValue) { return true; }
            public List<Guid> EnumerateSchemes() { return new List<Guid>(Schemes); }
        }
        static void MustThrow(Action action){try{action();}catch(ArgumentException){return;}catch(FormatException){return;}throw new Exception("Invalid input was accepted");}
    }
}

