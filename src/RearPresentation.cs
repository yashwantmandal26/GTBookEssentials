using System;
namespace GTBook {
    public sealed class RearPresentation {
        public bool? PowerOn {get;private set;}
        public bool PreviewDraft {get;set;}
        public bool HasEdits {get;private set;}
        public string Failure {get;private set;}
        public bool IsStarting {get;private set;}
        public bool MusicActive {get{return !IsStarting&&PowerOn==true&&applied!=null&&applied.Action=="rear-music";}}
        public bool FollowsPowerMode {get{return PowerOn==true&&applied!=null&&applied.Effect=="Default";}}
        public string PowerCaption {get{
            if(IsStarting)return "Starting music sync…";
            if(PowerOn==null)return Failure!=null?"Rear power could not be confirmed.":"Reading rear light power…";
            if(PowerOn==false)return "Light is off · On uses the look below.";
            if(MusicActive)return "Light is on · Music sync is active.";
            return HasEdits?"Light is on · Rear changes selected.":"Light is on";
        }}
        public bool CanApply(Request draft){return PowerOn==true&&(applied==null||!RearLighting.SameLook(applied,draft));}
        Request applied;
        static Request Clone(Request r){return new Request{Action=r.Action,Mode=r.Mode,Effect=r.Effect,Colors=(string[])r.Colors.Clone(),Brightness=r.Brightness,Speed=r.Speed,Enabled=r.Enabled,RearPowerEnabled=r.RearPowerEnabled,RearSecondBrightness=r.RearSecondBrightness,KeepAwake=r.KeepAwake,ZoneEffect=r.ZoneEffect,Step=r.Step};}
        internal Request AppliedLook() { return applied == null ? null : Clone(applied); }
        public void Edited(){HasEdits=true;}
        public void Edited(Request draft){HasEdits=applied==null||!RearLighting.SameLook(applied,draft);}
        public void Applied(Request r){IsStarting=false;PreviewDraft=false;HasEdits=false;Failure=null;PowerOn=r.Action!="rear-off"&&r.Brightness>0;applied=Clone(r);}
        public void Failed(){IsStarting=false;PowerOn=null;PreviewDraft=false;Failure="Not confirmed";}
        public void Starting(){IsStarting=true;PowerOn=null;applied=null;PreviewDraft=false;Failure=null;}
        public void ObservePower(bool on){if(PowerOn!=on){applied=null;PreviewDraft=false;}PowerOn=on;Failure=null;}
        public Request Illustration(Request draft){
            var selected=Clone(!PreviewDraft&&applied!=null?applied:draft);
            if(!PreviewDraft&&PowerOn!=true&&(Failure==null||applied==null)){selected.Action="rear-off";selected.Brightness=0;}
            return selected;
        }
        public string Badge {get{return PowerOn==true?"ON":PowerOn==false?"OFF":"";}}
        public string Caption(Request draft){
            if(IsStarting)return "STARTING · waiting for the rear controller";
            if(PreviewDraft)return (PowerOn==false?"DEVICE OFF":"SELECTED LOOK")+" · preview only · not applied";
            if(Failure!=null)return "NOT CONFIRMED · rear light command failed";
            if(PowerOn==false)return HasEdits?"OFF · changes selected, not applied":"OFF · rear light disabled";
            if(applied!=null)return (MusicActive?"MUSIC · ":"ON · ")+RearLighting.Label(applied.Effect)+(HasEdits?" · changes selected, not applied":" · controller acknowledged");
            if(PowerOn==true)return HasEdits?"ON · showing draft · Apply to update":"ON · selected-effect simulation";
            return "Reading rear light power…";
        }
    }
}
