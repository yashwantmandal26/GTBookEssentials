using System;
using System.IO;
using Microsoft.Win32;

namespace GTBook {
    public static class ShutdownPower {
        const string PowerPath = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power";
        public static bool? FastStartupEnabled() {
            using(var key=Registry.LocalMachine.OpenSubKey(PowerPath)) {
                object value=key==null?null:key.GetValue("HiberbootEnabled");
                if(value==null)return null;
                int number=Convert.ToInt32(value);
                return number==0?false:number==1?(bool?)true:null;
            }
        }
        static bool Managed() {
            using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\System"))
                return key!=null&&key.GetValue("HiberbootEnabled")!=null;
        }
        public static void SetFastStartup(bool enabled) {
            SetFastStartup(enabled, value=>{
                using(var key=Registry.LocalMachine.OpenSubKey(PowerPath,true)) {
                    if(key==null)throw new IOException("Windows shutdown settings are unavailable.");
                    key.SetValue("HiberbootEnabled",value?1:0,RegistryValueKind.DWord);
                }
            },FastStartupEnabled,Managed);
        }
        internal static void SetFastStartup(bool enabled,Action<bool> write,Func<bool?> read,Func<bool> managed) {
            if(managed())throw new IOException("Fast Startup is managed by Windows policy. Change it through your administrator.");
            if(!read().HasValue)throw new IOException("Windows Fast Startup could not be read; no change was made.");
            write(enabled);
            if(read()!=enabled)throw new IOException("Windows did not confirm the Fast Startup change. Reopen Settings to check it.");
        }
    }
}
