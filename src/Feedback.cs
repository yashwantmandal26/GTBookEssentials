using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace GTBook {
    public enum FeedbackKind { Message,Mode,Brightness,Keyboard,Error,KeyboardBrightness }
    public sealed class FeedbackNotice {
        public FeedbackKind Kind;
        public string Title="",Detail="";
        public int Percent=-1,Mode=-1,RequestedMode=-1;
        public Color[] Zones;
        public bool IsPending;
        public bool IsPassive;
        private string customControlLabel;
        public string ControlLabel{
            get{
                if(!string.IsNullOrEmpty(customControlLabel))return customControlLabel;
                return Kind==FeedbackKind.Brightness?"Screen brightness":Kind==FeedbackKind.KeyboardBrightness?"Keyboard brightness":"";
            }
            set{customControlLabel=value;}
        }
        public static FeedbackNotice Pending(Request request){
            if(request.Action=="mode")return new FeedbackNotice{Kind=FeedbackKind.Mode,Title=PerformanceModes.Names[request.Mode]+" mode",Detail="",Mode=-1,RequestedMode=request.Mode,IsPending=true};
            if(request.Action=="screen-brightness")return new FeedbackNotice{Kind=FeedbackKind.Brightness,Title="Screen brightness",Detail="",IsPending=true};
            if(request.Action=="rear-off"||request.Action=="rear"||request.Action=="rear-music"){
                var rn=new FeedbackNotice{Kind=FeedbackKind.KeyboardBrightness,Title=request.Action=="rear-off"||request.Brightness==0?"Off":request.Brightness+"%",Percent=request.Brightness,IsPending=true};
                rn.ControlLabel="Rear light bar";
                return rn;
            }
            if(request.Action=="auto"||request.Action=="fan"||request.Action=="usb")return new FeedbackNotice{Title=request.Action=="usb"?"USB charging "+(request.Enabled?"ON":"OFF"):request.Action=="auto"?"Automatic cooling":"Maximum fans",Detail="",IsPending=true};
            var notice=Applied(request,new Reply{Ok=true});notice.IsPending=true;notice.Detail="";return notice;
        }
        public static FeedbackNotice Applied(Request r,Reply reply){
            if(!reply.Ok){
                if(r.Action=="mode"){
                    if(reply.Data.ContainsKey("cooling-restore-failed"))return new FeedbackNotice{Kind=FeedbackKind.Error,Mode=r.Mode,Title="Cooling restore failed",Detail=reply.Message};
                    if(reply.Data.ContainsKey("partial"))return new FeedbackNotice{Kind=FeedbackKind.Error,Mode=2,Title="Turbo partially applied",Detail=reply.Message};
                }
                return new FeedbackNotice{Kind=FeedbackKind.Error,Title="Couldn't apply that",Detail=reply.Message};
            }
            if(r.Action=="mode"){
                string[] names={"Quiet","Balanced","Performance","Turbo"};
                if(r.Mode<0||r.Mode>3||!reply.Data.ContainsKey("mode")||reply.Data["mode"]!=names[r.Mode])return new FeedbackNotice{Kind=FeedbackKind.Error,Title="Mode not confirmed",Detail="Wait a moment for live sync, then try again."};
                string cooling=reply.Data.ContainsKey("cooling")?reply.Data["cooling"]:"";
                string detail="";
                if(r.Mode==3){
                    detail=cooling=="Full fan override"?"Ultimate Performance · Full fans ON":"Performance active · Full fans unconfirmed";
                }
                return new FeedbackNotice{Kind=FeedbackKind.Mode,Mode=r.Mode,Title=names[r.Mode]+" mode",Detail=detail};
            }
            if(r.Action=="screen-brightness"){
                int percent;if(!reply.Data.ContainsKey("display-brightness")||!int.TryParse(reply.Data["display-brightness"],out percent)||percent<0||percent>100)return new FeedbackNotice{Kind=FeedbackKind.Error,Title="Brightness not confirmed",Detail=reply.Message};
                return new FeedbackNotice{Kind=FeedbackKind.Brightness,Title="Screen brightness",Detail="",Percent=percent};
            }
            if(r.Action=="keyboard"||r.Action=="keyboard-animation"){
                var zones=new Color[4];for(int i=0;i<4;i++)zones[i]=r.Brightness==0?Color.FromArgb(144,148,151):LivePreview.KeyColour(r,i,i/3.0,0);
                bool brightness=r.Feedback=="keyboard-brightness";
                return new FeedbackNotice{Kind=brightness?FeedbackKind.KeyboardBrightness:FeedbackKind.Keyboard,Title=brightness?(r.Brightness==0?"Off":r.Brightness+"%"):r.Effect,Detail="",Percent=r.Brightness,Zones=zones};
            }
            if(r.Action=="rear-off"){
                var rn=new FeedbackNotice{Kind=FeedbackKind.KeyboardBrightness,Title="Off",Percent=0};
                rn.ControlLabel="Rear light bar";
                return rn;
            }
            if(r.Action=="rear"||r.Action=="rear-music"){
                var rn=new FeedbackNotice{Kind=FeedbackKind.KeyboardBrightness,Title=(r.Brightness==0?"Off":r.Brightness+"%"),Percent=r.Brightness};
                rn.ControlLabel="Rear light bar";
                return rn;
            }
            return new FeedbackNotice{Title="All set"};
        }
    }
    public sealed class ModeChime : IDisposable {
        readonly SoundPlayer[] players=new SoundPlayer[4];readonly MemoryStream[] streams=new MemoryStream[4];
        public ModeChime(){for(int i=0;i<4;i++){streams[i]=new MemoryStream(Wave(i),false);players[i]=new SoundPlayer(streams[i]);}}
        public static byte[] Wave(int mode){
            if(mode<0||mode>3)throw new ArgumentException("Unknown performance mode.");
            const int rate=22050;int count=(int)(rate*.30);var data=new MemoryStream();
            using(var writer=new BinaryWriter(data,Encoding.ASCII,true)){
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+count*2);writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)1);writer.Write(rate);writer.Write(rate*2);writer.Write((short)2);writer.Write((short)16);writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write(count*2);
                double[] notes={660*Math.Pow(2,mode/6.0),880*Math.Pow(2,mode/6.0)};
                for(int n=0;n<count;n++){
                    double t=n/(double)rate;double sample=0;
                    for(int note=0;note<2;note++){double at=t-note*.085;if(at>=0&&at<.20){double envelope=Math.Min(1,at/.008)*Math.Exp(-at*24)*Math.Min(1,(.20-at)/.025);sample+=.12*envelope*(Math.Sin(2*Math.PI*notes[note]*at)+.16*Math.Sin(4*Math.PI*notes[note]*at));}}
                    writer.Write((short)(Math.Max(-.35,Math.Min(.35,sample))*32767));
                }
            }return data.ToArray();
        }
        public void Play(int mode){try{if(mode>=0&&mode<players.Length){foreach(var player in players)player.Stop();players[mode].Play();}}catch(Exception e){Store.Log("Mode chime: "+e.Message);}}
        public void Dispose(){foreach(var player in players){player.Stop();player.Dispose();}foreach(var stream in streams)stream.Dispose();}
    }
    public sealed class ShortcutToast : Form {
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(IntPtr window,IntPtr destination,ref Point position,ref Size size,IntPtr source,ref Point origin,int key,ref LayerBlend blend,int flags);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        [StructLayout(LayoutKind.Sequential)]
        struct LayerBlend {public byte Operation,Flags,Opacity,AlphaFormat;}
        public const float VisualScale=.66424f;
        internal static readonly Size BrightnessSize=new Size(282,76);
        static readonly Size KeyboardSize=new Size(288,96);
        static readonly Size StandardToastSize=new Size(319,109);
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();readonly Stopwatch elapsed=Stopwatch.StartNew();
        readonly PopupMotion motion=new PopupMotion();readonly bool renderOnly;
        FeedbackNotice notice=new FeedbackNotice();
        float brightnessFontSize;int brightnessFontDpi;Size brightnessFontClient;
        internal double PopupOpacity{get;private set;}
        bool IsMeter{get{return notice.Kind==FeedbackKind.Brightness||notice.Kind==FeedbackKind.KeyboardBrightness;}}
        internal int DisplayedPercent{get{return notice.Percent;}}
        internal FeedbackKind DisplayedKind{get{return notice.Kind;}}
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80000|0x80;return p;}}
        public ShortcutToast(bool renderOnly=false){
            this.renderOnly=renderOnly;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;TopMost=true;AutoScaleMode=AutoScaleMode.None;ClientSize=StandardToastSize;
            timer.Interval=16;timer.Tick+=(s,e)=>{double ms=elapsed.Elapsed.TotalMilliseconds;if(motion.Expired(ms)){Hide();timer.Stop();return;}DrawLayer(ms);timer.Interval=motion.NextTick(ms);};
        }
        void SizeForNotice(){
            var size=IsMeter?BrightnessSize:notice.Kind==FeedbackKind.Keyboard?KeyboardSize:StandardToastSize;
            float scale=DeviceDpi/96f;
            ClientSize=new Size((int)Math.Round(size.Width*scale),(int)Math.Round(size.Height*scale));
        }
        void PlacePopup(){if(renderOnly)return;var active=GetForegroundWindow();var screen=active==IntPtr.Zero?Screen.PrimaryScreen:Screen.FromHandle(active);if(screen!=null)Location=PopupLayout.BottomCenter(screen.WorkingArea,Size,(int)(36*DeviceDpi/96f));}
        void Present(double now){
            var handle=Handle;SizeForNotice();PlacePopup();DrawLayer(now);
            if(!Visible)Show();
            // Other topmost windows and desktop transitions can obscure a still-visible Form.
            if(!renderOnly)SetWindowPos(handle,new IntPtr(-1),0,0,0,0,0x0010|0x0001|0x0002|0x0040);
            timer.Interval=16;timer.Start();
        }
        void DrawLayer(double now){
            PopupOpacity=motion.Opacity(now);
            using(var frame=RenderFrame(now)){
                IntPtr bitmap=frame.GetHbitmap(Color.FromArgb(0)),dc=CreateCompatibleDC(IntPtr.Zero);
                try{
                    if(dc==IntPtr.Zero)return;
                    IntPtr previous=SelectObject(dc,bitmap);
                    try{
                        var position=Location;var size=ClientSize;var origin=Point.Empty;
                        var blend=new LayerBlend{Opacity=(byte)Math.Round(PopupOpacity*255),AlphaFormat=1};
                        if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref position,ref size,dc,ref origin,0,ref blend,2))
                            Store.Log("Shortcut popup: "+Marshal.GetLastWin32Error());
                    }finally{SelectObject(dc,previous);}
                }finally{if(dc!=IntPtr.Zero)DeleteDC(dc);DeleteObject(bitmap);}
            }
        }
        internal Bitmap RenderFrame(double now){
            float d=DeviceDpi/96f;
            var bounds=new RectangleF(0,0,ClientSize.Width,ClientSize.Height);
            // TextRenderer needs an opaque surface. Composite it through one antialiased
            // outline so the desktop shows through the edge pixels at every DPI.
            using(var content=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format24bppRgb)){
                content.SetResolution(DeviceDpi,DeviceDpi);
                using(var g=Graphics.FromImage(content)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    if(IsMeter)PaintBrightness(g,now);
                    else PaintNotice(g);
                }
                var frame=new Bitmap(content.Width,content.Height,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(frame))using(var texture=new TextureBrush(content))using(var path=Theme.Round(bounds,IsMeter?13*d:15*d)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.FillPath(texture,path);
                }
                return frame;
            }
        }
        public void Notify(string message,int percent=-1){Notify(new FeedbackNotice{Title=message,Kind=percent>=0?FeedbackKind.Brightness:FeedbackKind.Message,Percent=percent});}
        public void Notify(FeedbackNotice value){
            if(IsDisposed)return;
            double now=elapsed.Elapsed.TotalMilliseconds;bool visible=Visible;
            if(value.Kind==FeedbackKind.Brightness&&value.IsPending&&(!visible||notice.Kind!=FeedbackKind.Brightness||notice.Percent<0))return;
            if(value.IsPassive&&visible&&!motion.Expired(now)&&(notice.Kind==FeedbackKind.Brightness||notice.Kind==FeedbackKind.KeyboardBrightness))return;
            if(visible&&value.IsPending&&value.Kind==FeedbackKind.Brightness&&notice.Kind==FeedbackKind.Brightness&&notice.Percent>=0){motion.Hold(now);Present(now);return;}
            motion.Update(now,visible,value.Percent,value.IsPending?10000:2400);notice=value;AccessibleName=value.Title+(value.Kind==FeedbackKind.Brightness&&value.Percent>=0?" "+value.Percent+"%":"")+" "+value.Detail;
            Present(now);
        }
        void TextAt(Graphics g,string text,float size,FontStyle style,RectangleF rect,Color color,TextFormatFlags flags=TextFormatFlags.EndEllipsis){
            using(var font=new Font("Segoe UI",size*VisualScale,style))
            using(var brush=new SolidBrush(color))
            using(var format=new StringFormat(StringFormat.GenericTypographic)){
                if((flags&TextFormatFlags.SingleLine)!=0)format.FormatFlags|=StringFormatFlags.NoWrap;
                if((flags&TextFormatFlags.Right)!=0)format.Alignment=StringAlignment.Far;
                if((flags&TextFormatFlags.VerticalCenter)!=0)format.LineAlignment=StringAlignment.Center;
                format.Trimming=StringTrimming.EllipsisCharacter;
                g.DrawString(text,font,brush,rect,format);
            }
        }
        internal static float FittedTitleSize(Graphics g,string text,RectangleF rect){
            for(float size=25;size>=14;size-=.5f)using(var font=new Font("Segoe UI",size*VisualScale,FontStyle.Bold)){
                var measured=TextRenderer.MeasureText(g,text,font,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
                if(measured.Width<=rect.Width&&measured.Height<=rect.Height)return size;
            }return 14;
        }
        void PaintNotice(Graphics g){
            float s=DeviceDpi/96f*VisualScale;
            g.Clear(Theme.Edge);
            var inner=new RectangleF(1.5f*s,1.5f*s,Width-3*s,Height-3*s);
            using(var path=Theme.Round(inner,21*s))using(var fill=new SolidBrush(Theme.White))g.FillPath(fill,path);
            var tile=new RectangleF(19*s,20*s,54*s,54*s);using(var path=Theme.Round(tile,16*s))using(var fill=new SolidBrush(Theme.Pearl))g.FillPath(fill,path);
            DrawIcon(g,new RectangleF(31*s,32*s,30*s,30*s),s);
            var title=PopupLayout.KeyboardTitle(ClientSize,s);
            TextAt(g,notice.Title,FittedTitleSize(g,notice.Title,title),FontStyle.Bold,title,Theme.Ink,TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter);
            if(notice.Kind==FeedbackKind.Error)TextAt(g,notice.Detail,9,FontStyle.Regular,new RectangleF(90*s,82*s,Width-111*s,50*s),Theme.Muted);
            float y=120*s;
            if(notice.Kind==FeedbackKind.Mode){
                string[] names={"Quiet","Balanced","Performance","Turbo"};float cell=(Width-40*s)/4;
                for(int i=0;i<4;i++){
                    var pill=new RectangleF(20*s+i*cell,y,cell-6*s,27*s);bool selected=notice.Mode==i||(notice.IsPending&&notice.RequestedMode==i);
                    Color color = selected ? (i == 3 ? Color.FromArgb(255, 60, 20) : Color.FromArgb(255, 119, 22)) : Theme.Pearl;
                    using(var path=Theme.Round(pill,10*s))using(var brush=new SolidBrush(color))g.FillPath(brush,path);
                }
            }else if(notice.Kind==FeedbackKind.Keyboard&&notice.Zones!=null){
                y=110*s;
                float cell=(Width-44*s)/4;for(int z=0;z<4;z++)for(int row=0;row<2;row++){
                    var key=new RectangleF(22*s+z*cell,y+row*13*s,cell-7*s,10*s);
                    using(var path=Theme.Round(key,3*s))using(var brush=new SolidBrush(notice.Zones[z]))g.FillPath(brush,path);
                }
            }
        }
        internal static RectangleF[] BrightnessLayout(Size size,float d){
            return new[]{new RectangleF(12*d,12*d,32*d,32*d),new RectangleF(50*d,11*d,size.Width-130*d,34*d),new RectangleF(size.Width-77*d,9*d,64*d,38*d),new RectangleF(13*d,size.Height-18*d,size.Width-26*d,5*d)};
        }
        internal static float BrightnessValueSize(Graphics g,string value,RectangleF rect){
            for(float size=18;size>=13;size-=.5f)using(var font=new Font("Segoe UI",size,FontStyle.Bold)){
                var measured=TextRenderer.MeasureText(g,value,font,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
                if(measured.Width<=rect.Width&&measured.Height<=rect.Height)return size;
            }return 13;
        }
        void PaintBrightness(Graphics g,double now){
            float d=DeviceDpi/96f;
            g.Clear(Theme.Edge);
            var inner=new RectangleF(d,d,Width-2*d,Height-2*d);
            using(var path=Theme.Round(inner,12*d))using(var fill=new LinearGradientBrush(inner,Theme.White,Theme.Ivory,90f))g.FillPath(fill,path);
            var layout=BrightnessLayout(ClientSize,d);
            using(var path=Theme.Round(layout[0],12*d))using(var fill=new LinearGradientBrush(layout[0],Theme.White,Theme.Pearl,60f))g.FillPath(fill,path);
            DrawIcon(g,new RectangleF(18*d,18*d,20*d,20*d),.67f*d);
            TextAt(g,notice.ControlLabel,9f/VisualScale,FontStyle.Bold,layout[1],Theme.Muted,TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter);
            string value=notice.Percent<0?"…":notice.Kind==FeedbackKind.KeyboardBrightness&&notice.Percent==0?"Off":notice.Percent+"%";
            if(brightnessFontDpi!=DeviceDpi||brightnessFontClient!=ClientSize){brightnessFontSize=BrightnessValueSize(g,"100%",layout[2]);brightnessFontDpi=DeviceDpi;brightnessFontClient=ClientSize;}
            TextAt(g,value,brightnessFontSize/VisualScale,FontStyle.Bold,layout[2],Theme.Ink,TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
            var track=layout[3];using(var path=Theme.Round(track,2.5f*d))using(var fill=new SolidBrush(Theme.Pearl))g.FillPath(fill,path);
            track.Width*=(float)Math.Max(0,Math.Min(100,motion.Percent(now)))/100f;
            if(track.Width>0)using(var path=Theme.Round(track,2.5f*d))using(var fill=new LinearGradientBrush(track,Color.FromArgb(255,184,75),Color.FromArgb(246,113,32),0f))g.FillPath(fill,path);
        }
        void DrawIcon(Graphics g,RectangleF r,float scale){
            using(var pen=new Pen(Color.FromArgb(214,88,15),2.4f*scale)){
                pen.StartCap=pen.EndCap=LineCap.Round;
                if(notice.Kind==FeedbackKind.Brightness){g.DrawEllipse(pen,r.X+8*scale,r.Y+8*scale,14*scale,14*scale);for(int i=0;i<8;i++){double a=i*Math.PI/4;g.DrawLine(pen,r.X+15*scale+(float)Math.Cos(a)*12*scale,r.Y+15*scale+(float)Math.Sin(a)*12*scale,r.X+15*scale+(float)Math.Cos(a)*15*scale,r.Y+15*scale+(float)Math.Sin(a)*15*scale);}}
                else if(notice.ControlLabel=="Rear light bar"){var barRect=new RectangleF(r.X+2*scale,r.Y+10*scale,r.Width-4*scale,10*scale);using(var p=Theme.Round(barRect,4*scale)) g.DrawPath(pen,p);g.DrawLine(pen,r.X+7*scale,r.Y+15*scale,r.Right-7*scale,r.Y+15*scale);}
                else if(notice.Kind==FeedbackKind.Keyboard||notice.Kind==FeedbackKind.KeyboardBrightness){g.DrawRectangle(pen,r.X,r.Y+4*scale,r.Width,r.Height-8*scale);for(int i=0;i<4;i++)g.DrawLine(pen,r.X+(5+i*6)*scale,r.Y+10*scale,r.X+(5+i*6)*scale,r.Y+16*scale);g.DrawLine(pen,r.X+7*scale,r.Y+22*scale,r.Right-7*scale,r.Y+22*scale);}
                else if(notice.Kind==FeedbackKind.Mode&&notice.Mode==0){g.DrawArc(pen,r,55,285);g.DrawArc(pen,new RectangleF(r.X+9*scale,r.Y-4*scale,r.Width-3*scale,r.Height-3*scale),75,185);}
                else if(notice.Kind==FeedbackKind.Mode&&notice.Mode==1){for(int i=0;i<3;i++){float x=r.X+(4+i*11)*scale;g.DrawLine(pen,x,r.Top,x,r.Bottom);g.FillEllipse(Brushes.White,x-3*scale,r.Y+(i%2==0?7:18)*scale,6*scale,6*scale);g.DrawEllipse(pen,x-3*scale,r.Y+(i%2==0?7:18)*scale,6*scale,6*scale);}}
                else if(notice.Kind==FeedbackKind.Mode){g.DrawLines(pen,new[]{new PointF(r.X+18*scale,r.Top),new PointF(r.X+4*scale,r.Y+17*scale),new PointF(r.X+15*scale,r.Y+17*scale),new PointF(r.X+11*scale,r.Bottom),new PointF(r.Right,r.Y+11*scale),new PointF(r.X+18*scale,r.Y+11*scale),new PointF(r.X+18*scale,r.Top)});}
                else if(notice.Kind==FeedbackKind.Error){g.DrawEllipse(pen,r);g.DrawLine(pen,r.X+15*scale,r.Y+6*scale,r.X+15*scale,r.Y+17*scale);g.DrawEllipse(pen,r.X+14*scale,r.Y+23*scale,2*scale,2*scale);}
                else g.DrawLines(pen,new[]{new PointF(r.X+3*scale,r.Y+16*scale),new PointF(r.X+12*scale,r.Y+25*scale),new PointF(r.X+28*scale,r.Y+5*scale)});
            }
        }
        public static void RenderExamples(string directory){
            Directory.CreateDirectory(directory);using(var toast=new ShortcutToast(true)){
                var handle=toast.Handle;
                for(int i=0;i<11;i++){
                    Request r=i<3?new Request{Action="mode",Mode=i}:new Request{Action=i==3?"screen-brightness":"keyboard",Effect=i==5?"Clock":"Rainbow",Brightness=i==5?50:i==6?0:100};var reply=new Reply{Ok=true};if(i<3)reply.Data["mode"]=new[]{"Quiet","Balanced","Performance"}[i];else reply.Data["display-brightness"]="70";
                    if(i==5||i==6)r.Feedback="keyboard-brightness";if(i==7)r.Effect="Magnetic Slingshot";if(i==8)r.Effect="Orbital Eclipse";
                    if(i==9){r.Action="mode";r.Mode=2;}if(i==10)r.Feedback="keyboard-brightness";
                    toast.notice=i>=9?FeedbackNotice.Pending(r):FeedbackNotice.Applied(r,reply);
                    toast.SizeForNotice();
                    double now=toast.elapsed.Elapsed.TotalMilliseconds;
                    toast.motion.Update(now,false,toast.notice.Percent);
                    using(var image=toast.RenderFrame(now))image.Save(Path.Combine(directory,"Toast-"+i+".png"));
                }
            }
        }
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }
}
