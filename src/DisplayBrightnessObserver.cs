using System;
using System.Management;
using System.Threading;

namespace GTBook {
    // OEM/Windows brightness changes do not always pass through F1/F2's hook.
    // Observe the actual display event as well; the hook still covers endpoint presses.
    public sealed class DisplayBrightnessObserver : IDisposable {
        readonly Action<int> changed;
        readonly ManualResetEvent stop=new ManualResetEvent(false);
        readonly AutoResetEvent reconnect=new AutoResetEvent(false);
        readonly bool monitor;
        int disposed,last=-1;
        public DisplayBrightnessObserver(Action<int> changed,bool monitor=true){
            this.changed=changed;this.monitor=monitor;
            if(monitor)new Thread(Watch){IsBackground=true,Name="GTBOOK display brightness"}.Start();
        }
        internal void Observe(object value){
            if(Volatile.Read(ref disposed)!=0||value==null)return;
            int percent;try{percent=Convert.ToInt32(value);}catch{return;}
            if(percent<0||percent>100||Interlocked.Exchange(ref last,percent)==percent)return;
            if(Volatile.Read(ref disposed)==0)changed(percent);
        }
        void Watch(){
            try{while(!stop.WaitOne(0)){
                try{
                    var scope=new ManagementScope(@"\\.\root\wmi",new ConnectionOptions{Timeout=TimeSpan.FromSeconds(3)});
                    using(var watcher=new ManagementEventWatcher(scope,new WqlEventQuery("SELECT * FROM WmiMonitorBrightnessEvent"))){
                        watcher.EventArrived+=(s,e)=>{try{Observe(e.NewEvent["Brightness"]);}catch(Exception error){Store.Log("Brightness event: "+error.Message);}};
                        watcher.Stopped+=(s,e)=>{try{reconnect.Set();}catch(ObjectDisposedException){}};
                        reconnect.Reset();watcher.Start();
                        WaitHandle.WaitAny(new WaitHandle[]{stop,reconnect});
                        try{watcher.Stop();}catch{}
                    }
                }catch(Exception error){Store.Log("Brightness observer: "+error.Message);}
                if(stop.WaitOne(5000))break;
            }}finally{stop.Dispose();reconnect.Dispose();}
        }
        public void Dispose(){
            if(Interlocked.Exchange(ref disposed,1)!=0)return;
            stop.Set();if(!monitor){stop.Dispose();reconnect.Dispose();}
        }
    }
}
