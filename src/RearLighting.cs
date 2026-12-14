using System;
using System.Collections.Generic;
using System.IO;

namespace GTBook {
    public sealed class RearLook {
        public string FirstColour, SecondColour;
        public int Brightness, SecondBrightness, Speed;
    }

    public static class RearLighting {
        public static readonly string[] Names={"Static","Breathing","Rhythm","Beat","Loop","Cover","Default"};
        public static bool UsesSecondColour(string effect){return effect=="Loop"||effect=="Cover";}
        public static bool IsMusic(string effect){return effect=="Rhythm"||effect=="Beat";}
        public static int SecondBrightness(Request r){return r.RearSecondBrightness??r.Brightness;}
        public static string Label(string effect){
            if(effect=="Static")return "Always On";
            if(effect=="Breathing")return "Breath";
            return effect;
        }
        public static void RememberLook(Request r){
            if(r.Effect=="Default")return;
            if(r.RearLooks==null)r.RearLooks=new Dictionary<string, RearLook>();
            r.RearLooks[r.Effect]=new RearLook{FirstColour=r.Colors[0],SecondColour=r.Colors[1],Brightness=r.Brightness,SecondBrightness=SecondBrightness(r),Speed=r.Speed};
        }
        public static void SelectLook(Request r,string effect){
            r.Effect=effect;
            RearLook look;
            if(r.RearLooks==null||!r.RearLooks.TryGetValue(effect,out look)||look==null)
                look=new RearLook{FirstColour="#FFFFFF",SecondColour="#30EBE7",Brightness=100,SecondBrightness=100,Speed=1};
            r.Colors[0]=ValidColour(look.FirstColour,"#FFFFFF");
            r.Colors[1]=ValidColour(look.SecondColour,"#30EBE7");
            r.Brightness=Math.Max(1,Math.Min(100,look.Brightness));
            r.RearSecondBrightness=Math.Max(0,Math.Min(100,look.SecondBrightness));
            r.Speed=Math.Max(1,Math.Min(9,look.Speed));
        }
        static string ValidColour(string colour,string fallback){
            try{Protocol.Color(colour);return colour;}
            catch(ArgumentException){return fallback;}
            catch(FormatException){return fallback;}
        }
        public static Request RestoreCommand(Request saved,bool resumeMusic){
            if(saved.RearPowerEnabled==false||saved.Action=="rear-off")
                return new Request{Action="rear-off"};
            if(saved.Action!="rear"&&saved.Action!="rear-music")return null;
            if(saved.Brightness==0)return new Request{Action="rear-off"};
            bool music=IsMusic(saved.Effect);
            return new Request{
                Action=music&&resumeMusic?"rear-music":"rear",
                Effect=music&&!resumeMusic?"Static":saved.Effect,
                Colors=(string[])saved.Colors.Clone(),Brightness=saved.Brightness,Speed=saved.Speed,RearSecondBrightness=saved.RearSecondBrightness
            };
        }
        public static bool SameLook(Request a,Request b){return a.Effect==b.Effect&&(a.Effect=="Default"||(a.Brightness==b.Brightness&&a.Colors[0]==b.Colors[0]&&(!UsesSecondColour(a.Effect)||(a.Colors[1]==b.Colors[1]&&SecondBrightness(a)==SecondBrightness(b)))&&(a.Effect!="Breathing"||a.Speed==b.Speed)));}
        public static string Description(string effect){
            switch(effect){
                case "Default":return "Follows the current GT Book performance mode.";
                case "Rhythm":case "Beat":return "Reacts to audio on the default Windows output.";
                case "Loop":case "Cover":return "Set a colour and brightness for each part of the effect.";
                default:return "Choose a colour and brightness.";
            }
        }
        public static byte[] Frame(Request r,int performanceMode=0){
            if(r.Effect=="Default"){
                if(performanceMode<0||performanceMode>2)throw new IOException("The firmware performance mode could not be read for the default rear effect.");
                var preset=new byte[17];preset[0]=0x34;preset[1]=0x0e;preset[2]=(byte)(7+performanceMode);preset[9]=1;
                return preset;
            }
            var packet=Protocol.Rear(r.Effect,r.Colors[0],r.Brightness,UsesSecondColour(r.Effect)?4:1);
            if(UsesSecondColour(r.Effect)){Array.Copy(Protocol.Color(r.Colors[1]),0,packet,12,3);packet[15]=Protocol.RearLevel(SecondBrightness(r));}
            return packet;
        }
        // The gate can turn the bar off even if its UART is missing or busy.
        public static void Power(bool enabled,Action<bool> write,Func<bool> read,Action<int> wait){
            write(enabled);
            for(int i=0;i<8;i++){if(i>0)wait(80);if(read()==enabled)return;}
            throw new IOException("Rear power-"+(enabled?"on":"off")+" read-back did not match. Check the device state before retrying.");
        }
        public static bool StopsMusic(string action){return action=="rear"||action=="rear-off";}
    }
    public static class RearMusic {
        public const string ReadyName=@"Local\GTBookRearMusicReady";
        public static int Stream(Func<bool> stopping,Func<bool> ownerAlive,Func<double> peak,Action<byte> send,Action ready,Action wait){
            int frames=0;
            while(!stopping()&&ownerAlive()){
                send((byte)Math.Round(Math.Max(0,Math.Min(1,peak()))*255));
                if(frames++==0)ready();wait();
            }
            return frames;
        }
    }
}
