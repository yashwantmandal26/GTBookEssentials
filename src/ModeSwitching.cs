using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace GTBook {
    internal sealed class SwitchingRules {
        public int Strategy {get;set;}
        public int Medium=30, High=75, Rise=10, Fall=60;
        // Fixed, low, medium and high load, with battery first in each pair.
        public int[] Modes={0,1, 0,0, 0,1, 1,2};
        internal bool Valid {
            get {return Strategy>=0 && Strategy<=2 && Medium>=1 && Medium<High && High<=100
                && Rise>=2 && Rise<=300 && Fall>=2 && Fall<=300
                && Modes!=null && Modes.Length==8 && Modes.All(m=>m>=0 && m<=2);}
        }
        static string FileName {get{return Path.Combine(Store.DirectoryPath,"mode-switching.json");}}
        internal void Save(){
            if(!Valid)throw new ArgumentException("The medium threshold must be lower than the high threshold.");
            Store.AtomicText(FileName,new JavaScriptSerializer().Serialize(this));
        }
        internal static SwitchingRules Load(){
            try{
                if(File.Exists(FileName)){
                    var rules=new JavaScriptSerializer().Deserialize<SwitchingRules>(File.ReadAllText(FileName));
                    if(rules!=null && rules.Valid)return rules;
                    Store.Log("Invalid mode switching preferences. Using Manual.");
                }
            }catch(Exception ex){Store.Log("Mode switching preferences | "+ex.Message);}
            return new SwitchingRules();
        }
    }

    internal sealed class FanHeatMonitor {
        internal bool Hot, Cooled;
        DateTime? coolSince;
        DateTime last;
        bool gpuWasHot;
        internal void Observe(int? cpu,int? gpu,DateTime time){
            if(time<=last)return;
            if((time-last).TotalSeconds>12)coolSince=null;
            last=time;
            if(gpu>=85)gpuWasHot=true;
            if(cpu>=88 || gpu>=85)Hot=true;
            if(cpu<=80 && (gpu<=77 || (!gpu.HasValue && !gpuWasHot))){
                if(!coolSince.HasValue)coolSince=time;
                Cooled=(time-coolSince.Value).TotalSeconds>=30;
                if(Cooled){Hot=false;gpuWasHot=false;}
            }else{coolSince=null;Cooled=false;}
        }
    }

    internal sealed class ModeDecision {
        bool warm, low;
        internal string Reason="";
        internal int Limit(int target,int power,int battery,int cpu,int gpu){
            if(cpu>=88 || gpu>=85)warm=true;
            else if(cpu>=0 && cpu<=80 && (gpu<0 || gpu<=77))warm=false;
            if(power==1 || battery>=25)low=false;
            else if(power==0 && battery>=0 && battery<=20)low=true;
            Reason=warm?"Cooling down · Balanced limit":low?"Low battery · Quiet limit":"";
            if(low){Reason="Low battery · Quiet limit";return Math.Min(0,target);}
            return warm?Math.Min(1,target):target;
        }
        int source=-1, tier;
        double last=-1;
        readonly double[] changed={0,0};
        readonly bool[] above={false,false};
        public int Target(SwitchingRules rules,int power,int load,double now){
            if(rules.Strategy==0 || power<0 || power>1){source=-1;return -1;}
            if(rules.Strategy==1)return rules.Modes[power];
            if(load<0){last=-1;return -1;}
            // Track both boundaries independently. A spike after sustained medium
            // usage must not inherit the time already spent above Medium.
            bool reset=source!=power || last<0 || now-last>6 || now<last;
            source=power;
            last=now;
            for(int i=0;i<2;i++){
                bool active=load>=(i==0?rules.Medium:rules.High);
                if(reset || active!=above[i])changed[i]=now;
                above[i]=active;
                if(active && now-changed[i]>=rules.Rise)tier=Math.Max(tier,i+1);
                if(!active && now-changed[i]>=rules.Fall)tier=Math.Min(tier,i);
            }
            return rules.Modes[2+2*tier+power];
        }
    }

    internal sealed class SystemLoad {
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        long previousIdle,previousTotal;
        Dictionary<string,long> previousGpu;
        long gpuTime;
        internal int Cpu=-1,Gpu=-1;
        internal int Read(){
            long idle,kernel,user;
            Cpu=Gpu=-1;
            if(GetSystemTimes(out idle,out kernel,out user)){
                long total=kernel+user,delta=total-previousTotal;
                if(previousTotal>0 && delta>0)Cpu=(int)Math.Round(100.0*(delta-(idle-previousIdle))/delta);
                previousTotal=total;previousIdle=idle;
            }
            try{
                // GPU Engine running time is in 100 ns units. Sum processes on
                // each physical engine, then use the busiest engine across adapters.
                var data=new PerformanceCounterCategory("GPU Engine").ReadCategory()["Running Time"];
                long now=Stopwatch.GetTimestamp();
                var current=new Dictionary<string,long>();
                var engines=new Dictionary<string,long>();
                foreach(InstanceData item in data.Values){
                    string key=item.InstanceName;
                    int start=key.IndexOf("_luid_",StringComparison.OrdinalIgnoreCase);
                    if(start<0)continue;
                    current[key]=item.RawValue;
                    long before,sum;
                    if(previousGpu==null || !previousGpu.TryGetValue(key,out before))continue;
                    string engine=key.Substring(start);
                    engines.TryGetValue(engine,out sum);
                    engines[engine]=sum+Math.Max(0,item.RawValue-before);
                }
                if(engines.Count>0 && now>gpuTime)
                    Gpu=(int)Math.Min(100,Math.Round(engines.Values.Max()*1e-5*Stopwatch.Frequency/(now-gpuTime)));
                previousGpu=current;gpuTime=now;
            }catch(Exception){previousGpu=null;} // CPU-only on systems without GPU counters.
            return Math.Max(Cpu,Gpu);
        }
    }
}
