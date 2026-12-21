using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GTBook {
    public sealed partial class MainWindow {
        static readonly string[] Strategies={"Manual","Power Source","Smart Auto"};
        SwitchingRules switching;
        ModeDecision decision=new ModeDecision();
        SystemLoad loadMeter=new SystemLoad();
        readonly Timer switchTimer=new Timer{Interval=2000};
        Button switchingButton;
        bool evaluating;
        DateTime lastSwitchRefresh;
        double nextAttempt;
        string SwitchingCaption {get{return "Mode switching  ·  "+Strategies[switching.Strategy]+"   ›";}}

        void InitializeSwitching(){
            switching=preview?new SwitchingRules():SwitchingRules.Load();
            switchTimer.Tick+=async delegate{await EvaluateSwitching();};
            Disposed+=delegate{switchTimer.Dispose();};
            heatOwned=!preview && Store.Flag("heat-fan-override");
            Shown+=delegate{switchTimer.Enabled=!preview;};
        }
        void ChangeSwitching(SwitchingRules rules){
            switching=rules;
            decision=new ModeDecision();
            loadMeter=new SystemLoad();
            nextAttempt=0;

            if(switchingButton!=null && !switchingButton.IsDisposed)switchingButton.Text=SwitchingCaption;
        }
        void ManualOverride(){
            if(switching.Strategy==0)return;
            switching.Strategy=0;
            ChangeSwitching(switching);
            try{if(!preview)switching.Save();}
            catch(Exception ex){Store.Log("Could not save Manual mode | "+ex.Message);}
        }
        static int Supply(){
            var source=SystemInformation.PowerStatus.PowerLineStatus;
            return source==PowerLineStatus.Online?1:source==PowerLineStatus.Offline?0:-1;
        }
        readonly FanHeatMonitor heat=new FanHeatMonitor();
        bool heatOwned;
        void OwnHeatFans(bool owned){
            if(heatOwned==owned)return;
            heatOwned=owned;
            try{Store.SaveFlag("heat-fan-override",owned);}
            catch(Exception ex){Store.Log("Fan override preference | "+ex.Message);}
        }
        async Task CheckFanHeat(){
            if(temperatures.Count==0 || busy || takingControl || fanChanging || operations.CurrentCount==0)return;
            var sample=temperatures[temperatures.Count-1];
            if((DateTime.UtcNow-sample.Time).TotalSeconds>9)return;
            heat.Observe(sample.Cpu,sample.Gpu,sample.Time);
            string state;
            if(!snapshot.TryGetValue("cooling",out state))return;
            if(confirmedMode==3 && state=="Full fan override"){OwnHeatFans(false);return;}
            if(state=="Firmware auto"){
                OwnHeatFans(false);
                if(!heat.Hot)return;
                await Run(new Request{Action="fan",Enabled=true},null);
                if(snapshot.TryGetValue("cooling",out state)&&state=="Full fan override"){
                    OwnHeatFans(true);
                    Store.Log("Temperature override | Max confirmed");
                    UpdateCoolingTile(state);
                }
            }else if(state=="Full fan override" && heatOwned && heat.Cooled){
                await Run(new Request{Action="auto"},null);
                if(snapshot.TryGetValue("cooling",out state)&&state=="Firmware auto"){
                    OwnHeatFans(false);
                    Store.Log("Temperature override | Auto restored");
                }
            }
        }
        async Task EvaluateSwitching(){
            if(preview || evaluating || HardwareUnavailable)return;
            string conflict;
            if(snapshot.TryGetValue("conflict",out conflict) && conflict.Length>0)return;
            evaluating=true;
            try{
                var meter=loadMeter;
                if(!hardwareReady || (DateTime.UtcNow-readingsUpdatedUtc).TotalSeconds>=5){
                    if((DateTime.UtcNow-lastSwitchRefresh).TotalSeconds<10 && !hardwareReady)return;
                    lastSwitchRefresh=DateTime.UtcNow;
                    await RefreshReadings();
                }
                if(meter!=loadMeter || HardwareUnavailable || !hardwareReady || confirmedMode<0)return;
                await CheckFanHeat();
                if(switching.Strategy==0 || meter!=loadMeter || HardwareUnavailable)return;
                int source=Supply();
                int load=switching.Strategy==2?await Task.Run(()=>meter.Read()):0;
                if(meter!=loadMeter || HardwareUnavailable || source!=Supply() || !hardwareReady)return;
                double now=(double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;
                int target=decision.Target(switching,source,load,now);
                if(switching.Strategy==2 && target>=0){
                    var latest=temperatures.Count==0?new TemperatureChart.Reading():temperatures[temperatures.Count-1];
                    bool fresh=(DateTime.UtcNow-latest.Time).TotalSeconds<20;
                    float charge=SystemInformation.PowerStatus.BatteryLifePercent;
                    target=decision.Limit(target,source,(int)Math.Round(charge*100),fresh?latest.Cpu??-1:-1,fresh?latest.Gpu??-1:-1);
                }
                if(target<0 || target==confirmedMode || now<nextAttempt || busy || takingControl || operations.CurrentCount==0)return;
                nextAttempt=now+10;
                Store.Log(Strategies[switching.Strategy]+" | "+(source==1?"Charger":"Battery")+" | "+PerformanceModes.Names[target]);
                await Run(new Request{Action="mode",Mode=target},null);
                if(meter==loadMeter && confirmedMode==target)nextAttempt=0;
            }catch(Exception ex){Store.Log("Mode switching | "+ex.Message);}
            finally{evaluating=false;}
        }

        void ConfigureSwitching(){
            using(var dialog=new Form{Text="Mode switching",StartPosition=FormStartPosition.CenterParent,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
                BackColor=Theme.White,ForeColor=ink,Font=new Font("Segoe UI",10f),AutoScaleMode=AutoScaleMode.None,
                ClientSize=new Size(S(490),S(486)),ShowInTaskbar=false}){
                Action<Control,int,int,int,int> add=(c,x,y,w,h)=>{
                    c.SetBounds(S(x),S(y),S(w),S(h));dialog.Controls.Add(c);
                };
                Func<string[],int,string,ComboBox> choice=(names,index,name)=>{
                    var box=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=name};
                    box.Items.AddRange(names);box.SelectedIndex=index;return box;
                };
                dialog.Shown+=delegate{Theme.ApplyChrome(dialog);};
                int selected=switching.Strategy;
                bool expanded=false;
                Action layout=null;
                var tabs=new RaisedButton[3];
                for(int i=0;i<3;i++){
                    int index=i;
                    tabs[i]=(RaisedButton)Button(Strategies[i],()=>{selected=index;layout();});
                    add(tabs[i],20+i*152,18,146,36);
                }
                var hint=Label("",10f);
                add(hint,20,68,450,46);
                var readings=Label("",9.5f,true);
                add(readings,20,115,450,26);
                var summary=Label("",9.5f);
                add(summary,20,145,450,50);
                var customize=Button("",()=>{expanded=!expanded;layout();});
                add(customize,20,198,450,32);
                var battery=Label("Battery",10,true);
                var ac=Label("Charger",10,true);
                add(battery,168,0,140,24);add(ac,326,0,140,24);
                var boxes=new ComboBox[8];
                var labels=new Label[4];
                var rows=new[]{"Use mode","Light","Everyday","Heavy"};
                var surface=Theme.Tone(Color.FromArgb(241,244,249),Color.FromArgb(20,25,36));
                for(int row=0;row<4;row++){
                    labels[row]=Label(rows[row]);
                    add(labels[row],20,0,145,28);
                    for(int col=0;col<2;col++){
                        int i=2*row+col;
                        var box=boxes[i]=choice(new[]{"Quiet","Balanced","Performance"},switching.Modes[i],rows[row]+(col==0?" battery":" charger"));
                        box.FlatStyle=FlatStyle.Flat;box.BackColor=surface;box.ForeColor=ink;
                        add(box,168+158*col,0,144,30);
                    }
                }
                var fields=new NumericUpDown[4];
                var captions=new Label[4];
                var titles=new[]{"Everyday (%)","Heavy (%)","Raise after (s)","Lower after (s)"};
                int[] values={switching.Medium,switching.High,switching.Rise,switching.Fall};
                for(int i=0;i<4;i++){
                    int x=20+114*i;
                    captions[i]=Label(titles[i],9f,true);
                    add(captions[i],x,0,114,23);
                    fields[i]=new NumericUpDown{BackColor=surface,ForeColor=ink,Minimum=i<2?1:2,Maximum=i<2?100:300,Value=values[i],AccessibleName=titles[i]};
                    add(fields[i],x,0,104,28);
                }
                var reset=Button("Restore defaults",()=>{
                    var defaults=new SwitchingRules();
                    for(int i=2;i<8;i++)boxes[i].SelectedIndex=defaults.Modes[i];
                    fields[0].Value=defaults.Medium;fields[1].Value=defaults.High;
                    fields[2].Value=defaults.Rise;fields[3].Value=defaults.Fall;
                });
                add(reset,20,0,166,34);
                var cancel=Button("Cancel",()=>dialog.Close());
                dialog.CancelButton=cancel;
                add(cancel,218,0,118,36);
                var save=Button("Save",()=>{
                    var rules=new SwitchingRules{Strategy=selected,Medium=(int)fields[0].Value,High=(int)fields[1].Value,Rise=(int)fields[2].Value,Fall=(int)fields[3].Value};
                    for(int i=0;i<8;i++)rules.Modes[i]=boxes[i].SelectedIndex;
                    if(!rules.Valid){selected=2;expanded=true;layout();MessageBox.Show(dialog,"Set Everyday below Heavy.","Mode switching");return;}
                    try{if(!preview)rules.Save();}
                    catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Could not save settings");return;}
                    ChangeSwitching(rules);dialog.Close();
                });
                ((RaisedButton)save).Primary=true;
                add(save,348,0,122,36);
                dialog.AcceptButton=save;
                Action refresh=()=>{
                    if(selected!=2)return;
                    readings.Text=switching.Strategy!=2?"Monitoring starts when you save Smart Auto.":decision.Reason.Length>0?decision.Reason:
                        loadMeter.Cpu<0?"Waiting for usage readings…":"CPU "+Percent(loadMeter.Cpu)+(loadMeter.Gpu>=0?"    GPU "+Percent(loadMeter.Gpu):"    CPU only")+"    ·    "+(Supply()==1?"Plugged in":"On battery");
                };
                layout=()=>{
                    bool smart=selected==2, details=smart&&expanded;
                    for(int i=0;i<3;i++)tabs[i].Selected=i==selected;
                    hint.Text=new[]{"Choose a mode on Overview or use a shortcut. Your choice stays active until you change it.","Pick a mode for each power source. Essentials switches when you plug in or unplug.","Adjusts to sustained CPU or GPU use. Heat limits Performance, and low battery switches to Quiet."}[selected];
                    readings.Visible=summary.Visible=customize.Visible=smart;
                    summary.Text="Battery    "+boxes[2].Text+" → "+boxes[4].Text+" → "+boxes[6].Text+Environment.NewLine+
                        "Charger   "+boxes[3].Text+" → "+boxes[5].Text+" → "+boxes[7].Text;
                    customize.Text=details?"Hide advanced settings":"Customize modes and timing";
                    int y=smart?242:116;
                    battery.Visible=ac.Visible=details||selected==1;
                    battery.Top=ac.Top=S(y);
                    if(details||selected==1)y+=26;
                    for(int row=0;row<4;row++){
                        bool show=row==0?selected==1:details;
                        labels[row].Visible=boxes[row*2].Visible=boxes[row*2+1].Visible=show;
                        labels[row].Top=S(y+3);boxes[row*2].Top=boxes[row*2+1].Top=S(y);
                        if(show)y+=36;
                    }
                    for(int i=0;i<4;i++){
                        captions[i].Visible=fields[i].Visible=details;
                        captions[i].Top=S(y+5);fields[i].Top=S(y+28);
                    }
                    if(details)y+=62;
                    reset.Visible=details;
                    reset.Top=save.Top=cancel.Top=S(y+8);
                    dialog.ClientSize=new Size(S(490),S(y+64));
                    if(dialog.Visible){
                        var area=Screen.FromControl(dialog).WorkingArea;
                        dialog.Top=Math.Max(area.Top,Math.Min(dialog.Top,area.Bottom-dialog.Height));
                    }
                    refresh();
                };
                foreach(var box in boxes)box.SelectedIndexChanged+=delegate{layout();};
                layout();
                using(var live=new Timer{Interval=1500}){
                    live.Tick+=delegate{refresh();};live.Start();
                    dialog.ShowDialog(this);
                }
            }
        }
        static string Percent(int value){return value+"%";}
    }
}
